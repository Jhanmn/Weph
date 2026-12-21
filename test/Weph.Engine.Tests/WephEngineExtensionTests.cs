using Unity;
using Weph.Engine.Application.Documents;
using Weph.Engine.Application.Ports;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Infrastructure.Embedding;
using Weph.Engine.Infrastructure.Packaging;
using Weph.Engine.Infrastructure.Platform;
using Weph.Engine.Infrastructure.Storage;

namespace Weph.Engine.Tests;

public sealed class WephEngineExtensionTests : IDisposable
{
    private readonly EngineFixture _engine = new();

    public void Dispose() => _engine.Dispose();

    [Theory]
    [InlineData(typeof(IFileSystem), typeof(PhysicalFileSystem))]
    [InlineData(typeof(IClock), typeof(SystemClock))]
    [InlineData(typeof(IUserIdentity), typeof(EnvironmentUserIdentity))]
    [InlineData(typeof(ITrackedFileRepository), typeof(JsonTrackedFileRepository))]
    [InlineData(typeof(IPackageSnapshotter), typeof(ZipPackageSnapshotter))]
    [InlineData(typeof(IHistoryEmbedder), typeof(OpenXmlHistoryEmbedder))]
    [InlineData(typeof(IHistoryBackup), typeof(FileHistoryBackup))]
    [InlineData(typeof(IOpenDocumentDetector), typeof(LockFileDetector))]
    [InlineData(typeof(IDocumentHistoryService), typeof(DocumentHistoryService))]
    [InlineData(typeof(ITrackedFilesService), typeof(TrackedFilesService))]
    public void Ports_and_services_are_bound_to_their_implementations(Type contract, Type implementation)
    {
        var resolved = _engine.Container.Resolve(contract);

        Assert.IsType(implementation, resolved);
        Assert.Same(resolved, _engine.Container.Resolve(contract));
    }

    [Fact]
    public void Storage_options_are_the_ones_passed_in()
    {
        var options = _engine.Container.Resolve<WephStorageOptions>();

        Assert.Equal(_engine.Directory.File("appdata"), options.DataDirectory);
    }

    [Fact]
    public void Default_extension_uses_the_application_data_folder()
    {
        using var container = new UnityContainer();
        container.AddExtension(new WephEngineExtension());

        Assert.Equal(WephStorageOptions.Default, container.Resolve<WephStorageOptions>());
        Assert.EndsWith("Weph", WephStorageOptions.Default.DataDirectory, StringComparison.Ordinal);
    }
}
