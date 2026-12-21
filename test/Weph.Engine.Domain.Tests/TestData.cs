using System.Text;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Domain.Tests;

internal static class TestData
{
    public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    public static ContentHash Hash(string text) => ContentHash.Compute(Bytes(text));

    /// <summary>An entry whose signature equals its hash.</summary>
    public static PackageEntry Entry(string path, string content) =>
        new(path, Hash(content), Hash(content), Bytes(content).Length);

    public static PackageEntry Entry(string path, string content, string signatureSource) =>
        new(path, Hash(content), Hash(signatureSource), Bytes(content).Length);

    public static Snapshot Snapshot(params (string Path, string Content)[] parts) =>
        new(parts.Select(p => Entry(p.Path, p.Content)));

    /// <summary>The blob content dictionary that belongs to <see cref="Snapshot"/>.</summary>
    public static Dictionary<ContentHash, byte[]> Content(params (string Path, string Content)[] parts) =>
        parts.Select(p => p.Content).Distinct().ToDictionary(Hash, Bytes);
}
