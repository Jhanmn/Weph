using Weph.Engine.Application.Tests.Fakes;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Tests;

public sealed class DocumentHistoryServiceCommitTests
{
    private readonly DocumentHistoryHarness _h = new();

    [Fact]
    public async Task Commit_returns_a_summary_of_the_new_head()
    {
        var path = _h.Create("a.xml=1", "b.xml=22");

        var summary = await _h.Service.CommitAsync(path, "First draft", _h.Ct);

        Assert.Equal("First draft", summary.Message);
        Assert.True(summary.IsHead);
        Assert.Null(summary.ParentId);
        Assert.Equal(2, summary.PartCount);
        Assert.Equal(3, summary.ContentLength);
        Assert.All(summary.Changes, c => Assert.Equal(PartChangeKind.Added, c.Kind));
    }

    [Fact]
    public async Task Commit_writes_the_document_with_the_history_embedded()
    {
        var path = _h.Create("a.xml=1");

        var summary = await _h.Service.CommitAsync(path, "First", _h.Ct);

        Assert.Equal([path], _h.FileSystem.Writes);
        var embedded = _h.Embedder.HistoryOf(_h.FileSystem.Get(path));
        Assert.NotNull(embedded);
        Assert.Equal(summary.Id, embedded.HeadId);
        Assert.Equal("a.xml=1", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
    }

    [Fact]
    public async Task Commit_takes_author_from_identity_and_time_from_clock()
    {
        var path = _h.Create("a.xml=1");
        _h.Identity.UserName = "bob";
        var now = new DateTimeOffset(2030, 2, 3, 4, 5, 6, TimeSpan.FromHours(1));
        _h.Clock.Now = now;

        var summary = await _h.Service.CommitAsync(path, "First", _h.Ct);

        Assert.Equal("bob", summary.Author);
        Assert.Equal(now, summary.CreatedAt);
    }

    [Fact]
    public async Task Commit_trims_the_message()
    {
        var path = _h.Create("a.xml=1");

        var summary = await _h.Service.CommitAsync(path, "  spaced out \n", _h.Ct);

        Assert.Equal("spaced out", summary.Message);
    }

    [Fact]
    public async Task Second_commit_has_the_first_as_parent_and_lists_only_the_changes()
    {
        var path = _h.Create("a.xml=1", "b.xml=2");
        var first = await _h.Service.CommitAsync(path, "first", _h.Ct);
        _h.Edit(path, "a.xml=1", "b.xml=changed");

        var second = await _h.Service.CommitAsync(path, "second", _h.Ct);

        Assert.Equal(first.Id, second.ParentId);
        var change = Assert.Single(second.Changes);
        Assert.Equal(("b.xml", PartChangeKind.Modified), (change.Path, change.Kind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public async Task Empty_message_is_rejected_before_touching_the_file(string message)
    {
        var path = _h.Create("a.xml=1");

        var exception = await Assert.ThrowsAsync<WephException>(() => _h.Service.CommitAsync(path, message, _h.Ct));

        Assert.Contains("describe", exception.Message);
        Assert.Empty(_h.FileSystem.Writes);
        Assert.Equal(0, _h.FileSystem.Reads);
    }

    [Fact]
    public async Task Null_message_is_rejected()
    {
        var path = _h.Create("a.xml=1");

        await Assert.ThrowsAsync<WephException>(() => _h.Service.CommitAsync(path, null!, _h.Ct));
    }

    [Fact]
    public async Task Commit_without_changes_throws_and_does_not_write()
    {
        var path = _h.Create("a.xml=1");
        await _h.Service.CommitAsync(path, "first", _h.Ct);

        await Assert.ThrowsAsync<NothingToCommitException>(() => _h.Service.CommitAsync(path, "again", _h.Ct));

        Assert.Single(_h.FileSystem.Writes);
    }

    [Fact]
    public async Task Commit_of_missing_file_throws_DocumentNotFound()
    {
        await Assert.ThrowsAsync<DocumentNotFoundException>(() => _h.Service.CommitAsync("/docs/none.docx", "m", _h.Ct));
    }

    [Fact]
    public async Task Commit_of_unsupported_extension_throws()
    {
        _h.FileSystem.Put("/docs/a.txt", [1]);

        await Assert.ThrowsAsync<UnsupportedDocumentException>(() => _h.Service.CommitAsync("/docs/a.txt", "m", _h.Ct));
    }

    [Fact]
    public async Task Foreign_embedder_exception_is_wrapped_in_InvalidDocumentException()
    {
        var path = _h.Create("a.xml=1");
        var failure = new InvalidDataException("bad zip");
        _h.Embedder.ExtractFailure = () => failure;

        var exception = await Assert.ThrowsAsync<InvalidDocumentException>(() => _h.Service.CommitAsync(path, "m", _h.Ct));

        Assert.Same(failure, exception.InnerException);
        Assert.Equal(path, exception.Path);
        Assert.Empty(_h.FileSystem.Writes);
    }

    [Fact]
    public async Task Weph_exception_from_embedder_is_not_wrapped()
    {
        var path = _h.Create("a.xml=1");
        _h.Embedder.ExtractFailure = () => new CorruptHistoryException("broken");

        await Assert.ThrowsAsync<CorruptHistoryException>(() => _h.Service.CommitAsync(path, "m", _h.Ct));
    }

    [Fact]
    public async Task Failed_commit_releases_the_write_gate()
    {
        var path = _h.Create("a.xml=1");
        _h.Embedder.ExtractFailure = () => new InvalidDataException();
        await Assert.ThrowsAsync<InvalidDocumentException>(() => _h.Service.CommitAsync(path, "m", _h.Ct));
        _h.Embedder.ExtractFailure = null;

        var summary = await _h.Service.CommitAsync(path, "m", _h.Ct);

        Assert.True(summary.IsHead);
    }

    [Fact]
    public async Task Commit_surfaces_write_failures_and_leaves_the_file_unchanged()
    {
        var path = _h.Create("a.xml=1");
        var failing = new WriteFailingFileSystem();
        failing.Put(path, FakePackage.Of("a.xml=1"));
        var service = new Weph.Engine.Application.Documents.DocumentHistoryService(
            failing, _h.Embedder, new FakeSnapshotter(), _h.Clock, _h.Identity, _h.Backup, _h.Editors);

        await Assert.ThrowsAsync<DocumentLockedException>(() => service.CommitAsync(path, "m", _h.Ct));

        Assert.Equal(FakePackage.Of("a.xml=1"), failing.Get(path));
        Assert.Null(_h.Backup.Find(path));
    }

    [Fact]
    public async Task Concurrent_commits_are_serialized()
    {
        var gate = new GatedFileSystem();
        var path = DocumentHistoryHarness.DocPath;
        gate.Put(path, FakePackage.Of("a.xml=1"));
        var service = new Weph.Engine.Application.Documents.DocumentHistoryService(
            gate, _h.Embedder, new FakeSnapshotter(), _h.Clock, _h.Identity, _h.Backup, _h.Editors);

        var first = service.CommitAsync(path, "one", _h.Ct);
        await gate.FirstWriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), _h.Ct);
        var second = service.CommitAsync(path, "two", _h.Ct);
        await Task.Delay(100, _h.Ct); // give an (incorrectly) unserialized second commit time to run
        gate.ReleaseFirstWrite.SetResult();

        await first;
        // Serialized: the second commit sees the file the first one wrote and has nothing to commit.
        // Interleaved, it would have loaded the untracked file and created a duplicate checkpoint.
        await Assert.ThrowsAsync<NothingToCommitException>(() => second);
        Assert.Single(_h.Embedder.HistoryOf(gate.Get(path))!.Checkpoints);
    }

    private sealed class WriteFailingFileSystem : InMemoryFileSystem
    {
        public override Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken = default) =>
            throw new DocumentLockedException(path, new IOException("locked"));
    }

    private sealed class GatedFileSystem : InMemoryFileSystem
    {
        private int _writes;

        public TaskCompletionSource FirstWriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ReleaseFirstWrite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _writes) == 1)
            {
                FirstWriteStarted.SetResult();
                await ReleaseFirstWrite.Task.ConfigureAwait(false);
            }

            await base.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);
        }
    }
}
