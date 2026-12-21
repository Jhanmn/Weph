using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Unity;
using Weph.Composition;
using Weph.Engine.Application.Documents;
using Weph.Engine.Infrastructure.Storage;
using Weph.Engine.TestSupport;
using Weph.ViewModels;
using Weph.Views;

namespace Weph.Tests;

public sealed class WindowRenderingTests
{
    [AvaloniaFact]
    public async Task Main_window_renders_tracked_files_and_checkpoints()
    {
        using var directory = new TempDirectory();
        using var container = CompositionRoot.Create(new WephStorageOptions(directory.File("appdata")));
        var documents = container.Resolve<IDocumentHistoryService>();

        var report = directory.File("Quarterly report.docx");
        File.WriteAllBytes(report, OfficeDocuments.AddWordImage(OfficeDocuments.Word("Draft"), OfficeDocuments.Png));
        await documents.CommitAsync(report, "First draft", TestContext.Current.CancellationToken);
        File.WriteAllBytes(report, OfficeDocuments.EditWord(File.ReadAllBytes(report), "Reviewed"));
        await documents.CommitAsync(report, "Incorporated review comments", TestContext.Current.CancellationToken);
        File.WriteAllBytes(report, OfficeDocuments.EditWord(File.ReadAllBytes(report), "Final"));

        var budget = directory.File("Budget 2027.xlsx");
        File.WriteAllBytes(budget, OfficeDocuments.Excel("100"));
        var deck = directory.File("Kickoff.pptx");
        File.WriteAllBytes(deck, OfficeDocuments.PowerPoint("Hello"));
        await documents.CommitAsync(deck, "Initial outline", TestContext.Current.CancellationToken);

        var window = container.Resolve<MainWindow>();
        var viewModel = (MainWindowViewModel)window.DataContext!;
        window.Show();
        await viewModel.TrackPathsAsync([budget, deck, report]);
        await viewModel.RefreshStatusesAsync();
        viewModel.SelectedFile = viewModel.Files.Single(f => f.FileName == "Quarterly report.docx");
        await WaitForAsync(() => viewModel.Checkpoints.Count == 2);
        viewModel.SelectedCheckpoint = viewModel.Checkpoints[0];
        viewModel.Notification = null;

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();

        Assert.NotNull(frame);
        Assert.Equal(3, viewModel.Files.Count);
        var output = Environment.GetEnvironmentVariable("WEPH_SCREENSHOT");
        if (!string.IsNullOrEmpty(output))
        {
            frame.Save(output, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        window.Close();
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }
}
