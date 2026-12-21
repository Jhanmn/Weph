using Weph.Engine.Domain.Documents;

namespace Weph.Engine.Domain.Tracking;

/// <summary>A document the user asked Weph to keep an eye on.</summary>
public sealed record TrackedFile
{
    public TrackedFile(string path, DateTimeOffset addedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = System.IO.Path.GetFullPath(path);
        AddedAt = addedAt;
    }

    public string Path { get; }

    public DateTimeOffset AddedAt { get; }

    public string FileName => System.IO.Path.GetFileName(Path);

    public bool Matches(string path) => DocumentPath.AreSame(Path, path);
}
