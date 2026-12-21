using CommunityToolkit.Mvvm.ComponentModel;
using Weph.Engine.Application.Documents;
using Weph.Engine.Domain.Documents;
using Weph.Formatting;

namespace Weph.ViewModels;

/// <summary>One row in the left column.</summary>
public sealed partial class TrackedFileViewModel : ObservableObject
{
    public TrackedFileViewModel(string path)
    {
        Path = path;
        Kind = DocumentKinds.FromPath(path);
    }

    public string Path { get; }

    public DocumentKind Kind { get; }

    public string FileName => System.IO.Path.GetFileName(Path);

    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;

    public string KindGlyph => Format.KindGlyph(Kind);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLabel), nameof(IsModified), nameof(IsProblem), nameof(Summary))]
    public partial WorkingState State { get; set; } = WorkingState.Untracked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial int CheckpointCount { get; set; }

    [ObservableProperty]
    public partial bool IsLoaded { get; set; }

    public string StateLabel => Format.State(State);

    public bool IsModified => State is WorkingState.Modified or WorkingState.Untracked;

    public bool IsProblem => State is WorkingState.Missing or WorkingState.Unreadable;

    public string Summary => CheckpointCount switch
    {
        0 => StateLabel,
        1 => $"1 checkpoint · {StateLabel}",
        _ => $"{CheckpointCount} checkpoints · {StateLabel}",
    };

    public void Apply(DocumentOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);
        State = overview.State;
        CheckpointCount = overview.Checkpoints.Count;
        IsLoaded = true;
    }
}
