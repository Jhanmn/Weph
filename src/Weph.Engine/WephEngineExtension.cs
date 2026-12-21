using Unity;
using Unity.Extension;
using Unity.Injection;
using Unity.Lifetime;
using Weph.Engine.Application.Documents;
using Weph.Engine.Application.Ports;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Infrastructure.Embedding;
using Weph.Engine.Infrastructure.Packaging;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.Infrastructure.Platform;

namespace Weph.Engine;

/// <summary>
/// Registers the Weph engine in a Unity container: application services bound to their
/// infrastructure adapters. Usage: <c>container.AddExtension(new WephEngineExtension())</c>.
/// </summary>
public sealed class WephEngineExtension(WephStorageOptions storage) : UnityContainerExtension
{
    public WephEngineExtension()
        : this(WephStorageOptions.Default)
    {
    }

    protected override void Initialize()
    {
        Container.RegisterInstance(storage);

        // Infrastructure adapters (ports)
        Container.RegisterType<IFileSystem, PhysicalFileSystem>(new ContainerControlledLifetimeManager());
        Container.RegisterType<IClock, SystemClock>(new ContainerControlledLifetimeManager(), new InjectionConstructor());
        Container.RegisterType<IUserIdentity, EnvironmentUserIdentity>(new ContainerControlledLifetimeManager());
        Container.RegisterType<ITrackedFileRepository, JsonTrackedFileRepository>(new ContainerControlledLifetimeManager());
        Container.RegisterType<IPackageSnapshotter, ZipPackageSnapshotter>(new ContainerControlledLifetimeManager());
        Container.RegisterType<HistoryXmlSerializer>(new ContainerControlledLifetimeManager());
        Container.RegisterType<IHistoryEmbedder, OpenXmlHistoryEmbedder>(new ContainerControlledLifetimeManager());
        Container.RegisterType<IHistoryBackup, FileHistoryBackup>(new ContainerControlledLifetimeManager());
        Container.RegisterType<IOpenDocumentDetector, LockFileDetector>(new ContainerControlledLifetimeManager());

        // Application services (use cases)
        Container.RegisterType<IDocumentHistoryService, DocumentHistoryService>(new ContainerControlledLifetimeManager());
        Container.RegisterType<ITrackedFilesService, TrackedFilesService>(new ContainerControlledLifetimeManager());
    }
}
