using Weph.Engine.Domain.Packages;
using Weph.Formatting;

namespace Weph.ViewModels;

public sealed class PartChangeViewModel(PartChange change)
{
    public string Path => change.Path;

    public PartChangeKind Kind => change.Kind;

    public string KindLabel => Format.Change(change.Kind);

    public string Description => Format.PartDescription(change.Path);

    public string SizeDelta => change.Kind switch
    {
        PartChangeKind.Added => Format.Bytes(change.NewLength),
        PartChangeKind.Removed => Format.Bytes(change.OldLength),
        _ => Format.SignedBytes(change.SizeDelta),
    };

    public bool IsAdded => change.Kind == PartChangeKind.Added;

    public bool IsRemoved => change.Kind == PartChangeKind.Removed;

    public bool IsModified => change.Kind == PartChangeKind.Modified;
}
