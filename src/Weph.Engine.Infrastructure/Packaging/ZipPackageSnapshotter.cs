using System.IO.Compression;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Infrastructure.Packaging;

/// <summary>
/// Snapshots an Office package at zip-entry level. Every part becomes a content-addressed blob,
/// so unchanged parts (styles, themes, images, fonts…) are shared by all checkpoints.
/// </summary>
public sealed class ZipPackageSnapshotter : IPackageSnapshotter
{
    // Fixed timestamp keeps restored packages byte-for-byte reproducible.
    private static readonly DateTimeOffset EntryTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public CapturedPackage Capture(byte[] package)
    {
        ArgumentNullException.ThrowIfNull(package);

        using var stream = new MemoryStream(package, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var parts = new List<(string Path, byte[] Content)>();
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith('/'))
            {
                continue; // directory entry
            }

            using var entryStream = entry.Open();
            using var buffer = new MemoryStream();
            entryStream.CopyTo(buffer);
            parts.Add((entry.FullName, buffer.ToArray()));
        }

        var paths = parts.Select(p => p.Path).ToList();
        var content = new Dictionary<ContentHash, byte[]>();
        var entries = new List<PackageEntry>(parts.Count);
        foreach (var (path, bytes) in parts)
        {
            var hash = ContentHash.Compute(bytes);
            content.TryAdd(hash, bytes);
            entries.Add(new PackageEntry(path, hash, Signature(path, bytes, hash, paths), bytes.LongLength));
        }

        return new CapturedPackage(new Snapshot(entries), content);
    }

    public byte[] Restore(Snapshot snapshot, BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(blobs);

        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in snapshot.Entries)
            {
                var zipEntry = archive.CreateEntry(entry.Path, CompressionLevel.Optimal);
                zipEntry.LastWriteTime = EntryTimestamp;
                using var entryStream = zipEntry.Open();
                entryStream.Write(blobs.Get(entry.Hash));
            }
        }

        return stream.ToArray();
    }

    private static ContentHash Signature(string path, byte[] bytes, ContentHash hash, IEnumerable<string> allPaths)
    {
        if (string.Equals(path, PackageCanonicalizer.ContentTypesPath, StringComparison.Ordinal))
        {
            return PackageCanonicalizer.ContentTypesSignature(bytes, allPaths);
        }

        return PackageCanonicalizer.IsRelationshipPart(path)
            ? PackageCanonicalizer.RelationshipSignature(bytes)
            : hash;
    }
}
