namespace Weph.Engine.Application.Ports;

public interface IFileSystem
{
    bool FileExists(string path);

    FileMetadata GetMetadata(string path);

    Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Replaces the file atomically, so a crash never leaves a half-written document.</summary>
    Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken = default);
}

public sealed record FileMetadata(long Length, DateTimeOffset LastWriteTime);
