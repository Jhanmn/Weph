using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Weph.Engine.TestSupport;

/// <summary>Creates small but real Office documents and reads their text back.</summary>
public static class OfficeDocuments
{
    public static byte[] Word(string text)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            main.Document = new W.Document(new W.Body(new W.Paragraph(new W.Run(new W.Text(text)))));
            var styles = main.AddNewPart<StyleDefinitionsPart>();
            styles.Styles = new W.Styles(new W.DocDefaults());
        }

        return stream.ToArray();
    }

    public static string ReadWord(byte[] package)
    {
        using var stream = new MemoryStream(package);
        using var document = WordprocessingDocument.Open(stream, false);
        return document.MainDocumentPart!.Document!.Body!.InnerText;
    }

    /// <summary>Returns a copy of a Word document with its text replaced, like an edit in Word.</summary>
    public static byte[] EditWord(byte[] package, string text)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var body = document.MainDocumentPart!.Document!.Body!;
            body.RemoveAllChildren<W.Paragraph>();
            body.AppendChild(new W.Paragraph(new W.Run(new W.Text(text))));
        }

        return stream.ToArray();
    }

    /// <summary>Adds an image part to a Word document (exercises added parts and relationships).</summary>
    public static byte[] AddWordImage(byte[] package, byte[] png)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var image = document.MainDocumentPart!.AddImagePart(ImagePartType.Png);
            using var imageStream = new MemoryStream(png);
            image.FeedData(imageStream);
        }

        return stream.ToArray();
    }

    public static byte[] Excel(string cellText)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new S.Workbook();
            var sheetPart = workbook.AddNewPart<WorksheetPart>();
            sheetPart.Worksheet = new S.Worksheet(new S.SheetData(
                new S.Row(new S.Cell { CellReference = "A1", DataType = S.CellValues.InlineString, InlineString = new S.InlineString(new S.Text(cellText)) }) { RowIndex = 1 }));
            workbook.Workbook.AppendChild(new S.Sheets(new S.Sheet { Id = workbook.GetIdOfPart(sheetPart), SheetId = 1, Name = "Sheet1" }));
        }

        return stream.ToArray();
    }

    public static byte[] EditExcel(byte[] package, string cellText)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var document = SpreadsheetDocument.Open(stream, true))
        {
            var cell = document.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<S.Cell>().Single();
            cell.InlineString = new S.InlineString(new S.Text(cellText));
        }

        return stream.ToArray();
    }

    public static string ReadExcel(byte[] package)
    {
        using var stream = new MemoryStream(package);
        using var document = SpreadsheetDocument.Open(stream, false);
        return document.WorkbookPart!.WorksheetParts.Single().Worksheet!.InnerText;
    }

    public static byte[] PowerPoint(string title)
    {
        using var stream = new MemoryStream();
        using (var document = PresentationDocument.Create(stream, PresentationDocumentType.Presentation))
        {
            var presentationPart = document.AddPresentationPart();
            presentationPart.Presentation = new P.Presentation();

            var slidePart = presentationPart.AddNewPart<SlidePart>("rId2");
            slidePart.Slide = new P.Slide(new P.CommonSlideData(new P.ShapeTree(
                new P.NonVisualGroupShapeProperties(
                    new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
                    new P.NonVisualGroupShapeDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.GroupShapeProperties(new A.TransformGroup()),
                new P.Shape(
                    new P.NonVisualShapeProperties(
                        new P.NonVisualDrawingProperties { Id = 2U, Name = "Title" },
                        new P.NonVisualShapeDrawingProperties(new A.ShapeLocks { NoGrouping = true }),
                        new P.ApplicationNonVisualDrawingProperties(new P.PlaceholderShape())),
                    new P.ShapeProperties(),
                    new P.TextBody(new A.BodyProperties(), new A.ListStyle(), new A.Paragraph(new A.Run(new A.Text(title))))))));

            var layoutPart = slidePart.AddNewPart<SlideLayoutPart>("rId1");
            layoutPart.SlideLayout = new P.SlideLayout(new P.CommonSlideData(new P.ShapeTree(
                new P.NonVisualGroupShapeProperties(
                    new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
                    new P.NonVisualGroupShapeDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.GroupShapeProperties(new A.TransformGroup()))));

            var masterPart = layoutPart.AddNewPart<SlideMasterPart>("rId1");
            masterPart.SlideMaster = new P.SlideMaster(
                new P.CommonSlideData(new P.ShapeTree(
                    new P.NonVisualGroupShapeProperties(
                        new P.NonVisualDrawingProperties { Id = 1U, Name = string.Empty },
                        new P.NonVisualGroupShapeDrawingProperties(),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.GroupShapeProperties(new A.TransformGroup()))),
                new P.ColorMap
                {
                    Background1 = A.ColorSchemeIndexValues.Light1, Text1 = A.ColorSchemeIndexValues.Dark1,
                    Background2 = A.ColorSchemeIndexValues.Light2, Text2 = A.ColorSchemeIndexValues.Dark2,
                    Accent1 = A.ColorSchemeIndexValues.Accent1, Accent2 = A.ColorSchemeIndexValues.Accent2,
                    Accent3 = A.ColorSchemeIndexValues.Accent3, Accent4 = A.ColorSchemeIndexValues.Accent4,
                    Accent5 = A.ColorSchemeIndexValues.Accent5, Accent6 = A.ColorSchemeIndexValues.Accent6,
                    Hyperlink = A.ColorSchemeIndexValues.Hyperlink, FollowedHyperlink = A.ColorSchemeIndexValues.FollowedHyperlink,
                },
                new P.SlideLayoutIdList(new P.SlideLayoutId { Id = 2147483649U, RelationshipId = "rId1" }));
            masterPart.AddPart(layoutPart, "rId1");
            presentationPart.AddPart(masterPart, "rId1");

            presentationPart.Presentation.AppendChild(new P.SlideMasterIdList(new P.SlideMasterId { Id = 2147483648U, RelationshipId = "rId1" }));
            presentationPart.Presentation.AppendChild(new P.SlideIdList(new P.SlideId { Id = 256U, RelationshipId = "rId2" }));
            presentationPart.Presentation.AppendChild(new P.SlideSize { Cx = 9144000, Cy = 6858000, Type = P.SlideSizeValues.Screen4x3 });
            presentationPart.Presentation.AppendChild(new P.NotesSize { Cx = 6858000, Cy = 9144000 });
        }

        return stream.ToArray();
    }

    public static byte[] EditPowerPoint(byte[] package, string title)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var document = PresentationDocument.Open(stream, true))
        {
            var text = document.PresentationPart!.SlideParts.Single().Slide!.Descendants<A.Text>().Single();
            text.Text = title;
        }

        return stream.ToArray();
    }

    public static string ReadPowerPoint(byte[] package)
    {
        using var stream = new MemoryStream(package);
        using var document = PresentationDocument.Open(stream, false);
        return string.Concat(document.PresentationPart!.SlideParts.Select(s => s.Slide!.InnerText));
    }

    /// <summary>Names of every custom XML part attached anywhere in the package.</summary>
    public static IReadOnlyList<string> CustomXmlPartUris(byte[] package)
    {
        using var stream = new MemoryStream(package);
        using var archive = new System.IO.Compression.ZipArchive(stream);
        return [.. archive.Entries.Select(e => e.FullName).Where(n => n.StartsWith("customXml/", StringComparison.Ordinal))];
    }

    /// <summary>A tiny valid PNG (1×1 pixel).</summary>
    public static byte[] Png { get; } = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static OpenXmlPackage Open(byte[] package, string extension) => extension switch
    {
        ".docx" => WordprocessingDocument.Open(new MemoryStream(package), false),
        ".xlsx" => SpreadsheetDocument.Open(new MemoryStream(package), false),
        ".pptx" => PresentationDocument.Open(new MemoryStream(package), false),
        _ => throw new ArgumentOutOfRangeException(nameof(extension)),
    };
}
