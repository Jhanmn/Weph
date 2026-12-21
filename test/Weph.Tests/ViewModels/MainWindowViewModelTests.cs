using Weph.Engine.Application.Documents;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Tracking;
using Weph.Services;
using Weph.ViewModels;

namespace Weph.Tests.ViewModels;

public sealed class MainWindowViewModelTests
{
    private const string Report = "/docs/report.docx";
    private const string Budget = "/docs/budget.xlsx";

    private readonly ITrackedFilesService _tracking = Substitute.For<ITrackedFilesService>();
    private readonly IDocumentHistoryService _documents = Substitute.For<IDocumentHistoryService>();
    private readonly IFileDialogService _dialogs = Substitute.For<IFileDialogService>();
    private readonly ILauncherService _launcher = Substitute.For<ILauncherService>();
    private readonly MainWindowViewModel _viewModel;

    public MainWindowViewModelTests()
    {
        _viewModel = new MainWindowViewModel(_tracking, _documents, _dialogs, _launcher, new FixedTimeProvider(Summaries.Now));
        _documents.GetOverviewAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Summaries.Overview(call.Arg<string>(), WorkingState.Untracked));
    }

    [Fact]
    public async Task Initialize_loads_tracked_files_and_selects_the_first()
    {
        Track(Budget, Report);
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));

        await _viewModel.InitializeAsync();
        await LoadedAsync();

        Assert.Equal([Budget, Report], _viewModel.Files.Select(f => f.Path));
        Assert.True(_viewModel.HasFiles);
        Assert.Equal(Budget, _viewModel.SelectedFile?.Path);
        Assert.All(_viewModel.Files, f => Assert.True(f.IsLoaded));
        Assert.Equal(1, _viewModel.Files[1].CheckpointCount);
    }

    [Fact]
    public async Task Selecting_a_file_shows_its_checkpoints_newest_first_and_pending_changes()
    {
        var newest = Summaries.Checkpoint("v2", isHead: true);
        var oldest = Summaries.Checkpoint("v1", root: true);
        Overview(Report, WorkingState.Modified, [newest, oldest], [Summaries.Modified()]);
        await SelectAsync(Report);

        Assert.Equal(["v2", "v1"], _viewModel.Checkpoints.Select(c => c.Message));
        Assert.True(_viewModel.Checkpoints[0].IsNewest);
        Assert.True(_viewModel.Checkpoints[1].IsOldest);
        Assert.True(_viewModel.HasPendingChanges);
        Assert.Equal("1 part changed since the current checkpoint.", _viewModel.PendingSummary);
        Assert.True(_viewModel.CanCommitState);
        Assert.Equal("Changed", _viewModel.StateLabel);
        Assert.Equal("Word document", _viewModel.KindName);
        Assert.Equal("2 checkpoints", _viewModel.CheckpointCountLabel);
    }

    [Fact]
    public async Task Commit_needs_a_message_and_changes()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await SelectAsync(Report);

        _viewModel.CommitMessage = "Something";
        Assert.False(_viewModel.CommitCommand.CanExecute(null));

        Overview(Report, WorkingState.Modified, [Summaries.Checkpoint("v1", isHead: true)], [Summaries.Modified()]);
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.True(_viewModel.CommitCommand.CanExecute(null));

        _viewModel.CommitMessage = "   ";
        Assert.False(_viewModel.CommitCommand.CanExecute(null));
    }

    [Fact]
    public async Task Commit_saves_a_checkpoint_clears_the_message_and_selects_it()
    {
        Overview(Report, WorkingState.Untracked);
        await SelectAsync(Report);
        var created = Summaries.Checkpoint("First draft", isHead: true, root: true);
        _documents.CommitAsync(Report, "First draft", Arg.Any<CancellationToken>()).Returns(created);
        Overview(Report, WorkingState.Clean, created);

        _viewModel.CommitMessage = "  First draft ";
        await _viewModel.CommitCommand.ExecuteAsync(null);

        await _documents.Received(1).CommitAsync(Report, "First draft", Arg.Any<CancellationToken>());
        Assert.Equal(string.Empty, _viewModel.CommitMessage);
        Assert.Equal(created.Id, _viewModel.SelectedCheckpoint?.Id);
        Assert.False(_viewModel.Notification?.IsError);
        Assert.False(_viewModel.IsBusy);
        Assert.Equal(WorkingState.Clean, _viewModel.SelectedFile?.State);
    }

    [Fact]
    public async Task Engine_errors_become_error_notifications()
    {
        Overview(Report, WorkingState.Modified, [Summaries.Checkpoint(isHead: true)], [Summaries.Modified()]);
        await SelectAsync(Report);
        _documents.CommitAsync(Report, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<CheckpointSummary>(_ => throw new DocumentLockedException(Report, new IOException()));

        _viewModel.CommitMessage = "x";
        await _viewModel.CommitCommand.ExecuteAsync(null);

        Assert.True(_viewModel.Notification?.IsError);
        Assert.Contains("locked", _viewModel.Notification!.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("x", _viewModel.CommitMessage);
        Assert.False(_viewModel.IsBusy);
    }

    [Fact]
    public async Task Tracking_files_inserts_them_sorted_and_selects_the_last()
    {
        _tracking.TrackAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new TrackedFile(call.Arg<string>(), Summaries.Now));

        await _viewModel.TrackPathsAsync([Report, Budget]);
        await LoadedAsync();

        Assert.Equal(["budget.xlsx", "report.docx"], _viewModel.Files.Select(f => f.FileName));
        Assert.Equal(Path.GetFullPath(Budget), _viewModel.SelectedFile?.Path);
    }

    [Fact]
    public async Task Tracking_reports_files_that_could_not_be_added()
    {
        _tracking.TrackAsync("/docs/notes.txt", Arg.Any<CancellationToken>())
            .Returns<TrackedFile>(_ => throw new UnsupportedDocumentException("/docs/notes.txt"));

        await _viewModel.TrackPathsAsync(["/docs/notes.txt"]);

        Assert.Empty(_viewModel.Files);
        Assert.True(_viewModel.Notification?.IsError);
        Assert.Contains("notes.txt", _viewModel.Notification!.Message);
    }

    [Fact]
    public async Task Adding_files_uses_the_picker_and_ignores_cancel()
    {
        _dialogs.PickDocumentsAsync().Returns([]);

        await _viewModel.AddFilesCommand.ExecuteAsync(null);

        await _tracking.DidNotReceiveWithAnyArgs().TrackAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Untracking_removes_the_file_and_selects_a_neighbour()
    {
        Track(Budget, Report);
        await _viewModel.InitializeAsync();
        await LoadedAsync();
        var budget = _viewModel.Files[0];

        await _viewModel.UntrackCommand.ExecuteAsync(budget);
        await LoadedAsync();

        await _tracking.Received(1).UntrackAsync(Budget, Arg.Any<CancellationToken>());
        Assert.Equal([Report], _viewModel.Files.Select(f => f.Path));
        Assert.Equal(Report, _viewModel.SelectedFile?.Path);
    }

    [Fact]
    public async Task Restore_waits_for_confirmation()
    {
        var old = Summaries.Checkpoint("v1", root: true);
        var head = Summaries.Checkpoint("v2", isHead: true, parent: old.Id);
        Overview(Report, WorkingState.Clean, head, old);
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[1];
        _documents.RestoreAsync(Report, old.Id, Arg.Any<CancellationToken>()).Returns(new RestoreResult(old with { IsHead = true }, null));

        _viewModel.RequestRestoreCommand.Execute(null);

        Assert.True(_viewModel.IsConfirming);
        Assert.Equal("Restore", _viewModel.ConfirmationAction);
        await _documents.DidNotReceiveWithAnyArgs().RestoreAsync(default!, default, TestContext.Current.CancellationToken);

        await _viewModel.ConfirmCommand.ExecuteAsync(null);

        await _documents.Received(1).RestoreAsync(Report, old.Id, Arg.Any<CancellationToken>());
        Assert.False(_viewModel.IsConfirming);
        Assert.False(_viewModel.Notification?.IsError);
    }

    [Fact]
    public async Task Restore_mentions_the_safety_checkpoint()
    {
        var old = Summaries.Checkpoint("v1", root: true);
        Overview(Report, WorkingState.Modified, [Summaries.Checkpoint("v2", isHead: true), old], [Summaries.Modified()]);
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[1];
        _documents.RestoreAsync(Report, old.Id, Arg.Any<CancellationToken>())
            .Returns(new RestoreResult(old, Summaries.Checkpoint("safety")));

        _viewModel.RequestRestoreCommand.Execute(null);
        Assert.Contains("uncommitted edits are saved", _viewModel.ConfirmationText);
        await _viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.Contains("previous edits were saved", _viewModel.Notification!.Message);
    }

    [Fact]
    public async Task A_document_open_in_another_app_shows_a_warning()
    {
        var head = Summaries.Checkpoint("v1", isHead: true);
        _documents.GetOverviewAsync(Report, Arg.Any<CancellationToken>())
            .Returns(Summaries.Overview(Report, WorkingState.Clean, [head]) with { OpenIn = "WPS Office" });
        await SelectAsync(Report);

        Assert.True(_viewModel.IsOpenElsewhere);
        Assert.Contains("open in WPS Office", _viewModel.OpenElsewhereText);

        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[0];
        _viewModel.RequestRestoreCommand.Execute(null);
        Assert.Contains("Close it in WPS Office first", _viewModel.ConfirmationText);
    }

    [Fact]
    public async Task A_closed_document_shows_no_warnings()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await SelectAsync(Report);

        Assert.False(_viewModel.IsOpenElsewhere);
        Assert.Empty(_viewModel.OpenElsewhereText);
        Assert.False(_viewModel.HasRecoveredCheckpoints);
        Assert.Empty(_viewModel.RecoveredText);
    }

    [Theory]
    [InlineData(1, "1 checkpoint was missing")]
    [InlineData(3, "3 checkpoints were missing")]
    public async Task Recovered_checkpoints_are_explained(int count, string expected)
    {
        _documents.GetOverviewAsync(Report, Arg.Any<CancellationToken>())
            .Returns(Summaries.Overview(Report, WorkingState.Modified, [Summaries.Checkpoint("v1", isHead: true)]) with { RecoveredCheckpointCount = count });
        await SelectAsync(Report);

        Assert.True(_viewModel.HasRecoveredCheckpoints);
        Assert.StartsWith(expected, _viewModel.RecoveredText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stale_backup_is_reported_after_a_successful_commit()
    {
        Overview(Report, WorkingState.Modified, [Summaries.Checkpoint("v1", isHead: true)], [Summaries.Modified()]);
        await SelectAsync(Report);
        Assert.False(_viewModel.HasBackupError);
        Assert.Empty(_viewModel.BackupErrorText);

        var saved = Summaries.Checkpoint("v2", isHead: true);
        _documents.CommitAsync(Report, "v2", Arg.Any<CancellationToken>()).Returns(saved);
        _documents.GetOverviewAsync(Report, Arg.Any<CancellationToken>())
            .Returns(Summaries.Overview(Report, WorkingState.Clean, [saved]) with { BackupError = "disk full" });
        _viewModel.CommitMessage = "v2";
        await _viewModel.CommitCommand.ExecuteAsync(null);

        Assert.Empty(_viewModel.CommitMessage);
        Assert.False(_viewModel.Notification?.IsError);
        Assert.True(_viewModel.HasBackupError);
        Assert.Contains("disk full", _viewModel.BackupErrorText);
    }

    [Fact]
    public async Task Refreshing_picks_up_that_the_document_was_opened_elsewhere()
    {
        Track(Report);
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await _viewModel.InitializeAsync();
        await LoadedAsync();
        Assert.False(_viewModel.IsOpenElsewhere);

        _documents.GetOverviewAsync(Report, Arg.Any<CancellationToken>())
            .Returns(Summaries.Overview(Report, WorkingState.Clean, [Summaries.Checkpoint("v1", isHead: true)]) with { OpenIn = "LibreOffice" });
        await _viewModel.RefreshStatusesAsync();
        await WaitUntilAsync(() => _viewModel.IsOpenElsewhere);

        Assert.Contains("LibreOffice", _viewModel.OpenElsewhereText);
    }

    [Fact]
    public async Task Cancelling_a_confirmation_does_nothing()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[0];

        _viewModel.RequestRestoreCommand.Execute(null);
        _viewModel.CancelConfirmationCommand.Execute(null);

        Assert.False(_viewModel.IsConfirming);
        Assert.False(_viewModel.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Changing_the_selection_drops_a_pending_confirmation()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v2", isHead: true), Summaries.Checkpoint("v1", root: true));
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[1];
        _viewModel.RequestDeleteCommand.Execute(null);

        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[0];

        Assert.False(_viewModel.IsConfirming);
    }

    [Fact]
    public async Task The_current_checkpoint_cannot_be_deleted()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v2", isHead: true), Summaries.Checkpoint("v1", root: true));
        await SelectAsync(Report);

        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[0];
        Assert.False(_viewModel.RequestDeleteCommand.CanExecute(null));

        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[1];
        Assert.True(_viewModel.RequestDeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Delete_removes_the_checkpoint_after_confirmation()
    {
        var old = Summaries.Checkpoint("v1", root: true);
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v2", isHead: true), old);
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[1];

        _viewModel.RequestDeleteCommand.Execute(null);
        Assert.Equal("Delete", _viewModel.ConfirmationAction);
        await _viewModel.ConfirmCommand.ExecuteAsync(null);

        await _documents.Received(1).DeleteAsync(Report, old.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Export_asks_for_a_destination_and_writes_the_copy()
    {
        var head = Summaries.Checkpoint("v1", isHead: true);
        Overview(Report, WorkingState.Clean, head);
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[0];
        _dialogs.PickSaveLocationAsync(Arg.Any<string>(), ".docx").Returns("/out/copy.docx");

        await _viewModel.ExportCommand.ExecuteAsync(null);

        await _dialogs.Received(1).PickSaveLocationAsync($"report ({head.Id.Short}).docx", ".docx");
        await _documents.Received(1).ExportAsync(Report, head.Id, "/out/copy.docx", Arg.Any<CancellationToken>());
        Assert.Contains("copy.docx", _viewModel.Notification!.Message);
    }

    [Fact]
    public async Task Export_does_nothing_when_the_dialog_is_cancelled()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await SelectAsync(Report);
        _viewModel.SelectedCheckpoint = _viewModel.Checkpoints[0];
        _dialogs.PickSaveLocationAsync(Arg.Any<string>(), Arg.Any<string>()).Returns((string?)null);

        await _viewModel.ExportCommand.ExecuteAsync(null);

        await _documents.DidNotReceiveWithAnyArgs().ExportAsync(default!, default, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Opening_a_file_that_fails_is_reported()
    {
        await SelectAsync(Report);
        _launcher.OpenFileAsync(Report).Returns(false);

        await _viewModel.OpenFileCommand.ExecuteAsync(null);

        Assert.True(_viewModel.Notification?.IsError);
    }

    [Fact]
    public async Task Show_folder_delegates_to_the_launcher()
    {
        await SelectAsync(Report);
        _launcher.OpenFolderAsync(Report).Returns(true);

        await _viewModel.OpenFolderCommand.ExecuteAsync(null);

        await _launcher.Received(1).OpenFolderAsync(Report);
        Assert.Null(_viewModel.Notification);
    }

    [Fact]
    public async Task Notifications_can_be_dismissed()
    {
        _tracking.TrackAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns<TrackedFile>(_ => throw new WephException("nope"));
        await _viewModel.TrackPathsAsync(["/docs/a.txt"]);
        Assert.True(_viewModel.HasNotification);

        _viewModel.DismissNotificationCommand.Execute(null);

        Assert.False(_viewModel.HasNotification);
    }

    [Fact]
    public async Task Refreshing_statuses_reloads_the_selection_when_its_state_changed()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await SelectAsync(Report);

        Overview(Report, WorkingState.Modified, [Summaries.Checkpoint("v1", isHead: true)], [Summaries.Modified()]);
        await _viewModel.RefreshStatusesAsync();
        await WaitUntilAsync(() => _viewModel.Overview?.State == WorkingState.Modified);

        Assert.True(_viewModel.HasPendingChanges);
        Assert.Equal(WorkingState.Modified, _viewModel.SelectedFile?.State);
    }

    [Fact]
    public async Task Clearing_the_selection_clears_the_details()
    {
        Overview(Report, WorkingState.Clean, Summaries.Checkpoint("v1", isHead: true));
        await SelectAsync(Report);

        _viewModel.SelectedFile = null;
        await WaitUntilAsync(() => _viewModel.Overview is null);

        Assert.Empty(_viewModel.Checkpoints);
        Assert.False(_viewModel.HasSelectedCheckpoint);
    }

    private void Track(params string[] paths) =>
        _tracking.GetAllAsync(Arg.Any<CancellationToken>()).Returns([.. paths.Select(p => new TrackedFile(p, Summaries.Now))]);

    private void Overview(string path, WorkingState state, params CheckpointSummary[] checkpoints) =>
        Overview(path, state, checkpoints, []);

    private void Overview(string path, WorkingState state, CheckpointSummary[] checkpoints, Engine.Domain.Packages.PartChange[] pending) =>
        _documents.GetOverviewAsync(path, Arg.Any<CancellationToken>()).Returns(Summaries.Overview(path, state, checkpoints, pending));

    private async Task SelectAsync(string path)
    {
        var file = _viewModel.Files.FirstOrDefault(f => f.Path == path);
        if (file is null)
        {
            file = new TrackedFileViewModel(path);
            _viewModel.Files.Add(file);
        }

        _viewModel.SelectedFile = file;
        await WaitUntilAsync(() => _viewModel.Overview?.Path == path);
    }

    private Task LoadedAsync() => WaitUntilAsync(() => _viewModel.SelectedFile is null || _viewModel.Overview?.Path == _viewModel.SelectedFile.Path);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), "Timed out waiting for the view model.");
    }
}
