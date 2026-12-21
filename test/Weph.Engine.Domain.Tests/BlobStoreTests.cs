using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;
using static Weph.Engine.Domain.Tests.TestData;

namespace Weph.Engine.Domain.Tests;

public sealed class BlobStoreTests
{
    [Fact]
    public void New_store_is_empty()
    {
        var store = new BlobStore();

        Assert.Equal(0, store.Count);
        Assert.Equal(0, store.TotalLength);
        Assert.Empty(store.Hashes);
    }

    [Fact]
    public void Add_stores_a_new_blob()
    {
        var store = new BlobStore();

        var added = store.Add(Hash("abc"), Bytes("abc"));

        Assert.True(added);
        Assert.True(store.Contains(Hash("abc")));
        Assert.Equal(1, store.Count);
        Assert.Equal(3, store.TotalLength);
        Assert.Equal(Bytes("abc"), store.Get(Hash("abc")));
    }

    [Fact]
    public void Add_dedupes_identical_content()
    {
        var store = new BlobStore();
        store.Add(Hash("abc"), Bytes("abc"));

        var addedAgain = store.Add(Hash("abc"), Bytes("abc"));

        Assert.False(addedAgain);
        Assert.Equal(1, store.Count);
        Assert.Equal(3, store.TotalLength);
    }

    [Fact]
    public void Add_of_an_existing_hash_does_not_verify_or_replace_content()
    {
        var store = new BlobStore();
        var original = Bytes("abc");
        store.Add(Hash("abc"), original);

        var added = store.Add(Hash("abc"), Bytes("something else"));

        Assert.False(added);
        Assert.Same(original, store.Get(Hash("abc")));
    }

    [Fact]
    public void Add_throws_CorruptHistoryException_when_content_does_not_match_the_hash()
    {
        var store = new BlobStore();

        Assert.Throws<CorruptHistoryException>(() => store.Add(Hash("abc"), Bytes("tampered")));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void Add_rejects_null_content()
    {
        Assert.Throws<ArgumentNullException>(() => new BlobStore().Add(Hash("abc"), null!));
    }

    [Fact]
    public void Empty_content_is_a_valid_blob()
    {
        var store = new BlobStore();

        Assert.True(store.Add(ContentHash.Compute([]), []));
        Assert.Empty(store.Get(ContentHash.Compute([])));
    }

    [Fact]
    public void Get_throws_MissingBlobException_for_an_unknown_hash()
    {
        var exception = Assert.Throws<MissingBlobException>(() => new BlobStore().Get(Hash("nope")));

        Assert.Equal(Hash("nope").Value, exception.Hash);
    }

    [Fact]
    public void Contains_is_false_for_unknown_hash()
    {
        Assert.False(new BlobStore().Contains(Hash("x")));
    }

    [Fact]
    public void TotalLength_sums_all_blobs()
    {
        var store = new BlobStore();
        store.Add(Hash("a"), Bytes("a"));
        store.Add(Hash("bbb"), Bytes("bbb"));

        Assert.Equal(4, store.TotalLength);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void RemoveAllExcept_drops_unreachable_blobs_and_reports_the_count()
    {
        var store = new BlobStore();
        store.Add(Hash("a"), Bytes("a"));
        store.Add(Hash("b"), Bytes("b"));
        store.Add(Hash("c"), Bytes("c"));

        var removed = store.RemoveAllExcept(new HashSet<ContentHash> { Hash("b") });

        Assert.Equal(2, removed);
        Assert.Equal([Hash("b")], store.Hashes);
        Assert.False(store.Contains(Hash("a")));
    }

    [Fact]
    public void RemoveAllExcept_ignores_reachable_hashes_that_are_not_stored()
    {
        var store = new BlobStore();
        store.Add(Hash("a"), Bytes("a"));

        var removed = store.RemoveAllExcept(new HashSet<ContentHash> { Hash("a"), Hash("ghost") });

        Assert.Equal(0, removed);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void RemoveAllExcept_with_empty_set_clears_the_store()
    {
        var store = new BlobStore();
        store.Add(Hash("a"), Bytes("a"));

        Assert.Equal(1, store.RemoveAllExcept(new HashSet<ContentHash>()));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void RemoveAllExcept_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => new BlobStore().RemoveAllExcept(null!));
    }
}
