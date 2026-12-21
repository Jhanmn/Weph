using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Infrastructure.Platform;
using Weph.Engine.TestSupport;
using static Weph.Engine.Infrastructure.Tests.TestHelpers;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class PhysicalFileSystemTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly PhysicalFileSystem _fileSystem = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    // ---------- FileExists / metadata

    [Fact]
    public void FileExists_reflects_the_file_system()
    {
        var path = _directory.File("a.docx");

        Assert.False(_fileSystem.FileExists(path));
        File.WriteAllBytes(path, [1]);
        Assert.True(_fileSystem.FileExists(path));
    }

    [Fact]
    public void FileExists_is_false_for_directories()
    {
        Assert.False(_fileSystem.FileExists(_directory.Path));
    }

    [Fact]
    public void GetMetadata_returns_length_and_utc_write_time()
    {
        var path = _directory.File("a.docx");
        File.WriteAllBytes(path, new byte[123]);
        var stamp = new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);

        var metadata = _fileSystem.GetMetadata(path);

        Assert.Equal(123, metadata.Length);
        Assert.Equal(new DateTimeOffset(stamp), metadata.LastWriteTime);
        Assert.Equal(TimeSpan.Zero, metadata.LastWriteTime.Offset);
    }

    [Fact]
    public void GetMetadata_of_a_missing_file_throws_DocumentNotFound()
    {
        var path = _directory.File("missing.docx");

        var exception = Assert.Throws<DocumentNotFoundException>(() => _fileSystem.GetMetadata(path));

        Assert.Equal(path, exception.Path);
    }

    // ---------- Read

    [Fact]
    public async Task ReadAllBytes_returns_the_file_content()
    {
        var path = _directory.File("a.bin");
        var content = Enumerable.Range(0, 5000).Select(i => (byte)(i % 251)).ToArray();
        await File.WriteAllBytesAsync(path, content, Ct);

        Assert.Equal(content, await _fileSystem.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task ReadAllBytes_handles_empty_files()
    {
        var path = _directory.File("empty.bin");
        await File.WriteAllBytesAsync(path, [], Ct);

        Assert.Empty(await _fileSystem.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task ReadAllBytes_of_a_missing_file_throws_DocumentNotFound()
    {
        await Assert.ThrowsAsync<DocumentNotFoundException>(() => _fileSystem.ReadAllBytesAsync(_directory.File("missing.docx"), Ct));
    }

    [Fact]
    public async Task ReadAllBytes_in_a_missing_directory_throws_DocumentNotFound()
    {
        var path = Path.Combine(_directory.Path, "no-such-dir", "a.docx");

        var exception = await Assert.ThrowsAsync<DocumentNotFoundException>(() => _fileSystem.ReadAllBytesAsync(path, Ct));

        Assert.Equal(path, exception.Path);
    }

    [Fact]
    public async Task ReadAllBytes_works_while_another_handle_has_the_file_open_for_writing()
    {
        var path = _directory.File("open.docx");
        await File.WriteAllBytesAsync(path, [1, 2, 3], Ct);
        await using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal([1, 2, 3], await _fileSystem.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task ReadAllBytes_of_an_exclusively_locked_file_throws_DocumentLocked_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Exclusive file locks are only enforced on Windows.");
        var path = _directory.File("locked.docx");
        await File.WriteAllBytesAsync(path, [1], Ct);
        await using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await Assert.ThrowsAsync<DocumentLockedException>(() => _fileSystem.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task ReadAllBytes_honors_cancellation()
    {
        var path = _directory.File("a.bin");
        await File.WriteAllBytesAsync(path, new byte[1000], Ct);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _fileSystem.ReadAllBytesAsync(path, cancelled.Token));
    }

    // ---------- Write

    [Fact]
    public async Task WriteAllBytes_creates_the_file()
    {
        var path = _directory.File("new.docx");

        await _fileSystem.WriteAllBytesAsync(path, Utf8("hello"), Ct);

        Assert.Equal(Utf8("hello"), await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task WriteAllBytes_replaces_an_existing_file()
    {
        var path = _directory.File("a.docx");
        await File.WriteAllBytesAsync(path, Utf8("a much longer previous content"), Ct);

        await _fileSystem.WriteAllBytesAsync(path, Utf8("short"), Ct);

        Assert.Equal(Utf8("short"), await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task WriteAllBytes_writes_empty_content()
    {
        var path = _directory.File("empty.docx");
        await File.WriteAllBytesAsync(path, [1, 2, 3], Ct);

        await _fileSystem.WriteAllBytesAsync(path, [], Ct);

        Assert.Empty(await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task WriteAllBytes_creates_missing_directories()
    {
        var path = Path.Combine(_directory.Path, "one", "two", "three", "a.docx");

        await _fileSystem.WriteAllBytesAsync(path, [1, 2, 3], Ct);

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task WriteAllBytes_leaves_no_temporary_files_behind()
    {
        var path = _directory.File("a.docx");

        await _fileSystem.WriteAllBytesAsync(path, [1], Ct);
        await _fileSystem.WriteAllBytesAsync(path, [2], Ct);
        await _fileSystem.WriteAllBytesAsync(path, [3], Ct);

        var files = Directory.GetFileSystemEntries(_directory.Path);
        Assert.Equal([path], files);
    }

    [Fact]
    public async Task WriteAllBytes_keeps_the_old_content_and_cleans_up_when_cancelled()
    {
        var path = _directory.File("a.docx");
        await File.WriteAllBytesAsync(path, [9, 9, 9], Ct);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _fileSystem.WriteAllBytesAsync(path, [1], cancelled.Token));

        Assert.Equal([9, 9, 9], await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal([path], Directory.GetFileSystemEntries(_directory.Path));
    }

    [Fact]
    public async Task WriteAllBytes_cleans_up_the_temporary_file_when_the_target_cannot_be_replaced()
    {
        // A directory is in the way, so the final move fails.
        var path = _directory.File("blocked.docx");
        Directory.CreateDirectory(path);
        await File.WriteAllTextAsync(Path.Combine(path, "inner.txt"), "x", Ct);

        await Assert.ThrowsAnyAsync<Exception>(() => _fileSystem.WriteAllBytesAsync(path, [1], Ct));

        Assert.Equal([path], Directory.GetFileSystemEntries(_directory.Path));
    }

    [Fact]
    public async Task WriteAllBytes_rejects_null_content()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _fileSystem.WriteAllBytesAsync(_directory.File("a.docx"), null!, Ct));
    }

    [Fact]
    public async Task Written_file_can_be_read_back_with_metadata()
    {
        var path = _directory.File("a.docx");

        await _fileSystem.WriteAllBytesAsync(path, new byte[77], Ct);

        Assert.True(_fileSystem.FileExists(path));
        Assert.Equal(77, _fileSystem.GetMetadata(path).Length);
        Assert.Equal(new byte[77], await _fileSystem.ReadAllBytesAsync(path, Ct));
    }
}
