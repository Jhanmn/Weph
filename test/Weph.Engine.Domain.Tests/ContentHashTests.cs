using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Domain.Tests;

public sealed class ContentHashTests
{
    // SHA-256 of the empty input and of "abc".
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    [Fact]
    public void Compute_returns_known_sha256_for_empty_input()
    {
        Assert.Equal(EmptySha256, ContentHash.Compute([]).Value);
    }

    [Fact]
    public void Compute_returns_known_sha256_for_text()
    {
        Assert.Equal(AbcSha256, ContentHash.Compute("abc"u8).Value);
    }

    [Fact]
    public void Compute_is_deterministic_and_content_sensitive()
    {
        Assert.Equal(TestData.Hash("a"), TestData.Hash("a"));
        Assert.NotEqual(TestData.Hash("a"), TestData.Hash("b"));
    }

    [Fact]
    public void Constructor_normalizes_uppercase_hex_to_lowercase()
    {
        var hash = new ContentHash(AbcSha256.ToUpperInvariant());

        Assert.Equal(AbcSha256, hash.Value);
    }

    [Fact]
    public void Hashes_that_differ_only_in_case_are_equal()
    {
        var lower = new ContentHash(AbcSha256);
        var upper = new ContentHash(AbcSha256.ToUpperInvariant());

        Assert.Equal(lower, upper);
        Assert.True(lower == upper);
        Assert.Equal(lower.GetHashCode(), upper.GetHashCode());
    }

    [Fact]
    public void Different_hashes_are_not_equal()
    {
        Assert.True(new ContentHash(AbcSha256) != new ContentHash(EmptySha256));
    }

    [Fact]
    public void Short_returns_first_eight_characters()
    {
        Assert.Equal("ba7816bf", new ContentHash(AbcSha256).Short);
    }

    [Fact]
    public void ToString_returns_the_value()
    {
        Assert.Equal(AbcSha256, new ContentHash(AbcSha256).ToString());
    }

    [Fact]
    public void Constructor_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => new ContentHash(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a")] // 63 chars
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad0")] // 65 chars
    [InlineData("za7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")] // non-hex
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a ")] // space
    public void Constructor_rejects_values_that_are_not_sha256_hex(string value)
    {
        Assert.Throws<ArgumentException>(() => new ContentHash(value));
    }
}
