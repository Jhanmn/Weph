using Weph.Engine.Domain.Checkpoints;
using static Weph.Engine.Domain.Tests.TestData;

namespace Weph.Engine.Domain.Tests;

public sealed class CheckpointTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [Fact]
    public void Constructor_stores_all_values()
    {
        var id = CheckpointId.New();
        var parent = CheckpointId.New();
        var snapshot = Snapshot(("a.xml", "1"));

        var checkpoint = new Checkpoint(id, parent, "message", "author", Now, snapshot);

        Assert.Equal(id, checkpoint.Id);
        Assert.Equal(parent, checkpoint.ParentId);
        Assert.Equal("message", checkpoint.Message);
        Assert.Equal("author", checkpoint.Author);
        Assert.Equal(Now, checkpoint.CreatedAt);
        Assert.Same(snapshot, checkpoint.Snapshot);
    }

    [Fact]
    public void Constructor_trims_message_and_author()
    {
        var checkpoint = new Checkpoint(CheckpointId.New(), null, "  hello \n", "  me ", Now, Snapshot(("a.xml", "1")));

        Assert.Equal("hello", checkpoint.Message);
        Assert.Equal("me", checkpoint.Author);
    }

    [Fact]
    public void Parent_may_be_null()
    {
        var checkpoint = new Checkpoint(CheckpointId.New(), null, "m", "a", Now, Snapshot(("a.xml", "1")));

        Assert.Null(checkpoint.ParentId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void Blank_message_is_rejected(string message)
    {
        Assert.Throws<ArgumentException>(() =>
            new Checkpoint(CheckpointId.New(), null, message, "a", Now, Snapshot(("a.xml", "1"))));
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        var snapshot = Snapshot(("a.xml", "1"));

        Assert.Throws<ArgumentNullException>(() => new Checkpoint(CheckpointId.New(), null, null!, "a", Now, snapshot));
        Assert.Throws<ArgumentNullException>(() => new Checkpoint(CheckpointId.New(), null, "m", null!, Now, snapshot));
        Assert.Throws<ArgumentNullException>(() => new Checkpoint(CheckpointId.New(), null, "m", "a", Now, null!));
    }

    [Fact]
    public void Checkpoint_cannot_be_its_own_parent()
    {
        var id = CheckpointId.New();

        Assert.Throws<ArgumentException>(() => new Checkpoint(id, id, "m", "a", Now, Snapshot(("a.xml", "1"))));
    }
}
