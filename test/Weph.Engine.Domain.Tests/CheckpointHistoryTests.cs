using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;
using static Weph.Engine.Domain.Tests.TestData;

namespace Weph.Engine.Domain.Tests;

public sealed class CheckpointHistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static Checkpoint Commit(
        CheckpointHistory history,
        string message,
        DateTimeOffset? at = null,
        params (string Path, string Content)[] parts)
    {
        if (parts.Length == 0)
        {
            parts = [("doc.xml", message)];
        }

        return history.Commit(Snapshot(parts), Content(parts), message, "tester", at ?? T0);
    }

    // ---------- Empty history

    [Fact]
    public void New_history_is_empty()
    {
        var history = new CheckpointHistory();

        Assert.True(history.IsEmpty);
        Assert.Empty(history.Checkpoints);
        Assert.Null(history.HeadId);
        Assert.Null(history.Head);
        Assert.Equal(0, history.Blobs.Count);
    }

    // ---------- Commit

    [Fact]
    public void First_commit_becomes_head_without_parent()
    {
        var history = new CheckpointHistory();

        var checkpoint = Commit(history, "first");

        Assert.False(history.IsEmpty);
        Assert.Equal(checkpoint.Id, history.HeadId);
        Assert.Same(checkpoint, history.Head);
        Assert.Null(checkpoint.ParentId);
        Assert.Equal("tester", checkpoint.Author);
        Assert.Equal(T0, checkpoint.CreatedAt);
    }

    [Fact]
    public void Commit_sets_the_previous_head_as_parent_and_moves_head()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");

        var second = Commit(history, "second");

        Assert.Equal(first.Id, second.ParentId);
        Assert.Equal(second.Id, history.HeadId);
        Assert.Equal([first.Id, second.Id], history.Checkpoints.Select(c => c.Id));
    }

    [Fact]
    public void Commit_stores_the_blobs_of_the_snapshot()
    {
        var history = new CheckpointHistory();

        Commit(history, "first", parts: [("a.xml", "A"), ("b.xml", "B")]);

        Assert.Equal(2, history.Blobs.Count);
        Assert.Equal(Bytes("A"), history.Blobs.Get(Hash("A")));
    }

    [Fact]
    public void Commit_only_stores_new_blobs()
    {
        var history = new CheckpointHistory();
        Commit(history, "first", parts: [("a.xml", "A"), ("b.xml", "B")]);

        // Only B changed: the content dictionary does not even need to carry A.
        var snapshot = Snapshot(("a.xml", "A"), ("b.xml", "B2"));
        history.Commit(snapshot, new Dictionary<ContentHash, byte[]> { [Hash("B2")] = Bytes("B2") }, "second", "tester", T0);

        Assert.Equal(3, history.Blobs.Count);
    }

    [Fact]
    public void Commit_of_identical_parts_in_two_entries_stores_one_blob()
    {
        var history = new CheckpointHistory();

        Commit(history, "first", parts: [("a.xml", "same"), ("b.xml", "same")]);

        Assert.Equal(1, history.Blobs.Count);
    }

    [Fact]
    public void Commit_trims_message_and_author()
    {
        var history = new CheckpointHistory();

        var checkpoint = history.Commit(Snapshot(("a", "1")), Content(("a", "1")), "  msg  ", "  me ", T0);

        Assert.Equal("msg", checkpoint.Message);
        Assert.Equal("me", checkpoint.Author);
    }

    [Fact]
    public void Commit_with_same_content_as_head_throws_NothingToCommit_and_changes_nothing()
    {
        var history = new CheckpointHistory();
        Commit(history, "first", parts: [("a.xml", "A")]);

        Assert.Throws<NothingToCommitException>(() => Commit(history, "again", parts: [("a.xml", "A")]));

        Assert.Single(history.Checkpoints);
    }

    [Fact]
    public void Commit_with_same_content_but_different_entry_order_is_nothing_to_commit()
    {
        var history = new CheckpointHistory();
        Commit(history, "first", parts: [("a.xml", "A"), ("b.xml", "B")]);

        Assert.Throws<NothingToCommitException>(() =>
            Commit(history, "again", parts: [("b.xml", "B"), ("a.xml", "A")]));
    }

    [Fact]
    public void Commit_of_content_equal_to_an_older_checkpoint_is_allowed()
    {
        var history = new CheckpointHistory();
        Commit(history, "v1", parts: [("a.xml", "1")]);
        Commit(history, "v2", parts: [("a.xml", "2")]);

        var back = Commit(history, "v1 again", parts: [("a.xml", "1")]);

        Assert.Equal(3, history.Checkpoints.Count);
        Assert.Equal(back.Id, history.HeadId);
    }

    [Fact]
    public void Commit_with_empty_message_is_rejected_and_leaves_history_unchanged()
    {
        var history = new CheckpointHistory();

        Assert.Throws<ArgumentException>(() => Commit(history, "  ", parts: [("a.xml", "A")]));

        Assert.True(history.IsEmpty);
        Assert.Null(history.HeadId);
    }

    [Fact]
    public void Commit_throws_MissingBlobException_when_content_is_not_supplied()
    {
        var history = new CheckpointHistory();
        var snapshot = Snapshot(("a.xml", "A"));

        var exception = Assert.Throws<MissingBlobException>(() =>
            history.Commit(snapshot, new Dictionary<ContentHash, byte[]>(), "m", "a", T0));

        Assert.Equal(Hash("A").Value, exception.Hash);
        Assert.True(history.IsEmpty);
    }

    [Fact]
    public void Commit_rejects_content_that_does_not_match_the_hash()
    {
        var history = new CheckpointHistory();
        var snapshot = Snapshot(("a.xml", "A"));
        var content = new Dictionary<ContentHash, byte[]> { [Hash("A")] = Bytes("tampered") };

        Assert.Throws<CorruptHistoryException>(() => history.Commit(snapshot, content, "m", "a", T0));
    }

    [Fact]
    public void Commit_keeps_order_when_the_clock_goes_backwards()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first", T0);

        var second = Commit(history, "second", T0.AddHours(-3));

        Assert.Equal(first.CreatedAt, second.CreatedAt);
        Assert.Equal([first.Id, second.Id], history.Checkpoints.Select(c => c.Id));
    }

    [Fact]
    public void Commit_uses_the_given_time_when_the_clock_moves_forward()
    {
        var history = new CheckpointHistory();
        Commit(history, "first", T0);

        var second = Commit(history, "second", T0.AddMinutes(5));

        Assert.Equal(T0.AddMinutes(5), second.CreatedAt);
    }

    [Fact]
    public void Commit_rejects_null_arguments()
    {
        var history = new CheckpointHistory();

        Assert.Throws<ArgumentNullException>(() => history.Commit(null!, new Dictionary<ContentHash, byte[]>(), "m", "a", T0));
        Assert.Throws<ArgumentNullException>(() => history.Commit(Snapshot(("a", "1")), null!, "m", "a", T0));
    }

    // ---------- Lookup

    [Fact]
    public void Find_returns_null_for_unknown_id_and_Get_throws()
    {
        var history = new CheckpointHistory();
        Commit(history, "first");
        var unknown = CheckpointId.New();

        Assert.Null(history.Find(unknown));
        var exception = Assert.Throws<CheckpointNotFoundException>(() => history.Get(unknown));
        Assert.Equal(unknown.ToString(), exception.CheckpointId);
    }

    [Fact]
    public void Get_returns_the_checkpoint()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");

        Assert.Same(first, history.Get(first.Id));
        Assert.Same(first, history.Find(first.Id));
    }

    [Fact]
    public void GetParent_returns_the_parent_or_null_for_the_root()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");
        var second = Commit(history, "second");

        Assert.Null(history.GetParent(first));
        Assert.Same(first, history.GetParent(second));
    }

    [Fact]
    public void FindByContent_returns_the_latest_matching_checkpoint()
    {
        var history = new CheckpointHistory();
        Commit(history, "v1", parts: [("a.xml", "1")]);
        Commit(history, "v2", parts: [("a.xml", "2")]);
        var again = Commit(history, "v1 again", parts: [("a.xml", "1")]);

        var found = history.FindByContent(Snapshot(("a.xml", "1")));

        Assert.Same(again, found);
    }

    [Fact]
    public void FindByContent_returns_null_when_nothing_matches()
    {
        var history = new CheckpointHistory();
        Commit(history, "v1", parts: [("a.xml", "1")]);

        Assert.Null(history.FindByContent(Snapshot(("a.xml", "other"))));
    }

    // ---------- MoveHead

    [Fact]
    public void MoveHead_changes_the_head_without_touching_checkpoints()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");
        var second = Commit(history, "second");

        var moved = history.MoveHead(first.Id);

        Assert.Same(first, moved);
        Assert.Equal(first.Id, history.HeadId);
        Assert.Equal([first.Id, second.Id], history.Checkpoints.Select(c => c.Id));
    }

    [Fact]
    public void Commit_after_MoveHead_branches_off_the_new_head()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");
        Commit(history, "second");
        history.MoveHead(first.Id);

        var third = Commit(history, "third");

        Assert.Equal(first.Id, third.ParentId);
    }

    [Fact]
    public void Commit_matching_the_moved_head_is_nothing_to_commit()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first", parts: [("a.xml", "1")]);
        Commit(history, "second", parts: [("a.xml", "2")]);
        history.MoveHead(first.Id);

        Assert.Throws<NothingToCommitException>(() => Commit(history, "dup", parts: [("a.xml", "1")]));
    }

    [Fact]
    public void MoveHead_to_unknown_id_throws()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");

        Assert.Throws<CheckpointNotFoundException>(() => history.MoveHead(CheckpointId.New()));
        Assert.Equal(first.Id, history.HeadId);
    }

    // ---------- GetChanges

    [Fact]
    public void GetChanges_of_the_first_checkpoint_lists_everything_as_added()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first", parts: [("a.xml", "1"), ("b.xml", "2")]);

        var changes = history.GetChanges(first.Id);

        Assert.Equal(2, changes.Count);
        Assert.All(changes, c => Assert.Equal(PartChangeKind.Added, c.Kind));
    }

    [Fact]
    public void GetChanges_compares_against_the_parent()
    {
        var history = new CheckpointHistory();
        Commit(history, "first", parts: [("a.xml", "1"), ("b.xml", "2")]);
        var second = Commit(history, "second", parts: [("a.xml", "1"), ("b.xml", "changed"), ("c.xml", "new")]);

        var changes = history.GetChanges(second.Id);

        Assert.Equal(
            [("b.xml", PartChangeKind.Modified), ("c.xml", PartChangeKind.Added)],
            changes.Select(c => (c.Path, c.Kind)));
    }

    [Fact]
    public void GetChanges_for_unknown_checkpoint_throws()
    {
        Assert.Throws<CheckpointNotFoundException>(() => new CheckpointHistory().GetChanges(CheckpointId.New()));
    }

    // ---------- Remove

    [Fact]
    public void Remove_deletes_the_checkpoint()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");
        var second = Commit(history, "second");

        history.Remove(first.Id);

        Assert.Null(history.Find(first.Id));
        Assert.Equal([second.Id], history.Checkpoints.Select(c => c.Id));
        Assert.Equal(second.Id, history.HeadId);
    }

    [Fact]
    public void Remove_refuses_the_head()
    {
        var history = new CheckpointHistory();
        Commit(history, "first");
        var second = Commit(history, "second");

        var exception = Assert.Throws<WephException>(() => history.Remove(second.Id));

        Assert.Contains("current checkpoint", exception.Message);
        Assert.Equal(2, history.Checkpoints.Count);
    }

    [Fact]
    public void Remove_unknown_checkpoint_throws()
    {
        var history = new CheckpointHistory();
        Commit(history, "first");

        Assert.Throws<CheckpointNotFoundException>(() => history.Remove(CheckpointId.New()));
    }

    [Fact]
    public void Remove_reparents_children_onto_the_grandparent()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");
        var second = Commit(history, "second");
        var third = Commit(history, "third");

        history.Remove(second.Id);

        Assert.Equal(first.Id, history.Get(third.Id).ParentId);
        Assert.Equal(third.Id, history.HeadId);
        Assert.Same(first, history.GetParent(history.Get(third.Id)));
    }

    [Fact]
    public void Remove_of_a_root_makes_its_child_a_root()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first");
        var second = Commit(history, "second");

        history.Remove(first.Id);

        Assert.Null(history.Get(second.Id).ParentId);
    }

    [Fact]
    public void Remove_reparents_every_child_of_a_branch_point()
    {
        var history = new CheckpointHistory();
        var root = Commit(history, "root", parts: [("a.xml", "0")]);
        var middle = Commit(history, "middle", parts: [("a.xml", "1")]);
        history.MoveHead(middle.Id);
        var childA = Commit(history, "child A", parts: [("a.xml", "2")]);
        history.MoveHead(middle.Id);
        var childB = Commit(history, "child B", parts: [("a.xml", "3")]);

        history.Remove(middle.Id);

        Assert.Equal(root.Id, history.Get(childA.Id).ParentId);
        Assert.Equal(root.Id, history.Get(childB.Id).ParentId);
    }

    [Fact]
    public void Remove_keeps_the_other_checkpoint_data_intact()
    {
        var history = new CheckpointHistory();
        Commit(history, "first");
        var second = Commit(history, "second", T0.AddMinutes(1));
        var third = Commit(history, "third", T0.AddMinutes(2));

        history.Remove(second.Id);

        var reparented = history.Get(third.Id);
        Assert.Equal("third", reparented.Message);
        Assert.Equal("tester", reparented.Author);
        Assert.Equal(T0.AddMinutes(2), reparented.CreatedAt);
        Assert.Same(third.Snapshot, reparented.Snapshot);
    }

    [Fact]
    public void Remove_prunes_blobs_only_the_removed_checkpoint_referenced()
    {
        var history = new CheckpointHistory();
        Commit(history, "first", parts: [("shared.xml", "S"), ("doc.xml", "v1")]);
        var second = Commit(history, "second", parts: [("shared.xml", "S"), ("doc.xml", "v2")]);
        Commit(history, "third", parts: [("shared.xml", "S"), ("doc.xml", "v3")]);

        history.Remove(second.Id);

        Assert.False(history.Blobs.Contains(Hash("v2")));
        Assert.True(history.Blobs.Contains(Hash("v1")));
        Assert.True(history.Blobs.Contains(Hash("v3")));
        Assert.True(history.Blobs.Contains(Hash("S")));
        Assert.Equal(3, history.Blobs.Count);
    }

    [Fact]
    public void Remove_keeps_blobs_that_another_checkpoint_still_references()
    {
        var history = new CheckpointHistory();
        var first = Commit(history, "first", parts: [("a.xml", "1")]);
        Commit(history, "second", parts: [("a.xml", "2")]);
        Commit(history, "third", parts: [("a.xml", "1")]);

        history.Remove(first.Id);

        Assert.True(history.Blobs.Contains(Hash("1")));
    }

    // ---------- Rehydration

    [Fact]
    public void Rehydrated_history_exposes_checkpoints_head_and_blobs()
    {
        var source = new CheckpointHistory();
        Commit(source, "first");
        var second = Commit(source, "second", T0.AddMinutes(1));

        var copy = new CheckpointHistory(source.Checkpoints, source.HeadId, source.Blobs);

        Assert.Equal(source.Checkpoints.Select(c => c.Id), copy.Checkpoints.Select(c => c.Id));
        Assert.Equal(second.Id, copy.HeadId);
        Assert.Same(source.Blobs, copy.Blobs);
    }

    [Fact]
    public void Rehydration_orders_checkpoints_by_creation_time()
    {
        var snapshot = Snapshot(("a.xml", "1"));
        var blobs = new BlobStore();
        blobs.Add(Hash("1"), Bytes("1"));
        var older = new Checkpoint(CheckpointId.New(), null, "old", "a", T0, snapshot);
        var newer = new Checkpoint(CheckpointId.New(), older.Id, "new", "a", T0.AddMinutes(1), snapshot);

        var history = new CheckpointHistory([newer, older], newer.Id, blobs);

        Assert.Equal([older.Id, newer.Id], history.Checkpoints.Select(c => c.Id));
    }

    [Fact]
    public void Rehydration_of_an_empty_history_without_head_is_valid()
    {
        var history = new CheckpointHistory([], null, new BlobStore());

        Assert.True(history.IsEmpty);
        Assert.Null(history.HeadId);
    }

    [Fact]
    public void Rehydration_rejects_duplicate_checkpoint_ids()
    {
        var snapshot = Snapshot(("a.xml", "1"));
        var blobs = new BlobStore();
        blobs.Add(Hash("1"), Bytes("1"));
        var id = CheckpointId.New();
        var one = new Checkpoint(id, null, "one", "a", T0, snapshot);
        var two = new Checkpoint(id, null, "two", "a", T0.AddMinutes(1), snapshot);

        Assert.Throws<CorruptHistoryException>(() => new CheckpointHistory([one, two], id, blobs));
    }

    [Fact]
    public void Rehydration_rejects_an_unknown_head()
    {
        var snapshot = Snapshot(("a.xml", "1"));
        var blobs = new BlobStore();
        blobs.Add(Hash("1"), Bytes("1"));
        var checkpoint = new Checkpoint(CheckpointId.New(), null, "one", "a", T0, snapshot);

        Assert.Throws<CorruptHistoryException>(() =>
            new CheckpointHistory([checkpoint], CheckpointId.New(), blobs));
    }

    [Fact]
    public void Rehydration_rejects_a_head_when_there_are_no_checkpoints()
    {
        Assert.Throws<CorruptHistoryException>(() =>
            new CheckpointHistory([], CheckpointId.New(), new BlobStore()));
    }

    [Fact]
    public void Rehydration_rejects_checkpoints_without_a_head()
    {
        var snapshot = Snapshot(("a.xml", "1"));
        var blobs = new BlobStore();
        blobs.Add(Hash("1"), Bytes("1"));
        var checkpoint = new Checkpoint(CheckpointId.New(), null, "one", "a", T0, snapshot);

        Assert.Throws<CorruptHistoryException>(() => new CheckpointHistory([checkpoint], null, blobs));
    }

    [Fact]
    public void Rehydration_rejects_checkpoints_whose_blobs_are_missing()
    {
        var checkpoint = new Checkpoint(CheckpointId.New(), null, "one", "a", T0, Snapshot(("a.xml", "1")));

        var exception = Assert.Throws<MissingBlobException>(() =>
            new CheckpointHistory([checkpoint], checkpoint.Id, new BlobStore()));

        Assert.Equal(Hash("1").Value, exception.Hash);
    }

    [Fact]
    public void Rehydration_rejects_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => new CheckpointHistory(null!, null, new BlobStore()));
        Assert.Throws<ArgumentNullException>(() => new CheckpointHistory([], null, null!));
    }
}
