using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Packages;
using Weph.Formatting;

namespace Weph.Tests.Formatting;

public sealed class FormatTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(2048, "2 KB")]
    [InlineData(5 * 1024 * 1024, "5 MB")]
    public void Bytes_picks_a_readable_unit(long bytes, string expected)
    {
        using var _ = new CultureScope("en-US");
        Assert.Equal(expected, Format.Bytes(bytes));
    }

    [Fact]
    public void Bytes_keeps_one_decimal_and_the_sign()
    {
        using var _ = new CultureScope("en-US");
        Assert.Equal("1.5 KB", Format.Bytes(1536));
        Assert.Equal("−1.5 KB", Format.Bytes(-1536));
    }

    [Fact]
    public void SignedBytes_marks_growth_shrinkage_and_no_change()
    {
        using var _ = new CultureScope("en-US");
        Assert.Equal("+2 KB", Format.SignedBytes(2048));
        Assert.Equal("−3 B", Format.SignedBytes(-3));
        Assert.Equal("±0 B", Format.SignedBytes(0));
    }

    [Theory]
    [InlineData(10, "just now")]
    [InlineData(90, "a minute ago")]
    [InlineData(5 * 60, "5 minutes ago")]
    [InlineData(90 * 60, "an hour ago")]
    [InlineData(5 * 3600, "5 hours ago")]
    [InlineData(30 * 3600, "yesterday")]
    [InlineData(5 * 86400, "5 days ago")]
    public void Relative_describes_recent_times(int secondsAgo, string expected) =>
        Assert.Equal(expected, Format.Relative(Now.AddSeconds(-secondsAgo), Now));

    [Fact]
    public void Relative_falls_back_to_a_date_for_old_times()
    {
        using var _ = new CultureScope("en-US");
        Assert.Contains("2025", Format.Relative(new DateTimeOffset(2025, 3, 1, 12, 0, 0, TimeSpan.Zero), Now));
    }

    [Theory]
    [InlineData(DocumentKind.Word, "W", "Word document")]
    [InlineData(DocumentKind.Excel, "X", "Excel workbook")]
    [InlineData(DocumentKind.PowerPoint, "P", "PowerPoint presentation")]
    public void Kinds_have_glyphs_and_names(DocumentKind kind, string glyph, string name)
    {
        Assert.Equal(glyph, Format.KindGlyph(kind));
        Assert.Equal(name, Format.KindName(kind));
    }

    [Theory]
    [InlineData(WorkingState.Untracked, "No checkpoints")]
    [InlineData(WorkingState.Clean, "Up to date")]
    [InlineData(WorkingState.Modified, "Changed")]
    [InlineData(WorkingState.Missing, "File missing")]
    [InlineData(WorkingState.Unreadable, "Unreadable")]
    public void States_have_labels(WorkingState state, string label) => Assert.Equal(label, Format.State(state));

    [Theory]
    [InlineData(PartChangeKind.Added, "Added")]
    [InlineData(PartChangeKind.Removed, "Removed")]
    [InlineData(PartChangeKind.Modified, "Changed")]
    public void Changes_have_labels(PartChangeKind kind, string label) => Assert.Equal(label, Format.Change(kind));

    [Theory]
    [InlineData("word/document.xml", "Document body")]
    [InlineData("word/styles.xml", "Styles")]
    [InlineData("xl/styles.xml", "Styles")]
    [InlineData("word/header1.xml", "Header")]
    [InlineData("word/footer2.xml", "Footer")]
    [InlineData("xl/worksheets/sheet3.xml", "Worksheet 3")]
    [InlineData("xl/sharedStrings.xml", "Cell text")]
    [InlineData("ppt/slides/slide7.xml", "Slide 7")]
    [InlineData("ppt/slides/_rels/slide7.xml.rels", "Links")]
    [InlineData("ppt/notesSlides/notesSlide1.xml", "Speaker notes")]
    [InlineData("word/media/image1.png", "Image")]
    [InlineData("ppt/theme/theme1.xml", "Theme")]
    [InlineData("xl/charts/chart1.xml", "Chart")]
    [InlineData("[Content_Types].xml", "Package content types")]
    [InlineData("docProps/core.xml", "Properties")]
    [InlineData("custom/unknown.bin", "Part")]
    public void Part_paths_are_explained_in_office_terms(string path, string expected) =>
        Assert.Equal(expected, Format.PartDescription(path));

    private sealed class CultureScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _previous = System.Globalization.CultureInfo.CurrentCulture;

        public CultureScope(string name) =>
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);

        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _previous;
    }
}
