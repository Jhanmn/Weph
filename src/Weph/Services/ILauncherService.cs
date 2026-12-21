namespace Weph.Services;

/// <summary>Opens files and folders with the operating system's default handler.</summary>
public interface ILauncherService
{
    Task<bool> OpenFileAsync(string path);

    Task<bool> OpenFolderAsync(string path);
}
