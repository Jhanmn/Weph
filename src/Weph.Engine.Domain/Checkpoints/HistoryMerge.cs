namespace Weph.Engine.Domain.Checkpoints;

/// <summary>
/// Combines the history embedded in a document with Weph's backup of it.
/// </summary>
/// <remarks>
/// An editor that had the document open before Weph wrote to it saves its own in-memory copy,
/// which carries an older history (or none). The backup then knows checkpoints the file lost.
/// Rules:
/// <list type="bullet">
/// <item>Checkpoints are united by id; only checkpoints deleted on either side are left out.</item>
/// <item>The backup decides the head when the file merely lost checkpoints: its head is Weph's most
/// recent knowledge.</item>
/// <item>Otherwise the file decides the head: it is the newer source, e.g. after work on another
/// machine.</item>
/// <item>A head that was deleted on the other side gives way to the other side's head. If both
/// heads were deleted, the chosen one is kept, because a history needs a head.</item>
/// </list>
/// </remarks>
public static class HistoryMerge
{
    public static HistoryMergeResult Merge(CheckpointHistory embedded, CheckpointHistory? backup)
    {
        ArgumentNullException.ThrowIfNull(embedded);

        if (backup is null || backup.IsEmpty)
        {
            return new HistoryMergeResult(embedded, RecoveredCount: 0, BackupIsOutdated: !embedded.IsEmpty);
        }

        var embeddedIds = embedded.Checkpoints.Select(c => c.Id).ToHashSet();
        var backupIds = backup.Checkpoints.Select(c => c.Id).ToHashSet();
        var deleted = embedded.DeletedIds.Union(backup.DeletedIds).ToHashSet();

        var fileLostCheckpoints = backupIds.Any(id => !embeddedIds.Contains(id) && !deleted.Contains(id));
        var fileHasNewCheckpoints = embeddedIds.Any(id => !backupIds.Contains(id) && !deleted.Contains(id));
        var fileKnowsAllDeletions = deleted.SetEquals(embedded.DeletedIds);

        var merged = !fileLostCheckpoints && fileKnowsAllDeletions
            ? embedded
            : Unite(embedded, backup, deleted, backupDecidesHead: fileLostCheckpoints && !fileHasNewCheckpoints);

        var backupIsOutdated = merged.HeadId != backup.HeadId
            || !backupIds.SetEquals(merged.Checkpoints.Select(c => c.Id))
            || !merged.DeletedIds.SetEquals(backup.DeletedIds);

        return new HistoryMergeResult(merged, merged.Checkpoints.Count(c => !embeddedIds.Contains(c.Id)), backupIsOutdated);
    }

    private static CheckpointHistory Unite(
        CheckpointHistory embedded,
        CheckpointHistory backup,
        HashSet<CheckpointId> deleted,
        bool backupDecidesHead)
    {
        var (head, otherHead) = backupDecidesHead
            ? (backup.HeadId, embedded.HeadId)
            : (embedded.HeadId, backup.HeadId);
        if (head is { } id && deleted.Contains(id) && otherHead is { } other && !deleted.Contains(other))
        {
            head = otherHead;
        }

        var blobs = new BlobStore();
        foreach (var source in new[] { backup, embedded })
        {
            foreach (var hash in source.Blobs.Hashes)
            {
                blobs.Add(hash, source.Blobs.Get(hash));
            }
        }

        var checkpoints = backup.Checkpoints.Concat(embedded.Checkpoints).DistinctBy(c => c.Id);
        var merged = new CheckpointHistory(checkpoints, head, blobs, deleted);
        foreach (var checkpoint in merged.Checkpoints.Where(c => deleted.Contains(c.Id) && c.Id != head).ToList())
        {
            merged.Remove(checkpoint.Id);
        }

        return merged;
    }
}

/// <param name="History">The combined history.</param>
/// <param name="RecoveredCount">Checkpoints that only the backup still knew.</param>
/// <param name="BackupIsOutdated">The file knows something the backup does not; the backup should be updated.</param>
public sealed record HistoryMergeResult(CheckpointHistory History, int RecoveredCount, bool BackupIsOutdated);
