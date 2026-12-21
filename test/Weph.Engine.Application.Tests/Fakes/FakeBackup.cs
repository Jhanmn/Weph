using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;

namespace Weph.Engine.Application.Tests.Fakes;

/// <summary>Keeps backed-up histories in memory, as copies (like the real one serialises them).</summary>
internal sealed class FakeBackup : IHistoryBackup
{
    private readonly Dictionary<string, CheckpointHistory> _stored = new(StringComparer.Ordinal);

    public Exception? SaveFailure { get; set; }

    public int SaveCalls { get; private set; }

    public CheckpointHistory? Find(string documentPath) =>
        _stored.TryGetValue(documentPath, out var history) ? Clone(history) : null;

    public void Clear() => _stored.Clear();

    public Task<CheckpointHistory?> LoadAsync(string documentPath, CancellationToken cancellationToken = default) =>
        Task.FromResult(Find(documentPath));

    public Task SaveAsync(string documentPath, CheckpointHistory history, CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        if (SaveFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        _stored[documentPath] = Clone(history);
        return Task.CompletedTask;
    }

    private static CheckpointHistory Clone(CheckpointHistory history)
    {
        var blobs = new BlobStore();
        foreach (var hash in history.Blobs.Hashes)
        {
            blobs.Add(hash, history.Blobs.Get(hash));
        }

        return new CheckpointHistory([.. history.Checkpoints], history.HeadId, blobs, history.DeletedIds);
    }
}

internal sealed class FakeEditors : IOpenDocumentDetector
{
    public Dictionary<string, string> OpenDocuments { get; } = new(StringComparer.Ordinal);

    public string? FindEditor(string documentPath) => OpenDocuments.GetValueOrDefault(documentPath);
}
