using Avalonia;
using Avalonia.Headless;
using Weph.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Weph.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}

/// <summary>The real application styles, without the desktop lifetime wiring.</summary>
public sealed class TestApp : App
{
    public override void OnFrameworkInitializationCompleted()
    {
    }
}
