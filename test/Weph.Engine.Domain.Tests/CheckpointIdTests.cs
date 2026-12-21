using Weph.Engine.Domain.Checkpoints;

namespace Weph.Engine.Domain.Tests;

public sealed class CheckpointIdTests
{
    [Fact]
    public void New_creates_distinct_ids()
    {
        Assert.NotEqual(CheckpointId.New(), CheckpointId.New());
    }

    [Fact]
    public void ToString_and_Parse_roundtrip()
    {
        var id = CheckpointId.New();

        Assert.Equal(id, CheckpointId.Parse(id.ToString()));
    }

    [Fact]
    public void ToString_uses_the_hyphenated_guid_format()
    {
        var guid = Guid.NewGuid();

        Assert.Equal(guid.ToString("D"), new CheckpointId(guid).ToString());
    }

    [Fact]
    public void Short_is_the_first_eight_characters_without_hyphens()
    {
        var guid = Guid.Parse("12345678-1234-1234-1234-1234567890ab");

        Assert.Equal("12345678", new CheckpointId(guid).Short);
    }

    [Fact]
    public void Parse_throws_for_garbage()
    {
        Assert.Throws<FormatException>(() => CheckpointId.Parse("nope"));
    }

    [Fact]
    public void TryParse_succeeds_for_a_valid_guid()
    {
        var id = CheckpointId.New();

        Assert.True(CheckpointId.TryParse(id.ToString(), out var parsed));
        Assert.Equal(id, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    public void TryParse_fails_for_invalid_input(string? value)
    {
        Assert.False(CheckpointId.TryParse(value, out var parsed));
        Assert.Equal(default, parsed);
    }
}
