namespace Weph.Engine.Infrastructure.Storage;

/// <summary>Where Weph keeps its own (non-document) data.</summary>
public sealed record WephStorageOptions(string DataDirectory)
{
    public static WephStorageOptions Default { get; } = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "Weph"));

    public string TrackedFilesPath => Path.Combine(DataDirectory, "tracked-files.json");
}
