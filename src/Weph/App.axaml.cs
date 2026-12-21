using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Unity;
using Weph.Composition;
using Weph.Views;

namespace Weph;

public partial class App : Avalonia.Application
{
    private IUnityContainer? _container;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _container = CompositionRoot.Create();
            desktop.MainWindow = _container.Resolve<MainWindow>();
            desktop.Exit += (_, _) => _container.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
