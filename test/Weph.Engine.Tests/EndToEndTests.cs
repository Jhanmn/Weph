using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.TestSupport;

namespace Weph.Engine.Tests;

public sealed class EndToEndTests : IDisposable
{
    private readonly EngineFixture _engine = new();

    public static TheoryData<string> Extensions => [".docx", ".xlsx", ".pptx"];

    public void Dispose() => _engine.Dispose();

    [Theory]
    [MemberData(nameof(Extensions))]
    public async Task Fresh_document_is_untracked(string extension)
    {
        var path = _engine.CreateFile("doc" + extension, Create(extension, "v1"));

        var overview = await _engine.Documents.GetOverviewAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(WorkingState.Untracked, overview.State);
        Assert.Empty(overview.Checkpoints);
        Assert.True(overview.CanCommit);
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public async Task Document_is_clean_right_after_commit(string extension)
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc" + extension, Create(extension, "v1"));

        await _engine.Documents.CommitAsync(path, "First", ct);
        var overview = await _engine.Documents.GetOverviewAsync(path, ct);

        Assert.Equal(WorkingState.Clean, overview.State);
        Assert.Empty(overview.PendingChanges);
        Assert.Single(overview.Checkpoints);
        Assert.True(overview.EmbeddedHistoryLength > 0);
        Assert.Equal("v1", Read(extension, File.ReadAllBytes(path)));
    }

    [Fact]
    public async Task Committing_an_unchanged_document_twice_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc.docx", OfficeDocuments.Word("v1"));
        await _engine.Documents.CommitAsync(path, "First", ct);

        await Assert.ThrowsAsync<NothingToCommitException>(() => _engine.Documents.CommitAsync(path, "Again", ct));
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public async Task Restore_brings_back_old_content_and_keeps_every_checkpoint(string extension)
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc" + extension, Create(extension, "v1"));
        var first = await _engine.Documents.CommitAsync(path, "First", ct);

        File.WriteAllBytes(path, Edit(extension, File.ReadAllBytes(path), "v2"));
        Assert.Equal(WorkingState.Modified, (await _engine.Documents.GetOverviewAsync(path, ct)).State);
        var second = await _engine.Documents.CommitAsync(path, "Second", ct);

        var result = await _engine.Documents.RestoreAsync(path, first.Id, ct);

        Assert.Null(result.SafetyCheckpoint);
        Assert.Equal("v1", Read(extension, File.ReadAllBytes(path)));
        var overview = await _engine.Documents.GetOverviewAsync(path, ct);
        Assert.Equal(WorkingState.Clean, overview.State);
        Assert.Equal(first.Id, overview.Head!.Id);
        Assert.Equal(2, overview.Checkpoints.Count);

        await _engine.Documents.RestoreAsync(path, second.Id, ct);
        Assert.Equal("v2", Read(extension, File.ReadAllBytes(path)));
        Assert.Equal(WorkingState.Clean, (await _engine.Documents.GetOverviewAsync(path, ct)).State);
    }

    /// <summary>
    /// The reported bug: WPS Office had the document open while Weph committed. Saving in WPS wrote
    /// its own copy (without Weph's history) over the file, so every commit seemed to replace the
    /// previous checkpoint.
    /// </summary>
    [Theory]
    [MemberData(nameof(Extensions))]
    public async Task Checkpoints_survive_an_editor_that_saves_over_the_embedded_history(string extension)
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc" + extension, Create(extension, "v1"));
        var first = await _engine.Documents.CommitAsync(path, "First", ct);

        File.WriteAllBytes(path, Create(extension, "v2")); // the editor's copy knows nothing of Weph
        var recovered = await _engine.Documents.GetOverviewAsync(path, ct);
        var second = await _engine.Documents.CommitAsync(path, "Second", ct);
        File.WriteAllBytes(path, Create(extension, "v3"));
        var third = await _engine.Documents.CommitAsync(path, "Third", ct);

        Assert.Equal(WorkingState.Modified, recovered.State);
        Assert.Equal(1, recovered.RecoveredCheckpointCount);
        var overview = await _engine.Documents.GetOverviewAsync(path, ct);
        Assert.Equal([third.Id, second.Id, first.Id], overview.Checkpoints.Select(c => c.Id));
        Assert.Equal(0, overview.RecoveredCheckpointCount);

        await _engine.Documents.RestoreAsync(path, first.Id, ct);
        Assert.Equal("v1", Read(extension, File.ReadAllBytes(path)));
    }

    [Fact]
    public async Task Overview_reports_a_document_that_is_open_in_another_app()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("Test Filewps.docx", OfficeDocuments.Word("v1"));
        File.WriteAllText(_engine.Directory.File(".~st Filewps.docx"), "lock");

        var overview = await _engine.Documents.GetOverviewAsync(path, ct);

        Assert.Equal("WPS Office", overview.OpenIn);
    }

    [Fact]
    public async Task Restore_with_uncommitted_edits_creates_a_safety_checkpoint()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc.docx", OfficeDocuments.Word("v1"));
        var first = await _engine.Documents.CommitAsync(path, "First", ct);
        File.WriteAllBytes(path, OfficeDocuments.EditWord(File.ReadAllBytes(path), "unsaved work"));

        var result = await _engine.Documents.RestoreAsync(path, first.Id, ct);

        Assert.NotNull(result.SafetyCheckpoint);
        var overview = await _engine.Documents.GetOverviewAsync(path, ct);
        Assert.Equal(2, overview.Checkpoints.Count);

        await _engine.Documents.RestoreAsync(path, result.SafetyCheckpoint.Id, ct);
        Assert.Equal("unsaved work", OfficeDocuments.ReadWord(File.ReadAllBytes(path)));
    }

    [Fact]
    public async Task Many_checkpoints_share_unchanged_parts()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc.docx", OfficeDocuments.AddWordImage(OfficeDocuments.Word("v0"), OfficeDocuments.Png));
        await _engine.Documents.CommitAsync(path, "v0", ct);
        var partsAfterFirst = (await _engine.Documents.GetOverviewAsync(path, ct)).StoredBlobCount;

        for (var i = 1; i <= 5; i++)
        {
            File.WriteAllBytes(path, OfficeDocuments.EditWord(File.ReadAllBytes(path), $"v{i}"));
            await _engine.Documents.CommitAsync(path, $"v{i}", ct);
        }

        var overview = await _engine.Documents.GetOverviewAsync(path, ct);
        Assert.Equal(6, overview.Checkpoints.Count);
        // Only document.xml changes per edit (plus re-serialised plumbing at most).
        Assert.InRange(overview.StoredBlobCount, partsAfterFirst + 5, partsAfterFirst + 5 * 3);
    }

    [Fact]
    public async Task Export_writes_a_history_free_copy()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc.docx", OfficeDocuments.Word("v1"));
        var first = await _engine.Documents.CommitAsync(path, "First", ct);
        File.WriteAllBytes(path, OfficeDocuments.EditWord(File.ReadAllBytes(path), "v2"));
        await _engine.Documents.CommitAsync(path, "Second", ct);
        var destination = _engine.Directory.File("export.docx");

        await _engine.Documents.ExportAsync(path, first.Id, destination, ct);

        var exported = File.ReadAllBytes(destination);
        Assert.Equal("v1", OfficeDocuments.ReadWord(exported));
        Assert.Empty(OfficeDocuments.CustomXmlPartUris(exported));
        Assert.Equal(WorkingState.Untracked, (await _engine.Documents.GetOverviewAsync(destination, ct)).State);
    }

    [Fact]
    public async Task Deleting_a_checkpoint_keeps_the_others_restorable()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc.docx", OfficeDocuments.Word("v1"));
        var first = await _engine.Documents.CommitAsync(path, "First", ct);
        File.WriteAllBytes(path, OfficeDocuments.EditWord(File.ReadAllBytes(path), "v2"));
        var second = await _engine.Documents.CommitAsync(path, "Second", ct);
        File.WriteAllBytes(path, OfficeDocuments.EditWord(File.ReadAllBytes(path), "v3"));
        await _engine.Documents.CommitAsync(path, "Third", ct);

        await _engine.Documents.DeleteAsync(path, second.Id, ct);
        await _engine.Documents.RestoreAsync(path, first.Id, ct);

        var overview = await _engine.Documents.GetOverviewAsync(path, ct);
        Assert.Equal(2, overview.Checkpoints.Count);
        Assert.Equal("v1", OfficeDocuments.ReadWord(File.ReadAllBytes(path)));
        Assert.Equal(WorkingState.Clean, overview.State);
    }

    [Fact]
    public async Task Tracked_files_survive_a_new_container()
    {
        var ct = TestContext.Current.CancellationToken;
        var path = _engine.CreateFile("doc.docx", OfficeDocuments.Word("v1"));
        await _engine.Tracking.TrackAsync(path, ct);

        var files = await _engine.Tracking.GetAllAsync(ct);

        Assert.Equal(path, Assert.Single(files).Path);
    }

    private static byte[] Create(string extension, string text) => extension switch
    {
        ".docx" => OfficeDocuments.Word(text),
        ".xlsx" => OfficeDocuments.Excel(text),
        _ => OfficeDocuments.PowerPoint(text),
    };

    private static byte[] Edit(string extension, byte[] current, string text) => extension switch
    {
        ".docx" => OfficeDocuments.EditWord(current, text),
        ".xlsx" => OfficeDocuments.EditExcel(current, text),
        _ => OfficeDocuments.EditPowerPoint(current, text),
    };

    private static string Read(string extension, byte[] package) => extension switch
    {
        ".docx" => OfficeDocuments.ReadWord(package),
        ".xlsx" => OfficeDocuments.ReadExcel(package),
        _ => OfficeDocuments.ReadPowerPoint(package),
    };
}
