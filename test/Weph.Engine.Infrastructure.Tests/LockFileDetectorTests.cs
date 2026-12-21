using Weph.Engine.Infrastructure.Platform;
using Weph.Engine.TestSupport;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class LockFileDetectorTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly LockFileDetector _detector = new();

    public void Dispose() => _directory.Dispose();

    private string Document(string name)
    {
        var path = _directory.File(name);
        File.WriteAllText(path, "doc");
        return path;
    }

    private void Lock(string name) => File.WriteAllText(_directory.File(name), "lock");

    [Fact]
    public void A_document_without_lock_file_is_not_open()
    {
        Assert.Null(_detector.FindEditor(Document("Test Filewps.docx")));
    }

    [Theory]
    [InlineData("Test Filewps.docx", ".~st Filewps.docx", "WPS Office")]
    [InlineData("report.docx", ".~lock.report.docx#", "LibreOffice")]
    [InlineData("Book1.xlsx", "~$Book1.xlsx", "Microsoft Office")]
    [InlineData("Quarterly.docx", "~$arterly.docx", "Microsoft Office")]
    [InlineData("Budget1.docx", "~$dget1.docx", "Microsoft Office")]
    public void Lock_files_of_office_suites_are_recognized(string document, string lockFile, string editor)
    {
        var path = Document(document);
        Lock(lockFile);

        Assert.Equal(editor, _detector.FindEditor(path));
    }

    [Fact]
    public void A_lock_file_of_another_document_does_not_count()
    {
        var path = Document("report.docx");
        Lock(".~lock.other.docx#");

        Assert.Null(_detector.FindEditor(path));
    }

    [Theory]
    [InlineData("Book1.xlsx", "XBook1.xlsx", "MyBook1.xlsx")]
    [InlineData("Deck.pptx", "XDeck.pptx", "MyDeck.pptx")]
    public void An_open_document_does_not_mark_its_neighbours_as_open(string open, params string[] neighbours)
    {
        var path = Document(open);
        Lock("~$" + open);

        Assert.Equal("Microsoft Office", _detector.FindEditor(path));
        Assert.All(neighbours, n => Assert.Null(_detector.FindEditor(Document(n))));
    }

    [Fact]
    public void A_missing_document_can_still_be_open()
    {
        var path = _directory.File("gone.docx");
        Lock(".~lock.gone.docx#");

        Assert.Equal("LibreOffice", _detector.FindEditor(path));
    }

    [Fact]
    public void Short_names_do_not_break_the_candidates()
    {
        Assert.NotEmpty(LockFileDetector.Candidates("a"));
        Assert.Null(_detector.FindEditor(Document("a")));
    }
}
