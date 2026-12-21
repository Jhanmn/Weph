using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Documents;

public sealed class DocumentHistoryService(
    IFileSystem fileSystem,
    IHistoryEmbedder embedder,
    IPackageSnapshotter snapshotter,
    IClock clock,
    IUserIdentity identity,
    IHistoryBackup backup,
    IOpenDocumentDetector editors) : IDocumentHistoryService
{
    // Loading may update the backup, so reads need the gate too: a read that started before a
    // delete would otherwise write the deleted checkpoint back into the backup.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<DocumentOverview> GetOverviewAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var kind = DocumentKinds.FromPath(path);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadOverviewAsync(path, kind, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<DocumentOverview> ReadOverviewAsync(string path, DocumentKind kind, CancellationToken cancellationToken)
    {
        if (!fileSystem.FileExists(path))
        {
            return Empty(path, kind, WorkingState.Missing, metadata: null, error: null) with { OpenIn = editors.FindEditor(path) };
        }

        var metadata = fileSystem.GetMetadata(path);
        LoadedDocument document;
        try
        {
            document = await LoadAsync(path, kind, cancellationToken).ConfigureAwait(false);
        }
        catch (WephException exception)
        {
            return Empty(path, kind, WorkingState.Unreadable, metadata, exception.Message) with { OpenIn = editors.FindEditor(path) };
        }

        var history = document.History;
        var head = history.Head;
        var state = head is null
            ? WorkingState.Untracked
            : head.Snapshot.HasSameContentAs(document.Working.Snapshot) ? WorkingState.Clean : WorkingState.Modified;

        var pending = state == WorkingState.Clean
            ? []
            : SnapshotComparer.Compare(head?.Snapshot, document.Working.Snapshot);

        return new DocumentOverview(
            path,
            kind,
            state,
            metadata.Length,
            metadata.LastWriteTime,
            document.EmbeddedLength,
            history.Blobs.TotalLength,
            history.Blobs.Count,
            [.. history.Checkpoints.Select(c => CheckpointSummary.From(history, c)).Reverse()],
            pending)
        {
            RecoveredCheckpointCount = document.RecoveredCount,
            BackupError = document.BackupError,
            OpenIn = editors.FindEditor(path),
        };
    }

    public async Task<CheckpointSummary> CommitAsync(string path, string message, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new WephException("Please describe the checkpoint.");
        }

        var kind = DocumentKinds.FromPath(path);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(path, kind, cancellationToken).ConfigureAwait(false);
            var history = document.History;
            var checkpoint = history.Commit(
                document.Working.Snapshot,
                document.Working.Content,
                message,
                identity.UserName,
                clock.Now);

            await WriteAsync(path, kind, document.Content, history, cancellationToken).ConfigureAwait(false);
            return CheckpointSummary.From(history, checkpoint);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<RestoreResult> RestoreAsync(string path, CheckpointId checkpointId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var kind = DocumentKinds.FromPath(path);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(path, kind, cancellationToken).ConfigureAwait(false);
            var history = document.History;
            var target = history.Get(checkpointId);

            CheckpointSummary? safety = null;
            if (history.Head is not { } head || !head.Snapshot.HasSameContentAs(document.Working.Snapshot))
            {
                var safetyCheckpoint = history.Commit(
                    document.Working.Snapshot,
                    document.Working.Content,
                    $"Unsaved changes before restoring “{target.Message}”",
                    identity.UserName,
                    clock.Now);
                safety = CheckpointSummary.From(history, safetyCheckpoint);
            }

            history.MoveHead(target.Id);
            var restored = snapshotter.Restore(target.Snapshot, history.Blobs);
            await WriteAsync(path, kind, restored, history, cancellationToken).ConfigureAwait(false);

            return new RestoreResult(CheckpointSummary.From(history, target), safety);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ExportAsync(string path, CheckpointId checkpointId, string destinationPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var kind = DocumentKinds.FromPath(path);
        if (DocumentKinds.FromPath(destinationPath) != kind)
        {
            throw new WephException($"A {kind} checkpoint must be exported as a {kind} document.");
        }

        if (DocumentPath.AreSame(path, destinationPath))
        {
            throw new WephException("Export to a different file. To bring a checkpoint back into this document, restore it.");
        }

        LoadedDocument document;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            document = await LoadAsync(path, kind, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        var checkpoint = document.History.Get(checkpointId);
        var content = snapshotter.Restore(checkpoint.Snapshot, document.History.Blobs);
        await fileSystem.WriteAllBytesAsync(destinationPath, content, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string path, CheckpointId checkpointId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var kind = DocumentKinds.FromPath(path);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadAsync(path, kind, cancellationToken).ConfigureAwait(false);
            document.History.Remove(checkpointId);
            await WriteAsync(path, kind, document.Content, document.History, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <remarks>Callers must hold <see cref="_gate"/>.</remarks>
    private async Task<LoadedDocument> LoadAsync(string path, DocumentKind kind, CancellationToken cancellationToken)
    {
        if (!fileSystem.FileExists(path))
        {
            throw new DocumentNotFoundException(path);
        }

        var bytes = await fileSystem.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        ExtractedDocument extracted;
        CapturedPackage working;
        try
        {
            extracted = embedder.Extract(bytes, kind);
            working = snapshotter.Capture(extracted.Content);
        }
        catch (Exception exception) when (exception is not WephException and not OperationCanceledException)
        {
            throw new InvalidDocumentException(path, exception);
        }

        // Another app may have saved over the embedded history; the backup fills the gaps.
        var merge = HistoryMerge.Merge(extracted.History, await backup.LoadAsync(path, cancellationToken).ConfigureAwait(false));
        var backupError = merge.BackupIsOutdated
            ? await TryBackUpAsync(path, merge.History, cancellationToken).ConfigureAwait(false)
            : null;

        return new LoadedDocument(merge.History, extracted.Content, working, extracted.EmbeddedLength, merge.RecoveredCount, backupError);
    }

    /// <remarks>Callers must hold <see cref="_gate"/>.</remarks>
    private async Task WriteAsync(string path, DocumentKind kind, byte[] content, CheckpointHistory history, CancellationToken cancellationToken)
    {
        var embedded = embedder.Embed(content, kind, history);
        await fileSystem.WriteAllBytesAsync(path, embedded, cancellationToken).ConfigureAwait(false);

        // The document is written, so the operation has succeeded: neither a failing backup nor a
        // late cancellation may report otherwise. The next load notices a stale backup and retries.
        await TryBackUpAsync(path, history, CancellationToken.None).ConfigureAwait(false);
    }

    /// <returns>The reason the backup could not be written, or <c>null</c> on success.</returns>
    private async Task<string?> TryBackUpAsync(string path, CheckpointHistory history, CancellationToken cancellationToken)
    {
        try
        {
            await backup.SaveAsync(path, history, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }

    private static DocumentOverview Empty(string path, DocumentKind kind, WorkingState state, FileMetadata? metadata, string? error) =>
        new(path, kind, state, metadata?.Length ?? 0, metadata?.LastWriteTime, 0, 0, 0, [], [], error);

    private sealed record LoadedDocument(
        CheckpointHistory History,
        byte[] Content,
        CapturedPackage Working,
        long EmbeddedLength,
        int RecoveredCount,
        string? BackupError);
}
