namespace Weph.Engine.Domain.Packages;

/// <summary>Computes part-level differences between two snapshots.</summary>
public static class SnapshotComparer
{
    /// <param name="from">The older snapshot, or <c>null</c> when <paramref name="to"/> is the first one.</param>
    /// <param name="to">The newer snapshot.</param>
    public static IReadOnlyList<PartChange> Compare(Snapshot? from, Snapshot to)
    {
        ArgumentNullException.ThrowIfNull(to);

        var oldEntries = (from?.Entries ?? []).ToDictionary(e => e.Path, StringComparer.Ordinal);
        var newEntries = to.Entries.ToDictionary(e => e.Path, StringComparer.Ordinal);
        var changes = new List<PartChange>();

        foreach (var entry in to.Entries)
        {
            if (!oldEntries.TryGetValue(entry.Path, out var old))
            {
                changes.Add(new PartChange(entry.Path, PartChangeKind.Added, 0, entry.Length));
            }
            else if (old.Signature != entry.Signature)
            {
                changes.Add(new PartChange(entry.Path, PartChangeKind.Modified, old.Length, entry.Length));
            }
        }

        foreach (var entry in from?.Entries ?? [])
        {
            if (!newEntries.ContainsKey(entry.Path))
            {
                changes.Add(new PartChange(entry.Path, PartChangeKind.Removed, entry.Length, 0));
            }
        }

        return [.. changes.OrderBy(c => c.Path, StringComparer.Ordinal)];
    }
}
