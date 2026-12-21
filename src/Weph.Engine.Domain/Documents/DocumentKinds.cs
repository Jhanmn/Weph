using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Domain.Documents;

/// <summary>Maps file extensions to the Office application family that owns them.</summary>
public static class DocumentKinds
{
    private static readonly Dictionary<string, DocumentKind> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".docx"] = DocumentKind.Word,
        [".docm"] = DocumentKind.Word,
        [".dotx"] = DocumentKind.Word,
        [".dotm"] = DocumentKind.Word,
        [".xlsx"] = DocumentKind.Excel,
        [".xlsm"] = DocumentKind.Excel,
        [".xltx"] = DocumentKind.Excel,
        [".xltm"] = DocumentKind.Excel,
        [".pptx"] = DocumentKind.PowerPoint,
        [".pptm"] = DocumentKind.PowerPoint,
        [".potx"] = DocumentKind.PowerPoint,
        [".potm"] = DocumentKind.PowerPoint,
        [".ppsx"] = DocumentKind.PowerPoint,
        [".ppsm"] = DocumentKind.PowerPoint,
    };

    public static IReadOnlyCollection<string> SupportedExtensions => ByExtension.Keys;

    public static bool IsSupported(string path) =>
        ByExtension.ContainsKey(System.IO.Path.GetExtension(path ?? string.Empty));

    public static DocumentKind FromPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var extension = System.IO.Path.GetExtension(path);
        return ByExtension.TryGetValue(extension, out var kind)
            ? kind
            : throw new UnsupportedDocumentException(path);
    }
}
