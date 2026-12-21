using Unity;
using Unity.Injection;
using Unity.Lifetime;
using Weph.Engine;
using Weph.Engine.Infrastructure.Storage;
using Weph.Services;
using Weph.ViewModels;
using Weph.Views;

namespace Weph.Composition;

/// <summary>The one place where the object graph is assembled (Unity).</summary>
public static class CompositionRoot
{
    public static IUnityContainer Create(WephStorageOptions? storage = null)
    {
        var container = new UnityContainer();
        container.AddExtension(new WephEngineExtension(storage ?? WephStorageOptions.Default));
        RegisterUi(container);
        return container;
    }

    internal static void RegisterUi(IUnityContainer container)
    {
        container.RegisterInstance(TimeProvider.System);
        container.RegisterType<TopLevelProvider>(new ContainerControlledLifetimeManager());
        container.RegisterType<IFileDialogService, AvaloniaFileDialogService>(new ContainerControlledLifetimeManager());
        container.RegisterType<ILauncherService, AvaloniaLauncherService>(new ContainerControlledLifetimeManager());
        container.RegisterType<MainWindowViewModel>(new ContainerControlledLifetimeManager());
        container.RegisterType<MainWindow>(
            new TransientLifetimeManager(),
            new InjectionConstructor(typeof(MainWindowViewModel), typeof(TopLevelProvider)));
    }
}
