using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;

namespace Weph.Engine.Application.Ports;

/// <summary>Hides a <see cref="CheckpointHistory"/> inside an Office package and gets it back out.</summary>
public interface IHistoryEmbedder
{
    /// <summary>
    /// Separates the embedded history from the document. When the package carries no history,
    /// an empty history and the untouched package are returned.
    /// </summary>
    ExtractedDocument Extract(byte[] package, DocumentKind kind);

    /// <summary>Returns a copy of <paramref name="content"/> that carries <paramref name="history"/>.</summary>
    byte[] Embed(byte[] content, DocumentKind kind, CheckpointHistory history);
}

/// <param name="History">The embedded history (empty when there was none).</param>
/// <param name="Content">The package without any Weph data.</param>
/// <param name="EmbeddedLength">Size in bytes of the serialized history inside the package.</param>
public sealed record ExtractedDocument(CheckpointHistory History, byte[] Content, long EmbeddedLength);
