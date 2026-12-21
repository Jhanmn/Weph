using System.Text.Json;
using Weph.Engine.Domain.Tracking;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.TestSupport;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class JsonTrackedFileRepositoryTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly WephStorageOptions _options;
    private readonly JsonTrackedFileRepository _repository;

    public JsonTrackedFileRepositoryTests()
    {
        _options = new WephStorageOptions(_directory.File("appdata"));
        _repository = new JsonTrackedFileRepository(_options);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    private static TrackedFile Tracked(string name, int day) =>
        new(Path.Combine(Path.GetTempPath(), "weph-repo-tests", name), new DateTimeOffset(2026, 1, day, 10, 20, 30, TimeSpan.FromHours(2)));

    [Fact]
    public async Task Load_without_a_file_returns_empty()
    {
        Assert.Empty(await _repository.LoadAsync(Ct));
        Assert.False(Directory.Exists(_options.DataDirectory));
    }

    [Fact]
    public async Task Save_then_load_roundtrips_paths_and_timestamps()
    {
        var files = new[] { Tracked("a.docx", 1), Tracked("b.xlsx", 2), Tracked("ü ä.pptx", 3) };

        await _repository.SaveAsync(files, Ct);
        var loaded = await _repository.LoadAsync(Ct);

        Assert.Equal(files, loaded);
        Assert.Equal(files.Select(f => f.AddedAt.Offset), loaded.Select(f => f.AddedAt.Offset));
    }

    [Fact]
    public async Task Save_preserves_order()
    {
        var files = new[] { Tracked("z.docx", 1), Tracked("a.docx", 2), Tracked("m.docx", 3) };

        await _repository.SaveAsync(files, Ct);

        Assert.Equal(["z.docx", "a.docx", "m.docx"], (await _repository.LoadAsync(Ct)).Select(f => f.FileName));
    }

    [Fact]
    public async Task Save_creates_the_data_directory()
    {
        await _repository.SaveAsync([Tracked("a.docx", 1)], Ct);

        Assert.True(File.Exists(_options.TrackedFilesPath));
    }

    [Fact]
    public async Task Save_overwrites_the_previous_list()
    {
        await _repository.SaveAsync([Tracked("a.docx", 1), Tracked("b.docx", 2)], Ct);

        await _repository.SaveAsync([Tracked("c.docx", 3)], Ct);

        Assert.Equal(["c.docx"], (await _repository.LoadAsync(Ct)).Select(f => f.FileName));
    }

    [Fact]
    public async Task Saving_an_empty_list_loads_as_empty()
    {
        await _repository.SaveAsync([Tracked("a.docx", 1)], Ct);

        await _repository.SaveAsync([], Ct);

        Assert.Empty(await _repository.LoadAsync(Ct));
    }

    [Fact]
    public async Task Save_leaves_no_temporary_file_behind()
    {
        await _repository.SaveAsync([Tracked("a.docx", 1)], Ct);
        await _repository.SaveAsync([Tracked("b.docx", 1)], Ct);

        Assert.Equal([_options.TrackedFilesPath], Directory.GetFileSystemEntries(_options.DataDirectory));
    }

    [Fact]
    public async Task Saved_file_is_json_array()
    {
        await _repository.SaveAsync([Tracked("a.docx", 1)], Ct);

        var json = await File.ReadAllTextAsync(_options.TrackedFilesPath, Ct);

        Assert.StartsWith("[", json.TrimStart());
        Assert.Contains("a.docx", json);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("this is not json")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{\"Path\":\"/x/a.docx\"}")] // an object instead of an array
    [InlineData("[1, 2, 3]")]
    [InlineData("[{\"Path\":")]
    public async Task Corrupt_json_loads_as_empty(string content)
    {
        Directory.CreateDirectory(_options.DataDirectory);
        await File.WriteAllTextAsync(_options.TrackedFilesPath, content, Ct);

        Assert.Empty(await _repository.LoadAsync(Ct));
    }

    [Fact]
    public async Task Json_null_loads_as_empty()
    {
        Directory.CreateDirectory(_options.DataDirectory);
        await File.WriteAllTextAsync(_options.TrackedFilesPath, "null", Ct);

        Assert.Empty(await _repository.LoadAsync(Ct));
    }

    [Fact]
    public async Task Binary_garbage_loads_as_empty()
    {
        Directory.CreateDirectory(_options.DataDirectory);
        var bytes = new byte[256];
        new Random(3).NextBytes(bytes);
        await File.WriteAllBytesAsync(_options.TrackedFilesPath, bytes, Ct);

        Assert.Empty(await _repository.LoadAsync(Ct));
    }

    [Fact]
    public async Task Entries_without_a_path_are_skipped()
    {
        Directory.CreateDirectory(_options.DataDirectory);
        var good = Path.Combine(Path.GetTempPath(), "good.docx");
        var json = $$"""
            [
              { "Path": "", "AddedAt": "2026-01-01T00:00:00+00:00" },
              { "Path": "   ", "AddedAt": "2026-01-01T00:00:00+00:00" },
              { "AddedAt": "2026-01-01T00:00:00+00:00" },
              { "Path": {{JsonSerializer.Serialize(good)}}, "AddedAt": "2026-01-01T00:00:00+00:00" }
            ]
            """;
        await File.WriteAllTextAsync(_options.TrackedFilesPath, json, Ct);

        var loaded = await _repository.LoadAsync(Ct);

        Assert.Equal([good], loaded.Select(f => f.Path));
    }

    [Fact]
    public async Task A_damaged_list_can_be_replaced_by_saving()
    {
        Directory.CreateDirectory(_options.DataDirectory);
        await File.WriteAllTextAsync(_options.TrackedFilesPath, "garbage", Ct);

        await _repository.SaveAsync([Tracked("a.docx", 1)], Ct);

        Assert.Single(await _repository.LoadAsync(Ct));
    }

    [Fact]
    public async Task Save_rejects_null()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _repository.SaveAsync(null!, Ct));
    }

    [Fact]
    public void Tracked_files_path_lives_in_the_data_directory()
    {
        Assert.Equal(Path.Combine(_options.DataDirectory, "tracked-files.json"), _options.TrackedFilesPath);
    }

    [Fact]
    public void Default_options_point_to_a_Weph_folder_in_the_application_data_directory()
    {
        var options = WephStorageOptions.Default;

        Assert.True(Path.IsPathRooted(options.DataDirectory));
        Assert.Equal("Weph", Path.GetFileName(options.DataDirectory));
        Assert.EndsWith("tracked-files.json", options.TrackedFilesPath, StringComparison.Ordinal);
    }
}
