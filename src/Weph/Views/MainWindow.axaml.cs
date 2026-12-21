using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Weph.Services;
using Weph.ViewModels;

namespace Weph.Views;

public partial class MainWindow : Window
{
    private bool _initialized;

    public MainWindow()
    {
        InitializeComponent();
        ConfigureTitleBar();
    }

    public MainWindow(MainWindowViewModel viewModel, TopLevelProvider topLevel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(topLevel);
        DataContext = viewModel;
        topLevel.TopLevel = this;

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        Opened += OnOpened;
        Activated += OnActivated;
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && MaximizeIcon is not null)
        {
            var maximized = WindowState == WindowState.Maximized;
            MaximizeIcon.Data = (Geometry?)this.FindResource(maximized ? "IconRestoreWindow" : "IconMaximize");
            ToolTip.SetTip(MaximizeButton, maximized ? "Restore" : "Maximize");
        }
    }

    /// <summary>
    /// The header is the title bar. On Windows and Linux Weph draws its own caption buttons in the
    /// parchment style; macOS keeps its native traffic lights and the header leaves room for them.
    /// </summary>
    private void ConfigureTitleBar()
    {
        var useNativeCaptionButtons = OperatingSystem.IsMacOS();
        CaptionButtons.IsVisible = !useNativeCaptionButtons;
        MacCaptionSpacer.IsVisible = useNativeCaptionButtons;
        if (!useNativeCaptionButtons)
        {
            WindowDrawnDecorations.SetTitleBarDecorations(this, TitleBarDecorations.None);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.InitializeAsync();
            _initialized = true;
        }
    }

    // Documents are edited in Office; coming back to Weph re-checks whether they changed.
    private async void OnActivated(object? sender, EventArgs e)
    {
        if (_initialized && ViewModel is { IsBusy: false } viewModel)
        {
            await viewModel.RefreshStatusesAsync();
        }
    }

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is null || ViewModel is not { } viewModel)
        {
            return;
        }

        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        await viewModel.TrackPathsAsync(paths);
    }
}
