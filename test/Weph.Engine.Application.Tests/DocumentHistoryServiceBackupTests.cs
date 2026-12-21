using Weph.Engine.Application.Ports;
using Weph.Engine.Application.Tests.Fakes;
using Weph.Engine.Domain.Documents;

namespace Weph.Engine.Application.Tests;

/// <summary>
/// Another app (e.g. WPS Office with the document open) saves its own copy over the file and drops
/// the embedded history. Weph's backup brings those checkpoints back.
/// </summary>
public sealed class DocumentHistoryServiceBackupTests
{
    private readonly DocumentHistoryHarness _h = new();

    [Fact]
    public async Task Commit_backs_up_the_history()
    {
        var path = _h.Create("a.xml=1");

        var checkpoint = await _h.Service.CommitAsync(path, "one", _h.Ct);

        var backup = _h.Backup.Find(path);
        Assert.NotNull(backup);
        Assert.Equal(checkpoint.Id, backup.HeadId);
    }

    [Fact]
    public async Task Checkpoints_survive_an_editor_saving_over_the_history()
    {
        var path = _h.Create("a.xml=1");
        var first = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.OverwriteWithoutHistory(path, "a.xml=2");

        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Modified, overview.State);
        Assert.Equal(first.Id, Assert.Single(overview.Checkpoints).Id);
        Assert.Equal(1, overview.RecoveredCheckpointCount);
    }

    [Fact]
    public async Task Committing_after_an_editor_saved_over_the_history_keeps_every_checkpoint()
    {
        var path = _h.Create("a.xml=1");
        var first = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.OverwriteWithoutHistory(path, "a.xml=2");

        var second = await _h.Service.CommitAsync(path, "two", _h.Ct);

        var embedded = _h.Embedder.HistoryOf(_h.FileSystem.Get(path));
        Assert.NotNull(embedded);
        Assert.Equal([first.Id, second.Id], embedded.Checkpoints.Select(c => c.Id));
        Assert.Equal(first.Id, second.ParentId);
        Assert.Equal(0, (await _h.Overview(path)).RecoveredCheckpointCount);
    }

    [Fact]
    public async Task A_recovered_checkpoint_can_be_restored()
    {
        var path = _h.Create("a.xml=1");
        var first = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Edit(path, "a.xml=2");
        await _h.Service.CommitAsync(path, "two", _h.Ct);
        _h.OverwriteWithoutHistory(path, "a.xml=3");

        await _h.Service.RestoreAsync(path, first.Id, _h.Ct);

        Assert.Equal("a.xml=1", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
        var history = _h.Embedder.HistoryOf(_h.FileSystem.Get(path));
        Assert.NotNull(history);
        Assert.Equal(3, history.Checkpoints.Count); // one, two and the safety checkpoint of "a.xml=3"
        Assert.Equal(first.Id, history.HeadId);
    }

    [Fact]
    public async Task A_file_with_newer_checkpoints_updates_the_backup()
    {
        var path = _h.Create("a.xml=1");
        await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Backup.Clear();

        await _h.Overview(path);

        Assert.NotNull(_h.Backup.Find(path));
    }

    [Fact]
    public async Task Reading_an_unchanged_document_does_not_rewrite_the_backup()
    {
        var path = _h.Create("a.xml=1");
        await _h.Service.CommitAsync(path, "one", _h.Ct);
        var saves = _h.Backup.SaveCalls;

        await _h.Overview(path);
        await _h.Overview(path);

        Assert.Equal(saves, _h.Backup.SaveCalls);
    }

    [Fact]
    public async Task Deleting_a_checkpoint_removes_it_from_the_backup_too()
    {
        var path = _h.Create("a.xml=1");
        var first = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Edit(path, "a.xml=2");
        await _h.Service.CommitAsync(path, "two", _h.Ct);

        await _h.Service.DeleteAsync(path, first.Id, _h.Ct);

        var backup = _h.Backup.Find(path);
        Assert.NotNull(backup);
        Assert.Null(backup.Find(first.Id));
    }

    [Fact]
    public async Task Overview_names_the_app_that_has_the_document_open()
    {
        var path = _h.Create("a.xml=1");
        _h.Editors.OpenDocuments[path] = "WPS Office";

        var overview = await _h.Overview(path);

        Assert.Equal("WPS Office", overview.OpenIn);
    }

    [Fact]
    public async Task Overview_of_a_closed_document_names_no_app()
    {
        var path = _h.Create("a.xml=1");

        Assert.Null((await _h.Overview(path)).OpenIn);
    }

    public static TheoryData<Exception> BackupFailures => [new IOException("disk full"), new UnauthorizedAccessException("read-only")];

    [Theory]
    [MemberData(nameof(BackupFailures))]
    public async Task Reading_works_when_the_backup_cannot_be_written(Exception failure)
    {
        var path = _h.Create("a.xml=1");
        var one = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Backup.Clear();
        _h.Backup.SaveFailure = failure;

        var overview = await _h.Overview(path);
        await _h.Service.ExportAsync(path, one.Id, "/docs/copy.docx", _h.Ct);

        Assert.Equal(WorkingState.Clean, overview.State);
        Assert.Single(overview.Checkpoints);
        Assert.Equal(failure.Message, overview.BackupError);
        Assert.True(_h.FileSystem.FileExists("/docs/copy.docx"));
    }

    [Fact]
    public async Task Unexpected_backup_failures_are_not_hidden()
    {
        var path = _h.Create("a.xml=1");
        _h.Backup.SaveFailure = new InvalidOperationException("bug");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _h.Service.CommitAsync(path, "one", _h.Ct));
    }

    [Fact]
    public async Task Changes_succeed_without_a_backup_and_the_next_read_catches_up()
    {
        var path = _h.Create("a.xml=1");
        _h.Backup.SaveFailure = new IOException("disk full");

        var one = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Edit(path, "a.xml=2");
        await _h.Service.CommitAsync(path, "two", _h.Ct);
        await _h.Service.RestoreAsync(path, one.Id, _h.Ct);
        Assert.Equal("disk full", (await _h.Overview(path)).BackupError);

        _h.Backup.SaveFailure = null;
        var overview = await _h.Overview(path);

        Assert.Null(overview.BackupError);
        Assert.Equal(2, _h.Backup.Find(path)!.Checkpoints.Count);
        Assert.Equal(one.Id, _h.Backup.Find(path)!.HeadId);
    }

    [Fact]
    public async Task A_deleted_checkpoint_stays_deleted_when_the_backup_is_stale()
    {
        var path = _h.Create("a.xml=1");
        var one = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Edit(path, "a.xml=2");
        var two = await _h.Service.CommitAsync(path, "two", _h.Ct);

        _h.Backup.SaveFailure = new IOException("disk full");
        await _h.Service.DeleteAsync(path, one.Id, _h.Ct);
        Assert.NotNull(_h.Backup.Find(path)!.Find(one.Id)); // the backup is stale

        _h.Backup.SaveFailure = null;
        var overview = await _h.Overview(path);

        Assert.Equal(two.Id, Assert.Single(overview.Checkpoints).Id);
        Assert.Equal(0, overview.RecoveredCheckpointCount);
        Assert.Null(_h.Backup.Find(path)!.Find(one.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_read_that_overlaps_a_delete_does_not_undo_it(bool export)
    {
        var path = _h.Create("a.xml=1");
        var one = await _h.Service.CommitAsync(path, "one", _h.Ct);
        _h.Edit(path, "a.xml=2");
        var two = await _h.Service.CommitAsync(path, "two", _h.Ct);

        var files = new PausingFileSystem(_h.FileSystem);
        var service = new Weph.Engine.Application.Documents.DocumentHistoryService(
            files, _h.Embedder, new FakeSnapshotter(), _h.Clock, _h.Identity, _h.Backup, _h.Editors);

        var read = export
            ? service.ExportAsync(path, two.Id, "/docs/copy.docx", _h.Ct)
            : service.GetOverviewAsync(path, _h.Ct);
        await files.FirstReadDone.Task.WaitAsync(TimeSpan.FromSeconds(10), _h.Ct);
        var delete = service.DeleteAsync(path, one.Id, _h.Ct);

        // The read holds its (old) bytes; the delete must wait until it is through.
        Assert.False(delete.IsCompleted);
        files.ContinueFirstRead.SetResult();
        await read;
        await delete;

        Assert.Null(_h.Backup.Find(path)!.Find(one.Id));
        Assert.Single((await service.GetOverviewAsync(path, _h.Ct)).Checkpoints);
    }

    /// <summary>Pauses the first read after it has fetched the bytes.</summary>
    private sealed class PausingFileSystem(IFileSystem inner) : IFileSystem
    {
        private int _reads;

        public TaskCompletionSource FirstReadDone { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ContinueFirstRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool FileExists(string path) => inner.FileExists(path);

        public FileMetadata GetMetadata(string path) => inner.GetMetadata(path);

        public async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
        {
            var bytes = await inner.ReadAllBytesAsync(path, cancellationToken);
            if (Interlocked.Increment(ref _reads) == 1)
            {
                FirstReadDone.SetResult();
                await ContinueFirstRead.Task.WaitAsync(cancellationToken);
            }

            return bytes;
        }

        public Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken = default) =>
            inner.WriteAllBytesAsync(path, content, cancellationToken);
    }
}
