using Unity;
using Weph.Engine.Application.Documents;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.TestSupport;

namespace Weph.Engine.Tests;

/// <summary>A fully wired engine working on a private temp directory.</summary>
public sealed class EngineFixture : IDisposable
{
    public EngineFixture()
    {
        Directory = new TempDirectory();
        Container = new UnityContainer();
        Container.AddExtension(new WephEngineExtension(new WephStorageOptions(Directory.File("appdata"))));
    }

    public TempDirectory Directory { get; }

    public IUnityContainer Container { get; }

    public IDocumentHistoryService Documents => Container.Resolve<IDocumentHistoryService>();

    public ITrackedFilesService Tracking => Container.Resolve<ITrackedFilesService>();

    public string CreateFile(string name, byte[] content)
    {
        var path = Directory.File(name);
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Dispose()
    {
        Container.Dispose();
        Directory.Dispose();
    }
}
