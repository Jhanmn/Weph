using System.Text;
using System.Xml;
using System.Xml.Linq;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Infrastructure.Packaging;

/// <summary>
/// Computes semantic signatures for package plumbing. Relationship and content-type parts get
/// re-serialised whenever a part is added or removed (which happens every time history is
/// embedded); their bytes change while their meaning does not. Signatures make that invisible.
/// </summary>
internal static class PackageCanonicalizer
{
    public const string ContentTypesPath = "[Content_Types].xml";

    public static bool IsRelationshipPart(string path) =>
        path.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)
        && (path.StartsWith("_rels/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/_rels/", StringComparison.OrdinalIgnoreCase));

    public static ContentHash RelationshipSignature(byte[] content)
    {
        try
        {
            var document = Parse(content);
            var lines = document.Root!.Elements()
                .Where(e => e.Name.LocalName == "Relationship")
                .Select(e => string.Join(
                    '\u001f',
                    (string?)e.Attribute("Id") ?? string.Empty,
                    (string?)e.Attribute("Type") ?? string.Empty,
                    (string?)e.Attribute("Target") ?? string.Empty,
                    (string?)e.Attribute("TargetMode") ?? "Internal"))
                .Order(StringComparer.Ordinal);
            return Hash("rels", lines);
        }
        catch (XmlException)
        {
            return ContentHash.Compute(content);
        }
    }

    /// <summary>
    /// Signature of the content-types part: the effective content type of every part that actually
    /// exists. Unused defaults and override ordering do not matter.
    /// </summary>
    public static ContentHash ContentTypesSignature(byte[] content, IEnumerable<string> partPaths)
    {
        try
        {
            var root = Parse(content).Root!;
            var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var element in root.Elements())
            {
                var contentType = ((string?)element.Attribute("ContentType") ?? string.Empty).Trim().ToLowerInvariant();
                switch (element.Name.LocalName)
                {
                    case "Default" when element.Attribute("Extension") is { } extension:
                        defaults[extension.Value] = contentType;
                        break;
                    case "Override" when element.Attribute("PartName") is { } partName:
                        overrides[partName.Value] = contentType;
                        break;
                }
            }

            var lines = partPaths
                .Where(p => !string.Equals(p, ContentTypesPath, StringComparison.Ordinal))
                .Select(p =>
                {
                    var partName = "/" + p;
                    var extension = Path.GetExtension(p).TrimStart('.');
                    var type = overrides.TryGetValue(partName, out var overridden)
                        ? overridden
                        : defaults.GetValueOrDefault(extension, "?");
                    return $"{partName.ToUpperInvariant()}={type}";
                })
                .Order(StringComparer.Ordinal);
            return Hash("types", lines);
        }
        catch (XmlException)
        {
            return ContentHash.Compute(content);
        }
    }

    private static XDocument Parse(byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var document = XDocument.Load(reader);
        return document.Root is null ? throw new XmlException("Empty document.") : document;
    }

    private static ContentHash Hash(string kind, IEnumerable<string> lines)
    {
        var builder = new StringBuilder(kind).Append('\n');
        foreach (var line in lines)
        {
            builder.Append(line).Append('\n');
        }

        return ContentHash.Compute(Encoding.UTF8.GetBytes(builder.ToString()));
    }
}
