namespace Weph.Engine.Domain.Checkpoints;

/// <summary>
/// Combines the history embedded in a document with Weph's backup of it.
/// </summary>
/// <remarks>
/// An editor that had the document open before Weph wrote to it saves its own in-memory copy,
/// which carries an older history (or none). The backup then knows checkpoints the file lost.
/// Rules:
/// <list type="bullet">
/// <item>Checkpoints are united by id; nothing known to either side is dropped.</item>
/// <item>The file decides the head when it knows every backed-up checkpoint (or more): it is the
/// newer source, e.g. after work on another machine.</item>
/// <item>The backup decides the head when the file lost checkpoints: its head is Weph's most
/// recent knowledge.</item>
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
        var fileLostCheckpoints = !backupIds.IsSubsetOf(embeddedIds);
        var fileHasNewCheckpoints = !embeddedIds.IsSubsetOf(backupIds);

        if (!fileLostCheckpoints)
        {
            return new HistoryMergeResult(embedded, RecoveredCount: 0, BackupIsOutdated: fileHasNewCheckpoints || embedded.HeadId != backup.HeadId);
        }

        var checkpoints = backup.Checkpoints
            .Concat(embedded.Checkpoints.Where(c => !backupIds.Contains(c.Id)))
            .ToList();

        var blobs = new BlobStore();
        foreach (var source in new[] { backup, embedded })
        {
            foreach (var hash in source.Blobs.Hashes)
            {
                blobs.Add(hash, source.Blobs.Get(hash));
            }
        }

        var head = fileHasNewCheckpoints ? embedded.HeadId : backup.HeadId;
        var merged = new CheckpointHistory(checkpoints, head, blobs);
        return new HistoryMergeResult(merged, checkpoints.Count - embedded.Checkpoints.Count, BackupIsOutdated: fileHasNewCheckpoints);
    }
}

/// <param name="History">The combined history.</param>
/// <param name="RecoveredCount">Checkpoints that only the backup still knew.</param>
/// <param name="BackupIsOutdated">The file knows something the backup does not; the backup should be updated.</param>
public sealed record HistoryMergeResult(CheckpointHistory History, int RecoveredCount, bool BackupIsOutdated);
