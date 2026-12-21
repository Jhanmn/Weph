namespace Weph.Engine.Domain.Packages;

public enum PartChangeKind
{
    Added,
    Removed,
    Modified,
}

public sealed record PartChange(string Path, PartChangeKind Kind, long OldLength, long NewLength)
{
    public long SizeDelta => NewLength - OldLength;
}
