using Weph.Engine.Application.Tests.Fakes;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Tests;

public sealed class DocumentHistoryServiceOverviewTests
{
    private readonly DocumentHistoryHarness _h = new();

    [Fact]
    public async Task Missing_file_gives_Missing_state_without_throwing()
    {
        var overview = await _h.Overview("/docs/gone.xlsx");

        Assert.Equal(WorkingState.Missing, overview.State);
        Assert.Equal(DocumentKind.Excel, overview.Kind);
        Assert.Equal("gone.xlsx", overview.FileName);
        Assert.Empty(overview.Checkpoints);
        Assert.Empty(overview.PendingChanges);
        Assert.Null(overview.ErrorMessage);
        Assert.Null(overview.LastModified);
        Assert.Equal(0, overview.FileLength);
        Assert.False(overview.CanCommit);
        Assert.Null(overview.Head);
    }

    [Fact]
    public async Task Unsupported_extension_throws()
    {
        await Assert.ThrowsAsync<UnsupportedDocumentException>(() => _h.Overview("/docs/notes.txt"));
    }

    [Fact]
    public async Task Blank_path_throws()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _h.Overview(" "));
    }

    [Fact]
    public async Task Document_kind_comes_from_the_extension()
    {
        _h.FileSystem.Put("/docs/deck.pptx", FakePackage.Of("a=1"));

        var overview = await _h.Overview("/docs/deck.pptx");

        Assert.Equal(DocumentKind.PowerPoint, overview.Kind);
    }

    [Fact]
    public async Task Embedder_failure_with_WephException_gives_Unreadable_with_its_message()
    {
        var path = _h.Create("a=1");
        _h.Embedder.ExtractFailure = () => new CorruptHistoryException("history is broken");

        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Unreadable, overview.State);
        Assert.Equal("history is broken", overview.ErrorMessage);
        Assert.Empty(overview.Checkpoints);
        Assert.False(overview.CanCommit);
    }

    [Fact]
    public async Task Unreadable_overview_still_reports_file_metadata()
    {
        var path = _h.Create("a=1");
        _h.Embedder.ExtractFailure = () => new CorruptHistoryException("broken");

        var overview = await _h.Overview(path);

        Assert.Equal(FakePackage.Of("a=1").Length, overview.FileLength);
        Assert.Equal(_h.FileSystem.LastWriteTime, overview.LastModified);
    }

    [Fact]
    public async Task Embedder_failure_with_foreign_exception_is_wrapped_and_gives_Unreadable()
    {
        var path = _h.Create("a=1");
        _h.Embedder.ExtractFailure = () => new InvalidDataException("not a zip");

        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Unreadable, overview.State);
        Assert.Contains("report.docx", overview.ErrorMessage);
        Assert.Contains("could not be read", overview.ErrorMessage);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var path = _h.Create("a=1");
        _h.Embedder.ExtractFailure = () => new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _h.Overview(path));
    }

    [Fact]
    public async Task Document_without_history_is_Untracked_and_lists_every_part_as_pending()
    {
        var path = _h.Create("a.xml=1", "b.xml=22");

        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Untracked, overview.State);
        Assert.True(overview.CanCommit);
        Assert.Empty(overview.Checkpoints);
        Assert.Null(overview.Head);
        Assert.Equal(0, overview.EmbeddedHistoryLength);
        Assert.Equal(0, overview.StoredBlobCount);
        Assert.Equal(2, overview.PendingChanges.Count);
        Assert.All(overview.PendingChanges, c => Assert.Equal(PartChangeKind.Added, c.Kind));
    }

    [Fact]
    public async Task Overview_reports_file_metadata()
    {
        var path = _h.Create("a.xml=1");

        var overview = await _h.Overview(path);

        Assert.Equal(path, overview.Path);
        Assert.Equal("report.docx", overview.FileName);
        Assert.Equal(FakePackage.Of("a.xml=1").Length, overview.FileLength);
        Assert.Equal(_h.FileSystem.LastWriteTime, overview.LastModified);
    }

    [Fact]
    public async Task Document_matching_the_head_is_Clean()
    {
        var path = _h.Create("a.xml=1");
        await _h.Service.CommitAsync(path, "first", _h.Ct);

        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Clean, overview.State);
        Assert.False(overview.CanCommit);
        Assert.Empty(overview.PendingChanges);
        Assert.Single(overview.Checkpoints);
        Assert.Equal(overview.Checkpoints[0], overview.Head);
        Assert.Equal(123, overview.EmbeddedHistoryLength);
    }

    [Fact]
    public async Task Edited_document_is_Modified_and_lists_pending_changes()
    {
        var path = _h.Create("a.xml=1", "b.xml=2");
        await _h.Service.CommitAsync(path, "first", _h.Ct);
        _h.Edit(path, "a.xml=1", "b.xml=changed", "c.xml=new");

        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Modified, overview.State);
        Assert.True(overview.CanCommit);
        Assert.Equal(
            [("b.xml", PartChangeKind.Modified), ("c.xml", PartChangeKind.Added)],
            overview.PendingChanges.Select(c => (c.Path, c.Kind)));
    }

    [Fact]
    public async Task Removed_part_is_a_pending_removal()
    {
        var path = _h.Create("a.xml=1", "b.xml=2");
        await _h.Service.CommitAsync(path, "first", _h.Ct);
        _h.Edit(path, "a.xml=1");

        var overview = await _h.Overview(path);

        var change = Assert.Single(overview.PendingChanges);
        Assert.Equal(("b.xml", PartChangeKind.Removed), (change.Path, change.Kind));
    }

    [Fact]
    public async Task Checkpoints_are_listed_newest_first()
    {
        var path = _h.Create("a.xml=1");
        await _h.Service.CommitAsync(path, "first", _h.Ct);
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        _h.Edit(path, "a.xml=2");
        await _h.Service.CommitAsync(path, "second", _h.Ct);
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        _h.Edit(path, "a.xml=3");
        await _h.Service.CommitAsync(path, "third", _h.Ct);

        var overview = await _h.Overview(path);

        Assert.Equal(["third", "second", "first"], overview.Checkpoints.Select(c => c.Message));
        Assert.Equal([true, false, false], overview.Checkpoints.Select(c => c.IsHead));
        Assert.Same(overview.Checkpoints[0], overview.Head);
    }

    [Fact]
    public async Task Checkpoint_summaries_carry_parent_size_and_changes()
    {
        var path = _h.Create("a.xml=1", "b.xml=22");
        await _h.Service.CommitAsync(path, "first", _h.Ct);
        _h.Edit(path, "a.xml=1", "b.xml=333");
        await _h.Service.CommitAsync(path, "second", _h.Ct);

        var overview = await _h.Overview(path);
        var second = overview.Checkpoints[0];
        var first = overview.Checkpoints[1];

        Assert.Null(first.ParentId);
        Assert.Equal(first.Id, second.ParentId);
        Assert.Equal(2, second.PartCount);
        Assert.Equal(4, second.ContentLength);
        Assert.Equal(3, first.ContentLength);
        Assert.Equal(PartChangeKind.Modified, Assert.Single(second.Changes).Kind);
        Assert.All(first.Changes, c => Assert.Equal(PartChangeKind.Added, c.Kind));
    }

    [Fact]
    public async Task Stored_content_counts_deduplicated_blobs()
    {
        var path = _h.Create("a.xml=1", "b.xml=22");
        await _h.Service.CommitAsync(path, "first", _h.Ct);
        _h.Edit(path, "a.xml=1", "b.xml=333");
        await _h.Service.CommitAsync(path, "second", _h.Ct);

        var overview = await _h.Overview(path);

        // "1" is shared by both checkpoints.
        Assert.Equal(3, overview.StoredBlobCount);
        Assert.Equal(1 + 2 + 3, overview.StoredContentLength);
    }

    [Fact]
    public async Task Overview_never_writes()
    {
        var path = _h.Create("a.xml=1");
        await _h.Service.CommitAsync(path, "first", _h.Ct);
        var writes = _h.FileSystem.Writes.Count;

        await _h.Overview(path);

        Assert.Equal(writes, _h.FileSystem.Writes.Count);
    }
}
