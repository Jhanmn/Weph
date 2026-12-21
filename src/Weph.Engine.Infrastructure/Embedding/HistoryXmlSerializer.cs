using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Infrastructure.Embedding;

/// <summary>
/// Serialises a history to the XML that lives in the document's custom XML part. Plain XML is
/// what Office round-trips reliably; part contents are Brotli-compressed and Base64-encoded.
/// </summary>
public sealed class HistoryXmlSerializer
{
    public const string Namespace = "urn:weph:history:v1";
    public const int FormatVersion = 1;

    private static readonly XNamespace Ns = Namespace;

    public byte[] Serialize(CheckpointHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);

        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            writer.WriteStartDocument(standalone: true);
            writer.WriteStartElement("history", Namespace);
            writer.WriteAttributeString("formatVersion", FormatVersion.ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("generator", "Weph");
            if (history.HeadId is { } head)
            {
                writer.WriteAttributeString("head", head.ToString());
            }

            writer.WriteStartElement("checkpoints", Namespace);
            foreach (var checkpoint in history.Checkpoints)
            {
                WriteCheckpoint(writer, checkpoint);
            }

            writer.WriteEndElement();

            if (history.DeletedIds.Count > 0)
            {
                writer.WriteStartElement("deleted", Namespace);
                foreach (var id in history.DeletedIds.Select(d => d.ToString()).Order(StringComparer.Ordinal))
                {
                    writer.WriteStartElement("checkpoint", Namespace);
                    writer.WriteAttributeString("id", id);
                    writer.WriteEndElement();
                }

                writer.WriteEndElement();
            }

            writer.WriteStartElement("blobs", Namespace);
            foreach (var hash in history.Blobs.Hashes.OrderBy(h => h.Value, StringComparer.Ordinal))
            {
                WriteBlob(writer, hash, history.Blobs.Get(hash));
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return stream.ToArray();
    }

    public CheckpointHistory Deserialize(Stream xml)
    {
        ArgumentNullException.ThrowIfNull(xml);

        XDocument document;
        try
        {
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            document = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new CorruptHistoryException("The embedded history is not valid XML.", exception);
        }

        var root = document.Root;
        if (root is null || root.Name != Ns + "history")
        {
            throw new CorruptHistoryException("The embedded part is not a Weph history.");
        }

        try
        {
            var version = (int?)root.Attribute("formatVersion") ?? 0;
            if (version > FormatVersion)
            {
                throw new CorruptHistoryException("This history was written by a newer version of Weph.");
            }

            var blobs = new BlobStore();
            foreach (var blob in root.Element(Ns + "blobs")?.Elements(Ns + "blob") ?? [])
            {
                var hash = new ContentHash(Required(blob, "hash"));
                blobs.Add(hash, ReadBlob(blob));
            }

            var checkpoints = (root.Element(Ns + "checkpoints")?.Elements(Ns + "checkpoint") ?? [])
                .Select(ReadCheckpoint)
                .ToList();

            var head = (string?)root.Attribute("head") is { } headValue ? CheckpointId.Parse(headValue) : (CheckpointId?)null;
            var deleted = (root.Element(Ns + "deleted")?.Elements(Ns + "checkpoint") ?? [])
                .Select(e => CheckpointId.Parse(Required(e, "id")));
            return new CheckpointHistory(checkpoints, head, blobs, deleted);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or InvalidDataException)
        {
            throw new CorruptHistoryException("The embedded history is damaged.", exception);
        }
    }

    /// <summary>Cheap check that only reads the root element.</summary>
    public static bool IsHistory(Stream xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        try
        {
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            reader.MoveToContent();
            return reader.NodeType == XmlNodeType.Element && reader.LocalName == "history" && reader.NamespaceURI == Namespace;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static void WriteCheckpoint(XmlWriter writer, Checkpoint checkpoint)
    {
        writer.WriteStartElement("checkpoint", Namespace);
        writer.WriteAttributeString("id", checkpoint.Id.ToString());
        if (checkpoint.ParentId is { } parent)
        {
            writer.WriteAttributeString("parent", parent.ToString());
        }

        writer.WriteAttributeString("createdAt", checkpoint.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("author", checkpoint.Author);
        writer.WriteElementString("message", Namespace, checkpoint.Message);

        writer.WriteStartElement("entries", Namespace);
        foreach (var entry in checkpoint.Snapshot.Entries)
        {
            writer.WriteStartElement("entry", Namespace);
            writer.WriteAttributeString("path", entry.Path);
            writer.WriteAttributeString("hash", entry.Hash.Value);
            if (entry.Signature != entry.Hash)
            {
                writer.WriteAttributeString("signature", entry.Signature.Value);
            }

            writer.WriteAttributeString("length", entry.Length.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteBlob(XmlWriter writer, ContentHash hash, byte[] content)
    {
        var compressed = Compress(content);
        var useCompression = compressed.Length < content.Length;
        var payload = useCompression ? compressed : content;

        writer.WriteStartElement("blob", Namespace);
        writer.WriteAttributeString("hash", hash.Value);
        writer.WriteAttributeString("length", content.Length.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("encoding", useCompression ? "brotli" : "raw");
        writer.WriteBase64(payload, 0, payload.Length);
        writer.WriteEndElement();
    }

    private static Checkpoint ReadCheckpoint(XElement element)
    {
        var entries = (element.Element(Ns + "entries")?.Elements(Ns + "entry") ?? [])
            .Select(e =>
            {
                var hash = new ContentHash(Required(e, "hash"));
                var signature = (string?)e.Attribute("signature") is { } value ? new ContentHash(value) : hash;
                return new PackageEntry(Required(e, "path"), hash, signature, long.Parse(Required(e, "length"), CultureInfo.InvariantCulture));
            });

        var parent = (string?)element.Attribute("parent") is { } parentValue ? CheckpointId.Parse(parentValue) : (CheckpointId?)null;
        return new Checkpoint(
            CheckpointId.Parse(Required(element, "id")),
            parent,
            (string?)element.Element(Ns + "message") ?? string.Empty,
            (string?)element.Attribute("author") ?? string.Empty,
            DateTimeOffset.Parse(Required(element, "createdAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            new Snapshot(entries));
    }

    private static byte[] ReadBlob(XElement element)
    {
        var payload = Convert.FromBase64String(element.Value);
        var length = int.Parse(Required(element, "length"), CultureInfo.InvariantCulture);
        var content = (string?)element.Attribute("encoding") switch
        {
            "brotli" => Decompress(payload, length),
            "raw" or null => payload,
            var other => throw new FormatException($"Unknown blob encoding '{other}'."),
        };

        return content.Length == length ? content : throw new InvalidDataException("Blob length mismatch.");
    }

    private static string Required(XElement element, string attribute) =>
        (string?)element.Attribute(attribute) ?? throw new FormatException($"<{element.Name.LocalName}> lacks '{attribute}'.");

    private static byte[] Compress(byte[] content)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            brotli.Write(content);
        }

        return output.ToArray();
    }

    private static byte[] Decompress(byte[] payload, int expectedLength)
    {
        using var input = new MemoryStream(payload, writable: false);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream(expectedLength);
        brotli.CopyTo(output);
        return output.ToArray();
    }
}
