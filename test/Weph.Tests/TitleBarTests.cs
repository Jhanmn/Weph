using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Controls.Chrome;
using Unity;
using Weph.Composition;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.TestSupport;
using Weph.Views;

namespace Weph.Tests;

public sealed class TitleBarTests
{
    [AvaloniaFact]
    public void Header_is_the_window_title_bar()
    {
        using var directory = new TempDirectory();
        using var container = CompositionRoot.Create(new WephStorageOptions(directory.Path));
        var window = container.Resolve<MainWindow>();

        Assert.True(window.ExtendClientAreaToDecorationsHint);
        var titleBar = window.FindControl<Border>("TitleBar")!;
        Assert.Equal(WindowDecorationsElementRole.TitleBar, WindowDecorationProperties.GetElementRole(titleBar));
        Assert.Equal(!OperatingSystem.IsMacOS(), window.FindControl<StackPanel>("CaptionButtons")!.IsVisible);
        Assert.Equal(OperatingSystem.IsMacOS(), window.FindControl<Panel>("MacCaptionSpacer")!.IsVisible);
    }

    [AvaloniaFact]
    public void Maximize_button_switches_to_a_restore_glyph()
    {
        using var directory = new TempDirectory();
        using var container = CompositionRoot.Create(new WephStorageOptions(directory.Path));
        var window = container.Resolve<MainWindow>();
        window.Show();
        var icon = window.FindControl<Weph.Controls.LineIcon>("MaximizeIcon")!;
        var maximizeGlyph = icon.Data;

        window.WindowState = WindowState.Maximized;

        Assert.NotSame(maximizeGlyph, icon.Data);
        Assert.Equal("Restore", ToolTip.GetTip(window.FindControl<Button>("MaximizeButton")!));

        window.WindowState = WindowState.Normal;

        Assert.Same(maximizeGlyph, icon.Data);
        window.Close();
    }
}
