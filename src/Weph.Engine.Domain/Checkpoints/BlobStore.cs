using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Domain.Checkpoints;

/// <summary>
/// Content-addressed storage of package parts. Identical parts across checkpoints are stored once,
/// which is what keeps a long history small.
/// </summary>
public sealed class BlobStore
{
    private readonly Dictionary<ContentHash, byte[]> _blobs = [];

    public int Count => _blobs.Count;

    public long TotalLength => _blobs.Values.Sum(b => (long)b.Length);

    public IEnumerable<ContentHash> Hashes => _blobs.Keys;

    public bool Contains(ContentHash hash) => _blobs.ContainsKey(hash);

    /// <summary>Adds the blob if it is not stored yet. Verifies that the content matches its hash.</summary>
    /// <returns><c>true</c> when the blob was new.</returns>
    public bool Add(ContentHash hash, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (_blobs.ContainsKey(hash))
        {
            return false;
        }

        var actual = ContentHash.Compute(content);
        if (actual != hash)
        {
            throw new CorruptHistoryException($"Content for '{hash.Short}' does not match its hash ('{actual.Short}').");
        }

        _blobs[hash] = content;
        return true;
    }

    public byte[] Get(ContentHash hash) =>
        _blobs.TryGetValue(hash, out var content) ? content : throw new MissingBlobException(hash.Value);

    /// <summary>Drops every blob that is not in <paramref name="reachable"/>.</summary>
    /// <returns>The number of removed blobs.</returns>
    public int RemoveAllExcept(IReadOnlySet<ContentHash> reachable)
    {
        ArgumentNullException.ThrowIfNull(reachable);
        var unreachable = _blobs.Keys.Where(h => !reachable.Contains(h)).ToList();
        foreach (var hash in unreachable)
        {
            _blobs.Remove(hash);
        }

        return unreachable.Count;
    }
}
