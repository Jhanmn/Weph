using Weph.Engine.Domain.Packages;
using static Weph.Engine.Domain.Tests.TestData;

namespace Weph.Engine.Domain.Tests;

public sealed class SnapshotComparerTests
{
    [Fact]
    public void Null_from_reports_every_entry_as_added()
    {
        var to = Snapshot(("a.xml", "12"), ("b.xml", "345"));

        var changes = SnapshotComparer.Compare(null, to);

        Assert.Equal(2, changes.Count);
        Assert.All(changes, c => Assert.Equal(PartChangeKind.Added, c.Kind));
        Assert.Equal(2, changes[0].NewLength);
        Assert.Equal(0, changes[0].OldLength);
    }

    [Fact]
    public void Identical_snapshots_have_no_changes()
    {
        var snapshot = Snapshot(("a.xml", "1"), ("b.xml", "2"));

        Assert.Empty(SnapshotComparer.Compare(snapshot, Snapshot(("a.xml", "1"), ("b.xml", "2"))));
    }

    [Fact]
    public void Added_part_is_reported_with_its_length()
    {
        var from = Snapshot(("a.xml", "1"));
        var to = Snapshot(("a.xml", "1"), ("b.xml", "1234"));

        var change = Assert.Single(SnapshotComparer.Compare(from, to));

        Assert.Equal(new PartChange("b.xml", PartChangeKind.Added, 0, 4), change);
        Assert.Equal(4, change.SizeDelta);
    }

    [Fact]
    public void Removed_part_is_reported_with_its_old_length()
    {
        var from = Snapshot(("a.xml", "1"), ("b.xml", "1234"));
        var to = Snapshot(("a.xml", "1"));

        var change = Assert.Single(SnapshotComparer.Compare(from, to));

        Assert.Equal(new PartChange("b.xml", PartChangeKind.Removed, 4, 0), change);
        Assert.Equal(-4, change.SizeDelta);
    }

    [Fact]
    public void Modified_part_reports_old_and_new_length()
    {
        var from = Snapshot(("a.xml", "12"));
        var to = Snapshot(("a.xml", "12345"));

        var change = Assert.Single(SnapshotComparer.Compare(from, to));

        Assert.Equal(new PartChange("a.xml", PartChangeKind.Modified, 2, 5), change);
        Assert.Equal(3, change.SizeDelta);
    }

    [Fact]
    public void Same_length_but_different_content_is_modified()
    {
        var change = Assert.Single(SnapshotComparer.Compare(Snapshot(("a.xml", "aa")), Snapshot(("a.xml", "bb"))));

        Assert.Equal(PartChangeKind.Modified, change.Kind);
        Assert.Equal(0, change.SizeDelta);
    }

    [Fact]
    public void Different_hash_with_equal_signature_is_not_a_change()
    {
        var from = new Snapshot([Entry("_rels/.rels", "<a/>", "same")]);
        var to = new Snapshot([Entry("_rels/.rels", "<a />", "same")]);

        Assert.Empty(SnapshotComparer.Compare(from, to));
    }

    [Fact]
    public void Equal_hash_with_different_signature_is_a_change()
    {
        var from = new Snapshot([Entry("a.xml", "<a/>", "one")]);
        var to = new Snapshot([Entry("a.xml", "<a/>", "two")]);

        Assert.Equal(PartChangeKind.Modified, Assert.Single(SnapshotComparer.Compare(from, to)).Kind);
    }

    [Fact]
    public void Changes_are_sorted_by_path_ordinally()
    {
        var from = Snapshot(("z.xml", "1"), ("m.xml", "1"));
        var to = Snapshot(("m.xml", "2"), ("a.xml", "1"), ("B.xml", "1"));

        var changes = SnapshotComparer.Compare(from, to);

        // Ordinal ordering puts upper-case letters first.
        Assert.Equal(["B.xml", "a.xml", "m.xml", "z.xml"], changes.Select(c => c.Path));
        Assert.Equal(
            [PartChangeKind.Added, PartChangeKind.Added, PartChangeKind.Modified, PartChangeKind.Removed],
            changes.Select(c => c.Kind));
    }

    [Fact]
    public void Entry_order_in_the_snapshots_is_irrelevant()
    {
        var from = Snapshot(("a.xml", "1"), ("b.xml", "2"));
        var to = Snapshot(("b.xml", "2"), ("a.xml", "1"));

        Assert.Empty(SnapshotComparer.Compare(from, to));
    }

    [Fact]
    public void Compare_rejects_null_target()
    {
        Assert.Throws<ArgumentNullException>(() => SnapshotComparer.Compare(null, null!));
    }
}
