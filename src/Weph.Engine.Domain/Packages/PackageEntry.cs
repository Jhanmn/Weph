namespace Weph.Engine.Domain.Packages;

/// <summary>
/// One part (zip entry) of an Office package as captured in a snapshot.
/// </summary>
/// <param name="Path">The entry name inside the package, e.g. <c>word/document.xml</c>.</param>
/// <param name="Hash">Hash of the raw bytes. Used as key into the blob store.</param>
/// <param name="Signature">
/// Hash of the semantic content. Equal to <see cref="Hash"/> for ordinary parts; for packaging
/// plumbing (relationships, content types) it is computed from a canonical form so that pure
/// re-serialisation does not count as a change.
/// </param>
/// <param name="Length">Uncompressed size in bytes.</param>
public sealed record PackageEntry(string Path, ContentHash Hash, ContentHash Signature, long Length);
