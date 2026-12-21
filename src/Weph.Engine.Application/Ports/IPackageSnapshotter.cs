using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Ports;

/// <summary>Turns an Office package into a content-addressed snapshot and back.</summary>
public interface IPackageSnapshotter
{
    CapturedPackage Capture(byte[] package);

    byte[] Restore(Snapshot snapshot, BlobStore blobs);
}

/// <param name="Snapshot">The manifest of the package.</param>
/// <param name="Content">Raw bytes of every entry, keyed by <see cref="PackageEntry.Hash"/>.</param>
public sealed record CapturedPackage(Snapshot Snapshot, IReadOnlyDictionary<ContentHash, byte[]> Content);
