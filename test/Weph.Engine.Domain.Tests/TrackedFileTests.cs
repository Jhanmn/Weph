using Weph.Engine.Domain.Tracking;

namespace Weph.Engine.Domain.Tests;

public sealed class TrackedFileTests
{
    private static readonly DateTimeOffset Added = new(2026, 5, 6, 7, 8, 9, TimeSpan.Zero);

    [Fact]
    public void Constructor_stores_the_full_path()
    {
        var file = new TrackedFile("relative/../doc.docx", Added);

        Assert.Equal(Path.GetFullPath("doc.docx"), file.Path);
        Assert.True(Path.IsPathRooted(file.Path));
        Assert.Equal(Added, file.AddedAt);
    }

    [Fact]
    public void FileName_is_the_last_path_segment()
    {
        var path = Path.Combine(Path.GetTempPath(), "folder", "book.xlsx");

        Assert.Equal("book.xlsx", new TrackedFile(path, Added).FileName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_paths_are_rejected(string? path)
    {
        Assert.ThrowsAny<ArgumentException>(() => new TrackedFile(path!, Added));
    }

    [Fact]
    public void Matches_compares_normalized_full_paths()
    {
        var path = Path.Combine(Path.GetTempPath(), "dir", "doc.docx");
        var file = new TrackedFile(path, Added);

        Assert.True(file.Matches(path));
        Assert.True(file.Matches(Path.Combine(Path.GetTempPath(), "dir", "..", "dir", "doc.docx")));
        Assert.False(file.Matches(Path.Combine(Path.GetTempPath(), "dir", "other.docx")));
    }

    [Fact]
    public void Matches_uses_the_platform_case_rule()
    {
        var path = Path.Combine(Path.GetTempPath(), "dir", "doc.docx");
        var file = new TrackedFile(path, Added);
        var upper = Path.Combine(Path.GetTempPath(), "DIR", "DOC.DOCX");

        var caseInsensitive = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

        Assert.Equal(caseInsensitive, file.Matches(upper));
        Assert.Equal(
            caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal,
            Weph.Engine.Domain.Documents.DocumentPath.Comparison);
    }

    [Fact]
    public void Records_with_the_same_values_are_equal()
    {
        Assert.Equal(new TrackedFile("a.docx", Added), new TrackedFile("a.docx", Added));
    }
}
