using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Packages;
using Weph.ViewModels;

namespace Weph.Tests.ViewModels;

public sealed class ItemViewModelTests
{
    [Fact]
    public void Tracked_file_derives_name_folder_and_kind_from_its_path()
    {
        var path = Path.Combine(Path.GetTempPath(), "Budget.xlsx");

        var file = new TrackedFileViewModel(path);

        Assert.Equal("Budget.xlsx", file.FileName);
        Assert.Equal(Path.GetDirectoryName(path), file.Folder);
        Assert.Equal(DocumentKind.Excel, file.Kind);
        Assert.Equal("X", file.KindGlyph);
        Assert.False(file.IsLoaded);
    }

    [Fact]
    public void Tracked_file_summary_follows_the_overview()
    {
        var file = new TrackedFileViewModel("/docs/a.docx");

        file.Apply(Summaries.Overview(file.Path, WorkingState.Modified, [Summaries.Checkpoint(), Summaries.Checkpoint()]));

        Assert.True(file.IsLoaded);
        Assert.Equal(2, file.CheckpointCount);
        Assert.Equal("2 checkpoints · Changed", file.Summary);
        Assert.True(file.IsModified);
        Assert.False(file.IsProblem);
    }

    [Theory]
    [InlineData(WorkingState.Untracked, 0, "No checkpoints", true, false)]
    [InlineData(WorkingState.Clean, 1, "1 checkpoint · Up to date", false, false)]
    [InlineData(WorkingState.Missing, 0, "File missing", false, true)]
    [InlineData(WorkingState.Unreadable, 0, "Unreadable", false, true)]
    public void Tracked_file_flags(WorkingState state, int count, string summary, bool modified, bool problem)
    {
        var file = new TrackedFileViewModel("/docs/a.pptx") { State = state, CheckpointCount = count };

        Assert.Equal(summary, file.Summary);
        Assert.Equal(modified, file.IsModified);
        Assert.Equal(problem, file.IsProblem);
    }

    [Fact]
    public void Tracked_file_raises_change_notifications_for_dependent_properties()
    {
        var file = new TrackedFileViewModel("/docs/a.docx");
        var changed = new List<string?>();
        file.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        file.State = WorkingState.Modified;

        Assert.Contains(nameof(TrackedFileViewModel.StateLabel), changed);
        Assert.Contains(nameof(TrackedFileViewModel.Summary), changed);
        Assert.Contains(nameof(TrackedFileViewModel.IsModified), changed);
    }

    [Fact]
    public void Checkpoint_uses_the_first_line_as_title()
    {
        var checkpoint = new CheckpointViewModel(Summaries.Checkpoint("Final draft\nwith appendix"), Summaries.Now, true, false);

        Assert.Equal("Final draft", checkpoint.Title);
        Assert.True(checkpoint.HasLongMessage);
        Assert.Equal("ada · 5 minutes ago", checkpoint.Byline);
        Assert.Equal(8, checkpoint.ShortId.Length);
        Assert.True(checkpoint.IsNewest);
        Assert.False(checkpoint.IsOldest);
    }

    [Fact]
    public void Checkpoint_change_summary_distinguishes_root_and_counts()
    {
        Assert.Equal("Initial checkpoint · 6 parts", new CheckpointViewModel(Summaries.Checkpoint(root: true), Summaries.Now, false, true).ChangeSummary);
        Assert.Equal("No content changes", new CheckpointViewModel(Summaries.Checkpoint(), Summaries.Now, false, false).ChangeSummary);
        Assert.Equal("1 part changed", new CheckpointViewModel(Summaries.Checkpoint(changes: Summaries.Modified()), Summaries.Now, false, false).ChangeSummary);
        Assert.Equal(
            "2 parts changed",
            new CheckpointViewModel(Summaries.Checkpoint(changes: [Summaries.Modified(), Summaries.Modified("word/styles.xml")]), Summaries.Now, false, false).ChangeSummary);
    }

    [Fact]
    public void Part_change_formats_size_by_kind()
    {
        Assert.Equal("+20 B", new PartChangeViewModel(new PartChange("a.xml", PartChangeKind.Modified, 100, 120)).SizeDelta);
        Assert.Equal("50 B", new PartChangeViewModel(new PartChange("a.xml", PartChangeKind.Added, 0, 50)).SizeDelta);
        Assert.Equal("70 B", new PartChangeViewModel(new PartChange("a.xml", PartChangeKind.Removed, 70, 0)).SizeDelta);

        var change = new PartChangeViewModel(new PartChange("word/media/image1.png", PartChangeKind.Added, 0, 1));
        Assert.True(change.IsAdded);
        Assert.Equal("Image", change.Description);
        Assert.Equal("Added", change.KindLabel);
    }
}
