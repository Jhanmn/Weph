using System.Text;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Tests.Fakes;

/// <summary>
/// A "package" in these tests is text of the form <c>path=content|path=content</c>, which keeps
/// the use-case tests independent from real zip/OpenXML handling.
/// </summary>
internal static class FakePackage
{
    public static byte[] Of(params string[] parts) => Encoding.UTF8.GetBytes(string.Join('|', parts));

    public static string Text(byte[] package) => Encoding.UTF8.GetString(package);
}

internal sealed class FakeSnapshotter : IPackageSnapshotter
{
    public CapturedPackage Capture(byte[] package)
    {
        var content = new Dictionary<ContentHash, byte[]>();
        var entries = new List<PackageEntry>();
        foreach (var part in Encoding.UTF8.GetString(package).Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            var path = part[..separator];
            var bytes = Encoding.UTF8.GetBytes(part[(separator + 1)..]);
            var hash = ContentHash.Compute(bytes);
            content.TryAdd(hash, bytes);
            entries.Add(new PackageEntry(path, hash, hash, bytes.Length));
        }

        return new CapturedPackage(new Snapshot(entries), content);
    }

    public byte[] Restore(Snapshot snapshot, BlobStore blobs) =>
        FakePackage.Of([.. snapshot.Entries.Select(e => $"{e.Path}={Encoding.UTF8.GetString(blobs.Get(e.Hash))}")]);
}

/// <summary>
/// "Embeds" a history by appending a marker to the package and keeping a copy of the history on
/// the side, mimicking that a real embedder serialises it (so later edits of the live object do not leak).
/// </summary>
internal sealed class FakeEmbedder : IHistoryEmbedder
{
    private const string Marker = "\n#HISTORY:";

    private readonly Dictionary<Guid, CheckpointHistory> _stored = [];

    public Func<Exception>? ExtractFailure { get; set; }

    public int EmbedCalls { get; private set; }

    public ExtractedDocument Extract(byte[] package, DocumentKind kind)
    {
        if (ExtractFailure is { } failure)
        {
            throw failure();
        }

        var text = Encoding.UTF8.GetString(package);
        var index = text.IndexOf(Marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return new ExtractedDocument(new CheckpointHistory(), package, 0);
        }

        var id = Guid.Parse(text[(index + Marker.Length)..]);
        return new ExtractedDocument(Clone(_stored[id]), Encoding.UTF8.GetBytes(text[..index]), 123);
    }

    public byte[] Embed(byte[] content, DocumentKind kind, CheckpointHistory history)
    {
        EmbedCalls++;
        var id = Guid.NewGuid();
        _stored[id] = Clone(history);
        return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(content) + Marker + id);
    }

    /// <summary>The history that a written file carries, or <c>null</c> when it has none.</summary>
    public CheckpointHistory? HistoryOf(byte[] file)
    {
        var text = Encoding.UTF8.GetString(file);
        var index = text.IndexOf(Marker, StringComparison.Ordinal);
        return index < 0 ? null : Clone(_stored[Guid.Parse(text[(index + Marker.Length)..])]);
    }

    /// <summary>The document content of a written file without the embedded history.</summary>
    public string ContentOf(byte[] file) => Encoding.UTF8.GetString(Extract(file, DocumentKind.Word).Content);

    private static CheckpointHistory Clone(CheckpointHistory history)
    {
        var blobs = new BlobStore();
        foreach (var hash in history.Blobs.Hashes)
        {
            blobs.Add(hash, history.Blobs.Get(hash));
        }

        return new CheckpointHistory([.. history.Checkpoints], history.HeadId, blobs, history.DeletedIds);
    }
}
