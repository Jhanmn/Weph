using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Domain.Tests;

public sealed class DocumentKindsTests
{
    public static TheoryData<string, DocumentKind> Extensions => new()
    {
        { ".docx", DocumentKind.Word },
        { ".docm", DocumentKind.Word },
        { ".dotx", DocumentKind.Word },
        { ".dotm", DocumentKind.Word },
        { ".xlsx", DocumentKind.Excel },
        { ".xlsm", DocumentKind.Excel },
        { ".xltx", DocumentKind.Excel },
        { ".xltm", DocumentKind.Excel },
        { ".pptx", DocumentKind.PowerPoint },
        { ".pptm", DocumentKind.PowerPoint },
        { ".potx", DocumentKind.PowerPoint },
        { ".potm", DocumentKind.PowerPoint },
        { ".ppsx", DocumentKind.PowerPoint },
        { ".ppsm", DocumentKind.PowerPoint },
    };

    [Theory]
    [MemberData(nameof(Extensions))]
    public void FromPath_maps_every_supported_extension(string extension, DocumentKind expected)
    {
        Assert.Equal(expected, DocumentKinds.FromPath("report" + extension));
        Assert.True(DocumentKinds.IsSupported("report" + extension));
    }

    [Theory]
    [InlineData("REPORT.DOCX", DocumentKind.Word)]
    [InlineData("Sheet.XlSx", DocumentKind.Excel)]
    [InlineData("deck.PPTM", DocumentKind.PowerPoint)]
    public void Extensions_are_case_insensitive(string path, DocumentKind expected)
    {
        Assert.Equal(expected, DocumentKinds.FromPath(path));
        Assert.True(DocumentKinds.IsSupported(path));
    }

    [Fact]
    public void FromPath_works_with_directories_in_the_path()
    {
        Assert.Equal(DocumentKind.Excel, DocumentKinds.FromPath("/home/user/some.dir.docx/book.xlsx"));
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("old.doc")]
    [InlineData("old.xls")]
    [InlineData("noextension")]
    [InlineData("archive.docx.zip")]
    [InlineData("")]
    public void FromPath_throws_UnsupportedDocumentException_for_other_files(string path)
    {
        var exception = Assert.Throws<UnsupportedDocumentException>(() => DocumentKinds.FromPath(path));

        Assert.Equal(path, exception.Path);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("old.doc")]
    [InlineData("noextension")]
    [InlineData("")]
    public void IsSupported_is_false_for_other_files(string path)
    {
        Assert.False(DocumentKinds.IsSupported(path));
    }

    [Fact]
    public void IsSupported_is_false_for_null()
    {
        Assert.False(DocumentKinds.IsSupported(null!));
    }

    [Fact]
    public void FromPath_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentKinds.FromPath(null!));
    }

    [Fact]
    public void SupportedExtensions_lists_all_mapped_extensions()
    {
        Assert.Equal(Extensions.Count(), DocumentKinds.SupportedExtensions.Count);
        Assert.Contains(".docx", DocumentKinds.SupportedExtensions);
    }

    [Fact]
    public void Unsupported_document_message_names_only_the_file()
    {
        var exception = new UnsupportedDocumentException("/some/dir/notes.txt");

        Assert.Contains("notes.txt", exception.Message);
        Assert.DoesNotContain("/some/dir", exception.Message);
    }
}
