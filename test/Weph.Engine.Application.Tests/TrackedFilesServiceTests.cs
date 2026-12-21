using Weph.Engine.Application.Ports;
using Weph.Engine.Application.Tests.Fakes;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Tracking;

namespace Weph.Engine.Application.Tests;

public sealed class TrackedFilesServiceTests
{
    private readonly InMemoryTrackedFileRepository _repository = new();
    private readonly InMemoryFileSystem _fileSystem = new();
    private readonly FakeClock _clock = new();
    private readonly TrackedFilesService _service;

    public TrackedFilesServiceTests()
    {
        _service = new TrackedFilesService(_repository, _fileSystem, _clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Full(string name) => Path.Combine(Path.GetTempPath(), "weph-app-tests", name);

    private string Existing(string name)
    {
        var path = Full(name);
        _fileSystem.Put(path, [1, 2, 3]);
        return path;
    }

    [Fact]
    public async Task GetAll_is_empty_without_tracked_files()
    {
        Assert.Empty(await _service.GetAllAsync(Ct));
    }

    [Fact]
    public async Task Track_adds_the_file_with_current_time_and_persists_it()
    {
        var path = Existing("a.docx");
        _clock.Now = new DateTimeOffset(2031, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var tracked = await _service.TrackAsync(path, Ct);

        Assert.Equal(path, tracked.Path);
        Assert.Equal(_clock.Now, tracked.AddedAt);
        var stored = Assert.Single(_repository.Files);
        Assert.Equal(tracked, stored);
        Assert.Equal(1, _repository.SaveCalls);
    }

    [Fact]
    public async Task Track_normalizes_the_path()
    {
        var path = Existing("a.docx");

        var tracked = await _service.TrackAsync(Path.Combine(Path.GetDirectoryName(path)!, "sub", "..", "a.docx"), Ct);

        Assert.Equal(path, tracked.Path);
    }

    [Fact]
    public async Task Track_is_idempotent_and_returns_the_existing_entry()
    {
        var path = Existing("a.docx");
        var first = await _service.TrackAsync(path, Ct);
        _clock.Advance(TimeSpan.FromDays(1));

        var second = await _service.TrackAsync(path, Ct);

        Assert.Equal(first, second);
        Assert.Equal(first.AddedAt, second.AddedAt);
        Assert.Single(_repository.Files);
        Assert.Equal(1, _repository.SaveCalls);
    }

    [Fact]
    public async Task Track_recognizes_an_equivalent_path_spelling_as_the_same_file()
    {
        var path = Existing("a.docx");
        await _service.TrackAsync(path, Ct);

        await _service.TrackAsync(Path.Combine(Path.GetDirectoryName(path)!, ".", "a.docx"), Ct);

        Assert.Single(_repository.Files);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("legacy.doc")]
    [InlineData("noextension")]
    public async Task Track_rejects_unsupported_extensions(string name)
    {
        var path = Existing(name);

        await Assert.ThrowsAsync<UnsupportedDocumentException>(() => _service.TrackAsync(path, Ct));

        Assert.Empty(_repository.Files);
        Assert.Equal(0, _repository.SaveCalls);
    }

    [Fact]
    public async Task Track_rejects_missing_files()
    {
        var exception = await Assert.ThrowsAsync<DocumentNotFoundException>(() => _service.TrackAsync(Full("missing.docx"), Ct));

        Assert.Equal(Full("missing.docx"), exception.Path);
        Assert.Empty(_repository.Files);
    }

    [Fact]
    public async Task Track_checks_the_extension_before_the_file_system()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        var service = new TrackedFilesService(_repository, fileSystem, _clock);

        await Assert.ThrowsAsync<UnsupportedDocumentException>(() => service.TrackAsync(Full("x.txt"), Ct));

        fileSystem.DidNotReceiveWithAnyArgs().FileExists(default!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Track_rejects_blank_paths(string? path)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _service.TrackAsync(path!, Ct));
    }

    [Fact]
    public async Task Track_accepts_every_office_family()
    {
        foreach (var name in new[] { "a.docx", "b.xlsx", "c.pptx", "d.DOCM" })
        {
            await _service.TrackAsync(Existing(name), Ct);
        }

        Assert.Equal(4, _repository.Files.Count);
    }

    [Fact]
    public async Task Track_keeps_previously_tracked_files()
    {
        await _service.TrackAsync(Existing("a.docx"), Ct);

        await _service.TrackAsync(Existing("b.docx"), Ct);

        Assert.Equal(["a.docx", "b.docx"], _repository.Files.Select(f => f.FileName));
    }

    [Fact]
    public async Task Untrack_removes_the_file_and_persists()
    {
        var path = Existing("a.docx");
        await _service.TrackAsync(path, Ct);
        await _service.TrackAsync(Existing("b.docx"), Ct);

        await _service.UntrackAsync(path, Ct);

        Assert.Equal(["b.docx"], _repository.Files.Select(f => f.FileName));
        Assert.Equal(3, _repository.SaveCalls);
    }

    [Fact]
    public async Task Untrack_works_for_files_that_no_longer_exist()
    {
        var path = Existing("a.docx");
        await _service.TrackAsync(path, Ct);
        _fileSystem.Remove(path);

        await _service.UntrackAsync(path, Ct);

        Assert.Empty(_repository.Files);
    }

    [Fact]
    public async Task Untrack_of_an_unknown_file_does_not_save()
    {
        await _service.TrackAsync(Existing("a.docx"), Ct);

        await _service.UntrackAsync(Full("other.docx"), Ct);

        Assert.Single(_repository.Files);
        Assert.Equal(1, _repository.SaveCalls);
    }

    [Fact]
    public async Task Untrack_rejects_blank_paths()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _service.UntrackAsync(" ", Ct));
    }

    [Fact]
    public async Task GetAll_sorts_by_file_name_ignoring_case()
    {
        foreach (var name in new[] { "zebra.docx", "Apple.xlsx", "mango.pptx", "banana.docx" })
        {
            await _service.TrackAsync(Existing(name), Ct);
        }

        var all = await _service.GetAllAsync(Ct);

        Assert.Equal(["Apple.xlsx", "banana.docx", "mango.pptx", "zebra.docx"], all.Select(f => f.FileName));
    }

    [Fact]
    public async Task GetAll_does_not_depend_on_repository_order()
    {
        var repository = Substitute.For<ITrackedFileRepository>();
        var added = DateTimeOffset.UnixEpoch;
        repository.LoadAsync(Arg.Any<CancellationToken>()).Returns(
            [new TrackedFile(Full("b.docx"), added), new TrackedFile(Full("a.docx"), added)]);
        var service = new TrackedFilesService(repository, _fileSystem, _clock);

        var all = await service.GetAllAsync(Ct);

        Assert.Equal(["a.docx", "b.docx"], all.Select(f => f.FileName));
    }

    [Fact]
    public async Task Concurrent_tracking_of_different_files_loses_no_entry()
    {
        var paths = Enumerable.Range(0, 20).Select(i => Existing($"file{i:D2}.docx")).ToList();

        await Task.WhenAll(paths.Select(p => _service.TrackAsync(p, Ct)));

        Assert.Equal(20, _repository.Files.Count);
    }

    [Fact]
    public async Task Concurrent_tracking_of_the_same_file_adds_it_once()
    {
        var path = Existing("a.docx");

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _service.TrackAsync(path, Ct)));

        Assert.Single(_repository.Files);
    }

    private sealed class InMemoryTrackedFileRepository : ITrackedFileRepository
    {
        public List<TrackedFile> Files { get; private set; } = [];

        public int SaveCalls { get; private set; }

        public async Task<IReadOnlyList<TrackedFile>> LoadAsync(CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return [.. Files];
        }

        public async Task SaveAsync(IReadOnlyList<TrackedFile> files, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            SaveCalls++;
            Files = [.. files];
        }
    }
}
