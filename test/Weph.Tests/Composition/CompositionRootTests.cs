using Avalonia.Headless.XUnit;
using Unity;
using Weph.Composition;
using Weph.Engine.Application.Documents;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.TestSupport;
using Weph.Services;
using Weph.ViewModels;
using Weph.Views;

namespace Weph.Tests.Composition;

public sealed class CompositionRootTests
{
    [Fact]
    public void Container_resolves_the_view_model_graph()
    {
        using var directory = new TempDirectory();
        using var container = CompositionRoot.Create(new WephStorageOptions(directory.Path));

        Assert.NotNull(container.Resolve<MainWindowViewModel>());
        Assert.IsType<AvaloniaFileDialogService>(container.Resolve<IFileDialogService>());
        Assert.IsType<AvaloniaLauncherService>(container.Resolve<ILauncherService>());
        Assert.IsType<DocumentHistoryService>(container.Resolve<IDocumentHistoryService>());
        Assert.IsType<TrackedFilesService>(container.Resolve<ITrackedFilesService>());
        Assert.Same(TimeProvider.System, container.Resolve<TimeProvider>());
    }

    [Fact]
    public void Shared_services_are_singletons()
    {
        using var directory = new TempDirectory();
        using var container = CompositionRoot.Create(new WephStorageOptions(directory.Path));

        Assert.Same(container.Resolve<MainWindowViewModel>(), container.Resolve<MainWindowViewModel>());
        Assert.Same(container.Resolve<TopLevelProvider>(), container.Resolve<TopLevelProvider>());
        Assert.Same(container.Resolve<IDocumentHistoryService>(), container.Resolve<IDocumentHistoryService>());
    }

    [AvaloniaFact]
    public void Resolving_the_window_binds_it_to_the_view_model_and_platform_services()
    {
        using var directory = new TempDirectory();
        using var container = CompositionRoot.Create(new WephStorageOptions(directory.Path));

        var window = container.Resolve<MainWindow>();

        Assert.Same(container.Resolve<MainWindowViewModel>(), window.DataContext);
        Assert.Same(window, container.Resolve<TopLevelProvider>().TopLevel);
    }

    [Fact]
    public void TopLevelProvider_requires_a_window()
    {
        Assert.Throws<InvalidOperationException>(() => new TopLevelProvider().Require());
    }
}
