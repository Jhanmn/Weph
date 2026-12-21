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
}
