using System.Globalization;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Packages;

namespace Weph.Formatting;

/// <summary>Human-friendly text for sizes, times and engine enums.</summary>
public static class Format
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB"];

    public static string Bytes(long bytes)
    {
        var value = (double)Math.Abs(bytes);
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var sign = bytes < 0 ? "−" : string.Empty;
        var number = unit == 0 ? value.ToString("0", CultureInfo.CurrentCulture) : value.ToString("0.#", CultureInfo.CurrentCulture);
        return $"{sign}{number} {Units[unit]}";
    }

    public static string SignedBytes(long bytes) => bytes switch
    {
        > 0 => "+" + Bytes(bytes),
        0 => "±0 B",
        _ => Bytes(bytes),
    };

    public static string Relative(DateTimeOffset time, DateTimeOffset now)
    {
        var age = now - time;
        return age switch
        {
            { TotalSeconds: < 45 } => "just now",
            { TotalMinutes: < 2 } => "a minute ago",
            { TotalMinutes: < 60 } => $"{(int)age.TotalMinutes} minutes ago",
            { TotalHours: < 2 } => "an hour ago",
            { TotalHours: < 24 } => $"{(int)age.TotalHours} hours ago",
            { TotalDays: < 2 } => "yesterday",
            { TotalDays: < 30 } => $"{(int)age.TotalDays} days ago",
            _ => time.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture),
        };
    }

    public static string Timestamp(DateTimeOffset time) =>
        time.ToLocalTime().ToString("ddd, d MMM yyyy · HH:mm", CultureInfo.CurrentCulture);

    public static string KindName(DocumentKind kind) => kind switch
    {
        DocumentKind.Word => "Word document",
        DocumentKind.Excel => "Excel workbook",
        DocumentKind.PowerPoint => "PowerPoint presentation",
        _ => kind.ToString(),
    };

    public static string KindGlyph(DocumentKind kind) => kind switch
    {
        DocumentKind.Word => "W",
        DocumentKind.Excel => "X",
        DocumentKind.PowerPoint => "P",
        _ => "?",
    };

    public static string State(WorkingState state) => state switch
    {
        WorkingState.Untracked => "No checkpoints",
        WorkingState.Clean => "Up to date",
        WorkingState.Modified => "Changed",
        WorkingState.Missing => "File missing",
        WorkingState.Unreadable => "Unreadable",
        _ => state.ToString(),
    };

    public static string Change(PartChangeKind kind) => kind switch
    {
        PartChangeKind.Added => "Added",
        PartChangeKind.Removed => "Removed",
        PartChangeKind.Modified => "Changed",
        _ => kind.ToString(),
    };

    /// <summary>Explains a package part in Office terms, e.g. <c>word/document.xml</c> → "Document body".</summary>
    public static string PartDescription(string path)
    {
        var name = Path.GetFileName(path);
        return path switch
        {
            "word/document.xml" => "Document body",
            "word/styles.xml" or "xl/styles.xml" => "Styles",
            "word/numbering.xml" => "Lists & numbering",
            "word/settings.xml" or "xl/workbook.xml" or "ppt/presentation.xml" => "Document settings",
            "word/comments.xml" => "Comments",
            "word/footnotes.xml" => "Footnotes",
            "word/endnotes.xml" => "Endnotes",
            "xl/sharedStrings.xml" => "Cell text",
            "docProps/core.xml" => "Properties",
            "docProps/app.xml" => "App properties",
            "[Content_Types].xml" => "Package content types",
            _ when path.StartsWith("word/header", StringComparison.Ordinal) => "Header",
            _ when path.StartsWith("word/footer", StringComparison.Ordinal) => "Footer",
            _ when path.StartsWith("xl/worksheets/", StringComparison.Ordinal) && !path.Contains("_rels", StringComparison.Ordinal) => "Worksheet " + Path.GetFileNameWithoutExtension(name).Replace("sheet", string.Empty, StringComparison.Ordinal),
            _ when path.StartsWith("xl/charts/", StringComparison.Ordinal) || path.StartsWith("word/charts/", StringComparison.Ordinal) || path.StartsWith("ppt/charts/", StringComparison.Ordinal) => "Chart",
            _ when path.StartsWith("ppt/slides/", StringComparison.Ordinal) && !path.Contains("_rels", StringComparison.Ordinal) => "Slide " + Path.GetFileNameWithoutExtension(name).Replace("slide", string.Empty, StringComparison.Ordinal),
            _ when path.StartsWith("ppt/notesSlides/", StringComparison.Ordinal) && !path.Contains("_rels", StringComparison.Ordinal) => "Speaker notes",
            _ when path.Contains("/media/", StringComparison.Ordinal) => "Image",
            _ when path.Contains("/theme/", StringComparison.Ordinal) => "Theme",
            _ when path.Contains("/embeddings/", StringComparison.Ordinal) => "Embedded object",
            _ when path.EndsWith(".rels", StringComparison.Ordinal) => "Links",
            _ => "Part",
        };
    }
}
