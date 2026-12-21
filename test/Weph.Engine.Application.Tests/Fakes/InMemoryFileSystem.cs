using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Application.Tests.Fakes;

internal class InMemoryFileSystem : IFileSystem
{
    private readonly Dictionary<string, byte[]> _files = [];

    public List<string> Writes { get; } = [];

    public int Reads { get; private set; }

    public DateTimeOffset LastWriteTime { get; set; } = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    public void Put(string path, byte[] content) => _files[path] = content;

    public void Remove(string path) => _files.Remove(path);

    public byte[] Get(string path) => _files[path];

    public bool Has(string path) => _files.ContainsKey(path);

    public bool FileExists(string path) => _files.ContainsKey(path);

    public FileMetadata GetMetadata(string path) =>
        _files.TryGetValue(path, out var bytes)
            ? new FileMetadata(bytes.Length, LastWriteTime)
            : throw new DocumentNotFoundException(path);

    public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
    {
        Reads++;
        return _files.TryGetValue(path, out var bytes)
            ? Task.FromResult(bytes)
            : throw new DocumentNotFoundException(path);
    }

    public virtual Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken = default)
    {
        _files[path] = content;
        Writes.Add(path);
        return Task.CompletedTask;
    }
}
