using Weph.Engine.Application.Tests.Fakes;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Application.Tests;

public sealed class DocumentHistoryServiceExportDeleteTests
{
    private readonly DocumentHistoryHarness _h = new();

    private async Task<(string Path, Application.Documents.CheckpointSummary First, Application.Documents.CheckpointSummary Second)> TwoCheckpoints()
    {
        var path = _h.Create("a.xml=v1", "shared.xml=S");
        var first = await _h.Service.CommitAsync(path, "First", _h.Ct);
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        _h.Edit(path, "a.xml=v2", "shared.xml=S");
        var second = await _h.Service.CommitAsync(path, "Second", _h.Ct);
        return (path, first, second);
    }

    // ---------- Export

    [Fact]
    public async Task Export_writes_the_checkpoint_content_without_history()
    {
        var (path, first, _) = await TwoCheckpoints();

        await _h.Service.ExportAsync(path, first.Id, "/out/old.docx", _h.Ct);

        var exported = _h.FileSystem.Get("/out/old.docx");
        Assert.Equal("a.xml=v1|shared.xml=S", FakePackage.Text(exported));
        Assert.Null(_h.Embedder.HistoryOf(exported));
    }

    [Fact]
    public async Task Export_leaves_the_source_document_untouched()
    {
        var (path, first, _) = await TwoCheckpoints();
        var before = _h.FileSystem.Get(path);
        var writes = _h.FileSystem.Writes.Count;

        await _h.Service.ExportAsync(path, first.Id, "/out/old.docx", _h.Ct);

        Assert.Same(before, _h.FileSystem.Get(path));
        Assert.Equal(writes + 1, _h.FileSystem.Writes.Count);
    }

    [Fact]
    public async Task Export_to_a_different_document_kind_is_refused()
    {
        var (path, first, _) = await TwoCheckpoints();

        var exception = await Assert.ThrowsAsync<WephException>(() => _h.Service.ExportAsync(path, first.Id, "/out/old.xlsx", _h.Ct));

        Assert.Contains("Word", exception.Message);
        Assert.False(_h.FileSystem.Has("/out/old.xlsx"));
    }

    [Fact]
    public async Task Export_accepts_another_extension_of_the_same_kind()
    {
        var (path, first, _) = await TwoCheckpoints();

        await _h.Service.ExportAsync(path, first.Id, "/out/old.docm", _h.Ct);

        Assert.True(_h.FileSystem.Has("/out/old.docm"));
    }

    [Fact]
    public async Task Export_to_an_unsupported_extension_throws()
    {
        var (path, first, _) = await TwoCheckpoints();

        await Assert.ThrowsAsync<UnsupportedDocumentException>(() => _h.Service.ExportAsync(path, first.Id, "/out/old.txt", _h.Ct));
    }

    [Theory]
    [InlineData("/docs/report.docx")]
    [InlineData("/docs/./report.docx")]
    [InlineData("/docs/sub/../report.docx")]
    public async Task Export_onto_the_source_document_is_refused(string destination)
    {
        var (path, first, _) = await TwoCheckpoints();
        var writes = _h.FileSystem.Writes.Count;

        var exception = await Assert.ThrowsAsync<WephException>(() => _h.Service.ExportAsync(path, first.Id, destination, _h.Ct));

        Assert.Contains("different file", exception.Message);
        Assert.Equal(writes, _h.FileSystem.Writes.Count);
    }

    [Fact]
    public async Task Export_to_a_path_differing_only_in_case_is_allowed_on_case_sensitive_file_systems()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "File system is case-insensitive here.");
        var (path, first, _) = await TwoCheckpoints();

        await _h.Service.ExportAsync(path, first.Id, "/docs/REPORT.docx", _h.Ct);

        Assert.True(_h.FileSystem.Has("/docs/REPORT.docx"));
    }

    [Fact]
    public async Task Export_of_unknown_checkpoint_throws_and_writes_nothing()
    {
        var (path, _, _) = await TwoCheckpoints();

        await Assert.ThrowsAsync<CheckpointNotFoundException>(() => _h.Service.ExportAsync(path, CheckpointId.New(), "/out/x.docx", _h.Ct));

        Assert.False(_h.FileSystem.Has("/out/x.docx"));
    }

    [Fact]
    public async Task Export_of_missing_source_throws_DocumentNotFound()
    {
        await Assert.ThrowsAsync<DocumentNotFoundException>(() => _h.Service.ExportAsync("/docs/none.docx", CheckpointId.New(), "/out/x.docx", _h.Ct));
    }

    [Fact]
    public async Task Export_rejects_blank_paths()
    {
        var (path, first, _) = await TwoCheckpoints();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => _h.Service.ExportAsync(path, first.Id, " ", _h.Ct));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _h.Service.ExportAsync("", first.Id, "/out/x.docx", _h.Ct));
    }

    // ---------- Delete

    [Fact]
    public async Task Delete_removes_a_checkpoint_and_rewrites_the_document()
    {
        var (path, first, second) = await TwoCheckpoints();

        await _h.Service.DeleteAsync(path, first.Id, _h.Ct);

        var overview = await _h.Overview(path);
        Assert.Equal([second.Id], overview.Checkpoints.Select(c => c.Id));
        Assert.Equal(second.Id, overview.Head!.Id);
    }

    [Fact]
    public async Task Delete_keeps_the_working_content()
    {
        var (path, first, _) = await TwoCheckpoints();

        await _h.Service.DeleteAsync(path, first.Id, _h.Ct);

        Assert.Equal("a.xml=v2|shared.xml=S", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
        Assert.Equal(Weph.Engine.Domain.Documents.WorkingState.Clean, (await _h.Overview(path)).State);
    }

    [Fact]
    public async Task Delete_keeps_uncommitted_edits()
    {
        var (path, first, _) = await TwoCheckpoints();
        _h.Edit(path, "a.xml=unsaved", "shared.xml=S");

        await _h.Service.DeleteAsync(path, first.Id, _h.Ct);

        Assert.Equal("a.xml=unsaved|shared.xml=S", _h.Embedder.ContentOf(_h.FileSystem.Get(path)));
        Assert.Equal(Weph.Engine.Domain.Documents.WorkingState.Modified, (await _h.Overview(path)).State);
    }

    [Fact]
    public async Task Delete_prunes_content_only_the_removed_checkpoint_used()
    {
        var (path, first, _) = await TwoCheckpoints();
        var before = await _h.Overview(path);

        await _h.Service.DeleteAsync(path, first.Id, _h.Ct);
        var after = await _h.Overview(path);

        Assert.Equal(3, before.StoredBlobCount);
        Assert.Equal(2, after.StoredBlobCount); // "v1" is gone, "v2" and the shared part remain
        Assert.True(after.StoredContentLength < before.StoredContentLength);
    }

    [Fact]
    public async Task Delete_of_the_current_checkpoint_is_refused_and_does_not_write()
    {
        var (path, _, second) = await TwoCheckpoints();
        var writes = _h.FileSystem.Writes.Count;

        await Assert.ThrowsAsync<WephException>(() => _h.Service.DeleteAsync(path, second.Id, _h.Ct));

        Assert.Equal(writes, _h.FileSystem.Writes.Count);
        Assert.Equal(2, (await _h.Overview(path)).Checkpoints.Count);
    }

    [Fact]
    public async Task Delete_of_unknown_checkpoint_throws()
    {
        var (path, _, _) = await TwoCheckpoints();

        await Assert.ThrowsAsync<CheckpointNotFoundException>(() => _h.Service.DeleteAsync(path, CheckpointId.New(), _h.Ct));
    }

    [Fact]
    public async Task Delete_of_missing_file_throws_DocumentNotFound()
    {
        await Assert.ThrowsAsync<DocumentNotFoundException>(() => _h.Service.DeleteAsync("/docs/none.docx", CheckpointId.New(), _h.Ct));
    }

    [Fact]
    public async Task Delete_reparents_following_checkpoints()
    {
        var (path, first, second) = await TwoCheckpoints();
        _h.Edit(path, "a.xml=v3", "shared.xml=S");
        var third = await _h.Service.CommitAsync(path, "Third", _h.Ct);

        await _h.Service.DeleteAsync(path, second.Id, _h.Ct);

        var overview = await _h.Overview(path);
        var thirdSummary = overview.Checkpoints.Single(c => c.Id == third.Id);
        Assert.Equal(first.Id, thirdSummary.ParentId);
    }
}
