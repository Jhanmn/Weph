using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Infrastructure.Embedding;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.TestSupport;
using static Weph.Engine.Infrastructure.Tests.TestHelpers;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class FileHistoryBackupTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly WephStorageOptions _options;
    private readonly FileHistoryBackup _backup;

    public FileHistoryBackupTests()
    {
        _options = new WephStorageOptions(_directory.File("appdata"));
        _backup = new FileHistoryBackup(_options, new HistoryXmlSerializer());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Document(string name = "report.docx") => _directory.File(name);

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Load_without_a_backup_returns_null()
    {
        Assert.Null(await _backup.LoadAsync(Document(), Ct));
    }

    [Fact]
    public async Task Save_then_load_roundtrips_the_history()
    {
        var history = HistoryOf(Zip(("a.xml", "1")), Zip(("a.xml", "2")));

        await _backup.SaveAsync(Document(), history, Ct);
        var loaded = await _backup.LoadAsync(Document(), Ct);

        Assert.NotNull(loaded);
        Assert.Equal(history.Checkpoints.Select(c => c.Id), loaded.Checkpoints.Select(c => c.Id));
        Assert.Equal(history.HeadId, loaded.HeadId);
        Assert.Equal(history.Blobs.Count, loaded.Blobs.Count);
    }

    [Fact]
    public async Task Backups_are_kept_per_document()
    {
        await _backup.SaveAsync(Document("a.docx"), HistoryOf(Zip(("a.xml", "1"))), Ct);

        Assert.Null(await _backup.LoadAsync(Document("b.docx"), Ct));
        Assert.NotEqual(_backup.GetBackupPath(Document("a.docx")), _backup.GetBackupPath(Document("b.docx")));
    }

    [Fact]
    public void Backups_live_in_the_history_folder_of_the_data_directory()
    {
        var path = _backup.GetBackupPath(Document());

        Assert.Equal(_options.HistoryBackupDirectory, Path.GetDirectoryName(path));
        Assert.EndsWith(".xml", path, StringComparison.Ordinal);
    }

    [Fact]
    public void Relative_and_absolute_paths_share_one_backup()
    {
        var absolute = Path.Combine(Environment.CurrentDirectory, "report.docx");

        Assert.Equal(_backup.GetBackupPath(absolute), _backup.GetBackupPath("report.docx"));
    }

    [Fact]
    public async Task Saving_overwrites_the_previous_backup_and_leaves_no_temporary_file()
    {
        await _backup.SaveAsync(Document(), HistoryOf(Zip(("a.xml", "1"))), Ct);
        var newer = HistoryOf(Zip(("a.xml", "1")), Zip(("a.xml", "2")));

        await _backup.SaveAsync(Document(), newer, Ct);

        Assert.Equal(2, (await _backup.LoadAsync(Document(), Ct))!.Checkpoints.Count);
        Assert.Single(Directory.GetFiles(_options.HistoryBackupDirectory));
    }

    [Fact]
    public async Task Saving_an_empty_history_removes_the_backup()
    {
        await _backup.SaveAsync(Document(), HistoryOf(Zip(("a.xml", "1"))), Ct);

        await _backup.SaveAsync(Document(), new CheckpointHistory(), Ct);

        Assert.Null(await _backup.LoadAsync(Document(), Ct));
        Assert.False(File.Exists(_backup.GetBackupPath(Document())));
    }

    [Fact]
    public async Task A_damaged_backup_is_ignored()
    {
        var path = _backup.GetBackupPath(Document());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "<not-a-history/>", Ct);

        Assert.Null(await _backup.LoadAsync(Document(), Ct));
    }

    [Theory]
    [InlineData("2147483648")]
    [InlineData("x")]
    public async Task A_backup_with_a_damaged_blob_length_is_ignored(string damagedLength)
    {
        await _backup.SaveAsync(Document(), HistoryOf(Zip(("a.xml", "1"))), Ct);
        var path = _backup.GetBackupPath(Document());
        var xml = System.Xml.Linq.XDocument.Load(path);
        var blob = xml.Descendants().First(e => e.Name.LocalName == "blob");
        blob.SetAttributeValue("length", damagedLength);
        xml.Save(path);

        Assert.Null(await _backup.LoadAsync(Document(), Ct));
    }

    [Fact]
    public async Task A_backup_that_lacks_a_blob_is_ignored()
    {
        await _backup.SaveAsync(Document(), HistoryOf(Zip(("a.xml", "1"))), Ct);
        var path = _backup.GetBackupPath(Document());
        var xml = System.Xml.Linq.XDocument.Load(path);
        xml.Descendants().First(e => e.Name.LocalName == "blob").Remove();
        xml.Save(path);

        Assert.Null(await _backup.LoadAsync(Document(), Ct));
    }

    [Fact]
    public async Task Deleted_ids_survive_the_roundtrip()
    {
        var history = HistoryOf(Zip(("a.xml", "1")), Zip(("a.xml", "2")));
        var deleted = history.Checkpoints[0].Id;
        history.Remove(deleted);

        await _backup.SaveAsync(Document(), history, Ct);

        Assert.Equal([deleted], (await _backup.LoadAsync(Document(), Ct))!.DeletedIds);
    }

    [Fact]
    public async Task Concurrent_saves_do_not_collide()
    {
        var histories = Enumerable.Range(1, 8).Select(i => HistoryOf(Zip(("a.xml", i.ToString(System.Globalization.CultureInfo.InvariantCulture))))).ToList();

        await Task.WhenAll(histories.Select(h => Task.Run(() => _backup.SaveAsync(Document(), h, Ct), Ct)));

        Assert.NotNull(await _backup.LoadAsync(Document(), Ct));
    }
}
