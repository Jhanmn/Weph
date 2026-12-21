using Avalonia.Platform.Storage;

namespace Weph.Services;

public sealed class AvaloniaLauncherService(TopLevelProvider topLevel) : ILauncherService
{
    public Task<bool> OpenFileAsync(string path) =>
        topLevel.Require().Launcher.LaunchFileInfoAsync(new FileInfo(path));

    public Task<bool> OpenFolderAsync(string path)
    {
        var directory = Path.GetDirectoryName(path);
        return directory is null
            ? Task.FromResult(false)
            : topLevel.Require().Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(directory));
    }
}
