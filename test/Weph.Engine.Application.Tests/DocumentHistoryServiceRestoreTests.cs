using Weph.Engine.Application.Tests.Fakes;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Application.Tests;

public sealed class DocumentHistoryServiceRestoreTests
{
    private readonly DocumentHistoryHarness _h = new();

    private async Task<(string Path, Application.Documents.CheckpointSummary First, Application.Documents.CheckpointSummary Second)> TwoCheckpoints()
    {
        var path = _h.Create("a.xml=v1");
        var first = await _h.Service.CommitAsync(path, "First", _h.Ct);
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        _h.Edit(path, "a.xml=v2");
        var second = await _h.Service.CommitAsync(path, "Second", _h.Ct);
        return (path, first, second);
    }

    [Fact]
    public async Task Restore_of_a_clean_document_needs_no_safety_checkpoint()
    {
        var (path, first, _) = await TwoCheckpoints();

        var result = await _h.Service.RestoreAsync(path, first.Id, _h.Ct);

        Assert.Null(result.SafetyCheckpoint);
        Assert.Equal(first.Id, result.Restored.Id);
        Assert.True(result.Restored.IsHead);
    }

    [Fact]
    public async Task Restore_writes_the_restored_content_with_the_history_embedded()
    {
        var (path, first, second) = await TwoCheckpoints();

        await _h.Service.RestoreAsync(path, first.Id, _h.Ct);

        var file = _h.FileSystem.Get(path);
        Assert.Equal("a.xml=v1", _h.Embedder.ContentOf(file));
        var embedded = _h.Embedder.HistoryOf(file)!;
        Assert.Equal(first.Id, embedded.HeadId);
        Assert.Equal([first.Id, second.Id], embedded.Checkpoints.Select(c => c.Id));
    }

    [Fact]
    public async Task Restored_document_is_Clean_and_every_checkpoint_is_kept()
    {
        var (path, first, _) = await TwoCheckpoints();

        await _h.Service.RestoreAsync(path, first.Id, _h.Ct);
        var overview = await _h.Overview(path);

        Assert.Equal(WorkingState.Clean, overview.State);
        Assert.Equal(first.Id, overview.Head!.Id);
        Assert.Equal(2, overview.Checkpoints.Count);
    }

    [Fact]
    public async Task Restoring_the_current_checkpoint_is_harmless()
    {
        var (path, _, second) = await TwoCheckpoints();

        var result = await _h.Service.RestoreAsync(path, second.Id, _h.Ct);

        Assert.Null(result.SafetyCheckpoint);
        Assert.Equal("a.xml=v2", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
    }

    [Fact]
    public async Task Restore_of_a_modified_document_saves_the_edits_as_safety_checkpoint_first()
    {
        var (path, first, second) = await TwoCheckpoints();
        _h.Edit(path, "a.xml=unsaved");
        _h.Clock.Advance(TimeSpan.FromMinutes(5));
        _h.Identity.UserName = "carol";

        var result = await _h.Service.RestoreAsync(path, first.Id, _h.Ct);

        var safety = result.SafetyCheckpoint;
        Assert.NotNull(safety);
        Assert.Equal("Unsaved changes before restoring “First”", safety.Message);
        Assert.Equal("carol", safety.Author);
        Assert.Equal(_h.Clock.Now, safety.CreatedAt);
        Assert.Equal(second.Id, safety.ParentId);
        Assert.Equal("a.xml=v1", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
        Assert.Equal(3, (await _h.Overview(path)).Checkpoints.Count);
    }

    [Fact]
    public async Task Safety_checkpoint_preserves_the_unsaved_content()
    {
        var (path, first, _) = await TwoCheckpoints();
        _h.Edit(path, "a.xml=unsaved");

        var result = await _h.Service.RestoreAsync(path, first.Id, _h.Ct);
        await _h.Service.RestoreAsync(path, result.SafetyCheckpoint!.Id, _h.Ct);

        Assert.Equal("a.xml=unsaved", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
    }

    [Fact]
    public async Task Restore_can_go_forward_again()
    {
        var (path, first, second) = await TwoCheckpoints();
        await _h.Service.RestoreAsync(path, first.Id, _h.Ct);

        await _h.Service.RestoreAsync(path, second.Id, _h.Ct);

        Assert.Equal("a.xml=v2", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
        Assert.Equal(WorkingState.Clean, (await _h.Overview(path)).State);
    }

    [Fact]
    public async Task Restore_of_unknown_checkpoint_throws_and_leaves_the_file_alone()
    {
        var (path, _, _) = await TwoCheckpoints();
        var before = _h.FileSystem.Get(path);
        var writes = _h.FileSystem.Writes.Count;

        await Assert.ThrowsAsync<CheckpointNotFoundException>(() => _h.Service.RestoreAsync(path, CheckpointId.New(), _h.Ct));

        Assert.Same(before, _h.FileSystem.Get(path));
        Assert.Equal(writes, _h.FileSystem.Writes.Count);
    }

    [Fact]
    public async Task Restore_in_an_untracked_document_throws_CheckpointNotFound()
    {
        var path = _h.Create("a.xml=1");

        await Assert.ThrowsAsync<CheckpointNotFoundException>(() => _h.Service.RestoreAsync(path, CheckpointId.New(), _h.Ct));
    }

    [Fact]
    public async Task Restore_of_a_missing_file_throws_DocumentNotFound()
    {
        await Assert.ThrowsAsync<DocumentNotFoundException>(() => _h.Service.RestoreAsync("/docs/none.docx", CheckpointId.New(), _h.Ct));
    }

    [Fact]
    public async Task Restore_wraps_foreign_embedder_exceptions()
    {
        var (path, first, _) = await TwoCheckpoints();
        _h.Embedder.ExtractFailure = () => new InvalidDataException("nope");

        await Assert.ThrowsAsync<InvalidDocumentException>(() => _h.Service.RestoreAsync(path, first.Id, _h.Ct));
    }
}
