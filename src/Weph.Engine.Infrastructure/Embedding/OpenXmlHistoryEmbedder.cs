using DocumentFormat.OpenXml.CustomXmlDataProperties;
using DocumentFormat.OpenXml.Packaging;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;

namespace Weph.Engine.Infrastructure.Embedding;

/// <summary>
/// Stores the history in a Custom XML Data Store part (<c>customXml/itemN.xml</c>) attached to the
/// document's main part. Word, Excel and PowerPoint preserve such parts when they save, so the
/// history travels with the file wherever it goes.
/// </summary>
public sealed class OpenXmlHistoryEmbedder(HistoryXmlSerializer serializer) : IHistoryEmbedder
{
    public ExtractedDocument Extract(byte[] package, DocumentKind kind)
    {
        ArgumentNullException.ThrowIfNull(package);

        using var stream = new MemoryStream();
        stream.Write(package);
        stream.Position = 0;

        CheckpointHistory history;
        long embeddedLength;
        using (var document = OpenPackage(stream, kind))
        {
            var root = MainPart(document, kind);
            var part = FindHistoryPart(root);
            if (part is null)
            {
                // Untouched: hand back the original bytes, not a re-saved copy.
                return new ExtractedDocument(new CheckpointHistory(), package, 0);
            }

            using (var partStream = part.GetStream(FileMode.Open, FileAccess.Read))
            {
                embeddedLength = partStream.Length;
                history = serializer.Deserialize(partStream);
            }

            root.DeletePart(part);
            document.Save();
        }

        return new ExtractedDocument(history, stream.ToArray(), embeddedLength);
    }

    public byte[] Embed(byte[] content, DocumentKind kind, CheckpointHistory history)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(history);

        using var stream = new MemoryStream();
        stream.Write(content);
        stream.Position = 0;

        using (var document = OpenPackage(stream, kind))
        {
            var root = MainPart(document, kind);
            if (FindHistoryPart(root) is { } existing)
            {
                root.DeletePart(existing);
            }

            var part = root.AddNewPart<CustomXmlPart>("application/xml");
            using (var partStream = part.GetStream(FileMode.Create, FileAccess.Write))
            {
                partStream.Write(serializer.Serialize(history));
            }

            // The properties part gives the data store item an ID; Office uses it to keep the part alive.
            var properties = part.AddNewPart<CustomXmlPropertiesPart>();
            var item = new DataStoreItem { ItemId = $"{{{Guid.NewGuid().ToString().ToUpperInvariant()}}}" };
            item.AppendChild(new SchemaReferences(new SchemaReference { Uri = HistoryXmlSerializer.Namespace }));
            item.Save(properties);

            document.Save();
        }

        return stream.ToArray();
    }

    private static OpenXmlPackage OpenPackage(Stream stream, DocumentKind kind)
    {
        var settings = new OpenSettings { AutoSave = false };
        return kind switch
        {
            DocumentKind.Word => WordprocessingDocument.Open(stream, true, settings),
            DocumentKind.Excel => SpreadsheetDocument.Open(stream, true, settings),
            DocumentKind.PowerPoint => PresentationDocument.Open(stream, true, settings),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    private static OpenXmlPart MainPart(OpenXmlPackage document, DocumentKind kind)
    {
        OpenXmlPart? part = kind switch
        {
            DocumentKind.Word => ((WordprocessingDocument)document).MainDocumentPart,
            DocumentKind.Excel => ((SpreadsheetDocument)document).WorkbookPart,
            DocumentKind.PowerPoint => ((PresentationDocument)document).PresentationPart,
            _ => null,
        };

        return part ?? throw new InvalidDataException($"The package has no main {kind} part.");
    }

    private static CustomXmlPart? FindHistoryPart(OpenXmlPart root) =>
        root.GetPartsOfType<CustomXmlPart>().FirstOrDefault(part =>
        {
            using var partStream = part.GetStream(FileMode.Open, FileAccess.Read);
            return HistoryXmlSerializer.IsHistory(partStream);
        });
}
