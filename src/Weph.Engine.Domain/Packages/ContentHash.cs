using System.Security.Cryptography;

namespace Weph.Engine.Domain.Packages;

/// <summary>A SHA-256 content address, stored as lowercase hex.</summary>
public readonly record struct ContentHash
{
    private const int HexLength = 64;

    public ContentHash(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length != HexLength || !value.All(Uri.IsHexDigit))
        {
            throw new ArgumentException($"'{value}' is not a SHA-256 hex digest.", nameof(value));
        }

        Value = value.ToLowerInvariant();
    }

    public string Value { get; }

    /// <summary>First 8 hex characters, for display.</summary>
    public string Short => Value[..8];

    public static ContentHash Compute(ReadOnlySpan<byte> content) =>
        new(Convert.ToHexStringLower(SHA256.HashData(content)));

    public override string ToString() => Value;
}
