using Weph.Engine.Domain.Packages;
using static Weph.Engine.Domain.Tests.TestData;

namespace Weph.Engine.Domain.Tests;

public sealed class SnapshotTests
{
    [Fact]
    public void Entries_keep_their_original_order()
    {
        var snapshot = Snapshot(("b.xml", "1"), ("a.xml", "2"), ("c.xml", "3"));

        Assert.Equal(["b.xml", "a.xml", "c.xml"], snapshot.Entries.Select(e => e.Path));
    }

    [Fact]
    public void Fingerprint_does_not_depend_on_entry_order()
    {
        var first = Snapshot(("a.xml", "1"), ("b.xml", "2"), ("c.xml", "3"));
        var second = Snapshot(("c.xml", "3"), ("a.xml", "1"), ("b.xml", "2"));

        Assert.Equal(first.Fingerprint, second.Fingerprint);
        Assert.True(first.HasSameContentAs(second));
    }

    [Fact]
    public void Fingerprint_changes_when_content_changes()
    {
        var first = Snapshot(("a.xml", "1"));
        var second = Snapshot(("a.xml", "2"));

        Assert.NotEqual(first.Fingerprint, second.Fingerprint);
        Assert.False(first.HasSameContentAs(second));
    }

    [Fact]
    public void Fingerprint_changes_when_a_path_changes()
    {
        Assert.False(Snapshot(("a.xml", "1")).HasSameContentAs(Snapshot(("b.xml", "1"))));
    }

    [Fact]
    public void Fingerprint_changes_when_an_entry_is_added()
    {
        Assert.False(Snapshot(("a.xml", "1")).HasSameContentAs(Snapshot(("a.xml", "1"), ("b.xml", "2"))));
    }

    [Fact]
    public void Fingerprint_uses_the_signature_not_the_raw_hash()
    {
        var left = new Snapshot([Entry("a.rels", "<x/>", "semantic")]);
        var right = new Snapshot([Entry("a.rels", "<x />", "semantic")]);

        Assert.True(left.HasSameContentAs(right));
    }

    [Fact]
    public void Fingerprint_changes_when_only_the_signature_changes()
    {
        var left = new Snapshot([Entry("a.rels", "<x/>", "one")]);
        var right = new Snapshot([Entry("a.rels", "<x/>", "two")]);

        Assert.False(left.HasSameContentAs(right));
    }

    [Fact]
    public void Empty_snapshots_have_equal_fingerprints_and_no_length()
    {
        var empty = new Snapshot([]);

        Assert.Empty(empty.Entries);
        Assert.Equal(0, empty.TotalLength);
        Assert.True(empty.HasSameContentAs(new Snapshot([])));
    }

    [Fact]
    public void TotalLength_is_the_sum_of_entry_lengths()
    {
        var snapshot = Snapshot(("a.xml", "12345"), ("b.xml", "123"));

        Assert.Equal(8, snapshot.TotalLength);
    }

    [Fact]
    public void Duplicate_paths_are_rejected()
    {
        var exception = Assert.Throws<ArgumentException>(() => Snapshot(("a.xml", "1"), ("a.xml", "2")));

        Assert.Contains("a.xml", exception.Message);
    }

    [Fact]
    public void Paths_that_differ_only_in_case_are_distinct_entries()
    {
        var snapshot = Snapshot(("a.xml", "1"), ("A.xml", "2"));

        Assert.Equal(2, snapshot.Entries.Count);
    }

    [Fact]
    public void Constructor_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => new Snapshot(null!));
    }

    [Fact]
    public void HasSameContentAs_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => Snapshot(("a.xml", "1")).HasSameContentAs(null!));
    }
}
