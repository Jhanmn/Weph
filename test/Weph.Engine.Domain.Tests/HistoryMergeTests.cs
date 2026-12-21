using Weph.Engine.Domain.Checkpoints;
using static Weph.Engine.Domain.Tests.TestData;

namespace Weph.Engine.Domain.Tests;

public sealed class HistoryMergeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static Checkpoint Commit(CheckpointHistory history, string content) =>
        history.Commit(Snapshot(("doc.xml", content)), Content(("doc.xml", content)), content, "tester", T0);

    private static CheckpointHistory Copy(CheckpointHistory history)
    {
        var blobs = new BlobStore();
        foreach (var hash in history.Blobs.Hashes)
        {
            blobs.Add(hash, history.Blobs.Get(hash));
        }

        return new CheckpointHistory([.. history.Checkpoints], history.HeadId, blobs, history.DeletedIds);
    }

    [Fact]
    public void Without_a_backup_the_file_wins_and_should_be_backed_up()
    {
        var embedded = new CheckpointHistory();
        Commit(embedded, "1");

        var result = HistoryMerge.Merge(embedded, backup: null);

        Assert.Same(embedded, result.History);
        Assert.Equal(0, result.RecoveredCount);
        Assert.True(result.BackupIsOutdated);
    }

    [Fact]
    public void Nothing_to_back_up_for_an_empty_file_without_backup()
    {
        var result = HistoryMerge.Merge(new CheckpointHistory(), new CheckpointHistory());

        Assert.True(result.History.IsEmpty);
        Assert.False(result.BackupIsOutdated);
    }

    [Fact]
    public void Identical_histories_need_no_backup_update()
    {
        var embedded = new CheckpointHistory();
        Commit(embedded, "1");

        var result = HistoryMerge.Merge(embedded, Copy(embedded));

        Assert.Same(embedded, result.History);
        Assert.Equal(0, result.RecoveredCount);
        Assert.False(result.BackupIsOutdated);
    }

    [Fact]
    public void A_file_without_history_gets_every_backed_up_checkpoint_back()
    {
        var backup = new CheckpointHistory();
        var one = Commit(backup, "1");
        var two = Commit(backup, "2");

        var result = HistoryMerge.Merge(new CheckpointHistory(), backup);

        Assert.Equal([one.Id, two.Id], result.History.Checkpoints.Select(c => c.Id));
        Assert.Equal(two.Id, result.History.HeadId);
        Assert.Equal(2, result.RecoveredCount);
        Assert.False(result.BackupIsOutdated);
        Assert.Equal(Bytes("1"), result.History.Blobs.Get(Hash("1")));
    }

    [Fact]
    public void A_file_with_an_older_history_gets_the_newer_checkpoints_back()
    {
        var backup = new CheckpointHistory();
        Commit(backup, "1");
        var older = Copy(backup);
        var two = Commit(backup, "2");

        var result = HistoryMerge.Merge(older, backup);

        Assert.Equal(2, result.History.Checkpoints.Count);
        Assert.Equal(two.Id, result.History.HeadId);
        Assert.Equal(1, result.RecoveredCount);
    }

    [Fact]
    public void A_file_ahead_of_the_backup_wins()
    {
        var embedded = new CheckpointHistory();
        Commit(embedded, "1");
        var backup = Copy(embedded);
        var two = Commit(embedded, "2");

        var result = HistoryMerge.Merge(embedded, backup);

        Assert.Same(embedded, result.History);
        Assert.Equal(two.Id, result.History.HeadId);
        Assert.True(result.BackupIsOutdated);
    }

    [Fact]
    public void A_head_moved_in_the_file_updates_the_backup()
    {
        var embedded = new CheckpointHistory();
        var one = Commit(embedded, "1");
        Commit(embedded, "2");
        var backup = Copy(embedded);
        embedded.MoveHead(one.Id);

        var result = HistoryMerge.Merge(embedded, backup);

        Assert.Equal(one.Id, result.History.HeadId);
        Assert.True(result.BackupIsOutdated);
    }

    [Fact]
    public void Diverged_histories_are_united_and_the_file_decides_the_head()
    {
        var common = new CheckpointHistory();
        var root = Commit(common, "1");
        var embedded = Copy(common);
        var backup = Copy(common);
        var onlyInFile = Commit(embedded, "file");
        var onlyInBackup = Commit(backup, "backup");

        var result = HistoryMerge.Merge(embedded, backup);

        Assert.Equal(
            new[] { root.Id, onlyInBackup.Id, onlyInFile.Id }.ToHashSet(),
            result.History.Checkpoints.Select(c => c.Id).ToHashSet());
        Assert.Equal(onlyInFile.Id, result.History.HeadId);
        Assert.Equal(1, result.RecoveredCount);
        Assert.True(result.BackupIsOutdated);
        Assert.Equal(Bytes("file"), result.History.Blobs.Get(Hash("file")));
        Assert.Equal(Bytes("backup"), result.History.Blobs.Get(Hash("backup")));
    }

    [Fact]
    public void Merge_rejects_a_missing_file_history()
    {
        Assert.Throws<ArgumentNullException>(() => HistoryMerge.Merge(null!, new CheckpointHistory()));
    }

    [Fact]
    public void A_checkpoint_deleted_in_the_file_is_not_recovered_from_a_stale_backup()
    {
        var embedded = new CheckpointHistory();
        var one = Commit(embedded, "1");
        var two = Commit(embedded, "2");
        var backup = Copy(embedded);
        embedded.Remove(one.Id);

        var result = HistoryMerge.Merge(embedded, backup);

        Assert.Equal(two.Id, Assert.Single(result.History.Checkpoints).Id);
        Assert.Equal(0, result.RecoveredCount);
        Assert.True(result.BackupIsOutdated);
    }

    [Fact]
    public void Lost_checkpoints_are_recovered_while_deleted_ones_stay_deleted()
    {
        var embedded = new CheckpointHistory();
        var one = Commit(embedded, "1");
        var two = Commit(embedded, "2");
        var backup = Copy(embedded);
        var three = Commit(backup, "3");
        embedded.Remove(one.Id);

        var result = HistoryMerge.Merge(embedded, backup);

        Assert.Equal([two.Id, three.Id], result.History.Checkpoints.Select(c => c.Id));
        Assert.Null(result.History.Checkpoints[0].ParentId);
        Assert.Equal(three.Id, result.History.HeadId);
        Assert.Contains(one.Id, result.History.DeletedIds);
        Assert.False(result.History.Blobs.Contains(Hash("1")));
        Assert.Equal(1, result.RecoveredCount);
        Assert.True(result.BackupIsOutdated);
    }

    [Fact]
    public void An_older_copy_of_the_file_does_not_bring_a_deleted_checkpoint_back()
    {
        var backup = new CheckpointHistory();
        var one = Commit(backup, "1");
        var older = Copy(backup); // its head is the checkpoint that gets deleted
        var two = Commit(backup, "2");
        backup.Remove(one.Id);

        var result = HistoryMerge.Merge(older, backup);

        Assert.Equal(two.Id, Assert.Single(result.History.Checkpoints).Id);
        Assert.Equal(two.Id, result.History.HeadId);
        Assert.False(result.BackupIsOutdated);
    }

    [Fact]
    public void When_each_side_deleted_the_others_head_the_history_keeps_a_head()
    {
        var embedded = new CheckpointHistory();
        var one = Commit(embedded, "1");
        var two = Commit(embedded, "2");
        var backup = Copy(embedded);
        embedded.Remove(one.Id);
        backup.MoveHead(one.Id);
        backup.Remove(two.Id);

        var result = HistoryMerge.Merge(embedded, backup);

        Assert.Equal(two.Id, Assert.Single(result.History.Checkpoints).Id);
        Assert.Equal(two.Id, result.History.HeadId);
        Assert.DoesNotContain(two.Id, result.History.DeletedIds);
    }
}
