using Avalonia;

namespace Weph;

internal static class Program
{
    // Don't use any Avalonia, third-party APIs or any SynchronizationContext-reliant code before
    // AppMain is called: things aren't initialized yet and stuff might break.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Avalonia configuration, don't remove; also used by visual designer.
    // X11 client-side decorations are marked experimental in Avalonia 12. Without them KWin/Mutter
    // draw their own title bar on top of Weph's; with them the app's header is the title bar.
#pragma warning disable AVALONIA_X11_CSD
    private static readonly X11PlatformOptions X11Options = new() { EnableDrawnDecorations = true };
#pragma warning restore AVALONIA_X11_CSD

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(X11Options)
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
