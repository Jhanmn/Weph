using System.Text;

namespace Weph.Engine.Domain.Packages;

/// <summary>
/// The immutable manifest of a package at one point in time. Entries keep their original
/// package order so a restored package looks like the original.
/// </summary>
public sealed class Snapshot
{
    public Snapshot(IEnumerable<PackageEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        Entries = [.. entries];

        var duplicate = Entries.GroupBy(e => e.Path, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new ArgumentException($"Duplicate package entry '{duplicate.Key}'.", nameof(entries));
        }

        Fingerprint = ComputeFingerprint(Entries);
        TotalLength = Entries.Sum(e => e.Length);
    }

    public IReadOnlyList<PackageEntry> Entries { get; }

    /// <summary>Order-independent identity of the semantic content of the package.</summary>
    public ContentHash Fingerprint { get; }

    public long TotalLength { get; }

    public bool HasSameContentAs(Snapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Fingerprint == other.Fingerprint;
    }

    private static ContentHash ComputeFingerprint(IEnumerable<PackageEntry> entries)
    {
        var builder = new StringBuilder();
        foreach (var entry in entries.OrderBy(e => e.Path, StringComparer.Ordinal))
        {
            builder.Append(entry.Path).Append('\0').Append(entry.Signature.Value).Append('\n');
        }

        return ContentHash.Compute(Encoding.UTF8.GetBytes(builder.ToString()));
    }
}
