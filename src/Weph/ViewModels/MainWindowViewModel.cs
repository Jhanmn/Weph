using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Weph.Engine.Application.Documents;
using Weph.Engine.Application.Tracking;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Formatting;
using Weph.Services;

namespace Weph.ViewModels;

/// <summary>
/// Drives the three-column window: tracked files (left), checkpoints of the selected file (center),
/// details of the selection (right).
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly ITrackedFilesService _tracking;
    private readonly IDocumentHistoryService _documents;
    private readonly IFileDialogService _dialogs;
    private readonly ILauncherService _launcher;
    private readonly TimeProvider _time;
    private int _loadGeneration;

    public MainWindowViewModel(
        ITrackedFilesService tracking,
        IDocumentHistoryService documents,
        IFileDialogService dialogs,
        ILauncherService launcher,
        TimeProvider time)
    {
        _tracking = tracking;
        _documents = documents;
        _dialogs = dialogs;
        _launcher = launcher;
        _time = time;
    }

    public ObservableCollection<TrackedFileViewModel> Files { get; } = [];

    public ObservableCollection<CheckpointViewModel> Checkpoints { get; } = [];

    public ObservableCollection<PartChangeViewModel> PendingChanges { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFile))]
    [NotifyCanExecuteChangedFor(nameof(UntrackCommand), nameof(OpenFileCommand), nameof(OpenFolderCommand))]
    public partial TrackedFileViewModel? SelectedFile { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedCheckpoint), nameof(CanDeleteSelected))]
    [NotifyCanExecuteChangedFor(nameof(RequestRestoreCommand), nameof(RequestDeleteCommand), nameof(ExportCommand))]
    public partial CheckpointViewModel? SelectedCheckpoint { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(HasOverview), nameof(StateLabel), nameof(KindName), nameof(FileSize), nameof(LastModified),
        nameof(HistorySize), nameof(StoredContent), nameof(CheckpointCountLabel), nameof(CanCommitState),
        nameof(HasPendingChanges), nameof(PendingSummary), nameof(HasNoCheckpoints), nameof(OverviewError),
        nameof(IsModified), nameof(IsClean), nameof(IsProblem),
        nameof(IsOpenElsewhere), nameof(OpenElsewhereText), nameof(HasRecoveredCheckpoints), nameof(RecoveredText),
        nameof(HasBackupError), nameof(BackupErrorText),
        nameof(ConfirmationText))]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    public partial DocumentOverview? Overview { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    public partial string CommitMessage { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(
        nameof(CommitCommand), nameof(RequestRestoreCommand), nameof(RequestDeleteCommand),
        nameof(ConfirmCommand), nameof(ExportCommand), nameof(AddFilesCommand), nameof(UntrackCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotification))]
    public partial Notification? Notification { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming), nameof(ConfirmationTitle), nameof(ConfirmationText), nameof(ConfirmationAction))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial ConfirmationKind PendingConfirmation { get; set; }

    public bool HasFiles => Files.Count > 0;

    public bool HasSelectedFile => SelectedFile is not null;

    public bool HasSelectedCheckpoint => SelectedCheckpoint is not null;

    public bool HasOverview => Overview is not null;

    public bool HasNotification => Notification is not null;

    public bool HasNoCheckpoints => Overview is { Checkpoints.Count: 0 };

    public bool HasPendingChanges => PendingChanges.Count > 0;

    public bool IsModified => Overview?.State is WorkingState.Modified or WorkingState.Untracked;

    public bool IsClean => Overview?.State == WorkingState.Clean;

    public bool IsProblem => Overview?.State is WorkingState.Missing or WorkingState.Unreadable;

    public bool CanCommitState => Overview?.CanCommit == true;

    public bool IsOpenElsewhere => Overview?.OpenIn is not null;

    public string OpenElsewhereText => Overview?.OpenIn is { } editor
        ? $"This file is open in {editor}. Saving there writes {editor}'s copy over the file and drops what Weph changed since it was opened. Save and close it in {editor} before you commit or restore."
        : string.Empty;

    public bool HasBackupError => Overview?.BackupError is not null;

    public string BackupErrorText => Overview?.BackupError is { } error
        ? $"Weph could not update its backup of this history ({error}). Your checkpoints are safe inside the file, but they cannot be recovered if another app saves over it. Weph tries again on every refresh."
        : string.Empty;

    public bool HasRecoveredCheckpoints => Overview?.RecoveredCheckpointCount > 0;

    public string RecoveredText => Overview?.RecoveredCheckpointCount switch
    {
        null or 0 => string.Empty,
        1 => "1 checkpoint was missing from the file — another app saved over Weph's history. Weph recovered it from its backup; the next commit writes it back into the file.",
        var n => $"{n} checkpoints were missing from the file — another app saved over Weph's history. Weph recovered them from its backup; the next commit writes them back into the file.",
    };

    public bool CanDeleteSelected => SelectedCheckpoint is { IsHead: false };

    public bool IsConfirming => PendingConfirmation != ConfirmationKind.None;

    public string StateLabel => Overview is null ? string.Empty : Format.State(Overview.State);

    public string KindName => Overview is null ? string.Empty : Format.KindName(Overview.Kind);

    public string FileSize => Overview is null ? string.Empty : Format.Bytes(Overview.FileLength);

    public string LastModified => Overview?.LastModified is { } time ? Format.Timestamp(time) : "—";

    public string HistorySize => Overview is null ? string.Empty : Format.Bytes(Overview.EmbeddedHistoryLength);

    public string StoredContent => Overview is null
        ? string.Empty
        : $"{Overview.StoredBlobCount} parts · {Format.Bytes(Overview.StoredContentLength)}";

    public string CheckpointCountLabel => Overview?.Checkpoints.Count switch
    {
        null => string.Empty,
        1 => "1 checkpoint",
        var n => $"{n} checkpoints",
    };

    public string? OverviewError => Overview?.ErrorMessage;

    public string PendingSummary => Overview?.State switch
    {
        WorkingState.Untracked => "Not checkpointed yet — commit to start its history.",
        WorkingState.Modified when PendingChanges.Count == 1 => "1 part changed since the current checkpoint.",
        WorkingState.Modified => $"{PendingChanges.Count} parts changed since the current checkpoint.",
        _ => string.Empty,
    };

    public string ConfirmationTitle => PendingConfirmation switch
    {
        ConfirmationKind.Restore => "Restore this checkpoint?",
        ConfirmationKind.Delete => "Delete this checkpoint?",
        _ => string.Empty,
    };

    public string ConfirmationText => PendingConfirmation switch
    {
        ConfirmationKind.Restore => (IsModified
            ? "The file will be replaced by this version. Your uncommitted edits are saved as a checkpoint first, so nothing is lost."
            : "The file will be replaced by this version. Every other checkpoint stays inside the file.")
            + (Overview?.OpenIn is { } editor ? $" Close it in {editor} first, or {editor} will save its old copy over it." : string.Empty),
        ConfirmationKind.Delete => "The checkpoint is removed from the file for good. Content only it used is dropped.",
        _ => string.Empty,
    };

    public string ConfirmationAction => PendingConfirmation == ConfirmationKind.Delete ? "Delete" : "Restore";

    /// <summary>Loads the tracked files and their status. Called once when the window opens.</summary>
    [RelayCommand]
    public async Task InitializeAsync()
    {
        await RunAsync(async () =>
        {
            var files = await Task.Run(() => _tracking.GetAllAsync());
            Files.Clear();
            foreach (var file in files)
            {
                Files.Add(new TrackedFileViewModel(file.Path));
            }

            OnPropertyChanged(nameof(HasFiles));
            SelectedFile = Files.FirstOrDefault();
            await RefreshStatusesAsync();
        });
    }

    [RelayCommand(CanExecute = nameof(CanRunAction))]
    private async Task AddFilesAsync()
    {
        var paths = await _dialogs.PickDocumentsAsync();
        await TrackPathsAsync(paths);
    }

    /// <summary>Adds documents (from the picker or drag and drop) and selects the last one.</summary>
    public async Task TrackPathsAsync(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var list = paths.ToList();
        if (list.Count == 0)
        {
            return;
        }

        await RunAsync(async () =>
        {
            TrackedFileViewModel? last = null;
            var skipped = new List<string>();
            foreach (var path in list)
            {
                try
                {
                    var tracked = await _tracking.TrackAsync(path);
                    last = Files.FirstOrDefault(f => f.Path == tracked.Path);
                    if (last is null)
                    {
                        last = new TrackedFileViewModel(tracked.Path);
                        InsertSorted(last);
                    }
                }
                catch (WephException exception)
                {
                    skipped.Add(exception.Message);
                }
            }

            OnPropertyChanged(nameof(HasFiles));
            if (last is not null)
            {
                SelectedFile = last;
            }

            if (skipped.Count > 0)
            {
                Notify(string.Join(Environment.NewLine, skipped), NotificationKind.Error);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanUntrack))]
    private async Task UntrackAsync(TrackedFileViewModel? file)
    {
        file ??= SelectedFile;
        if (file is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await _tracking.UntrackAsync(file.Path);
            var index = Files.IndexOf(file);
            Files.Remove(file);
            OnPropertyChanged(nameof(HasFiles));
            if (SelectedFile is null || SelectedFile == file)
            {
                SelectedFile = Files.Count == 0 ? null : Files[Math.Clamp(index, 0, Files.Count - 1)];
            }

            Notify($"Stopped tracking {file.FileName}. Its history stays inside the file.", NotificationKind.Success);
        });
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RefreshStatusesAsync();
        await ReloadSelectedAsync();
    }

    [RelayCommand(CanExecute = nameof(CanCommit))]
    private async Task CommitAsync()
    {
        var file = SelectedFile;
        if (file is null)
        {
            return;
        }

        var message = CommitMessage.Trim();
        await RunAsync(async () =>
        {
            var checkpoint = await Task.Run(() => _documents.CommitAsync(file.Path, message));
            CommitMessage = string.Empty;
            await ReloadSelectedAsync(checkpoint.Id);
            Notify($"Checkpoint “{checkpoint.Message}” saved inside {file.FileName}.", NotificationKind.Success);
        });
    }

    [RelayCommand(CanExecute = nameof(CanActOnCheckpoint))]
    private void RequestRestore() => PendingConfirmation = ConfirmationKind.Restore;

    [RelayCommand(CanExecute = nameof(CanDeleteCheckpoint))]
    private void RequestDelete() => PendingConfirmation = ConfirmationKind.Delete;

    [RelayCommand]
    private void CancelConfirmation() => PendingConfirmation = ConfirmationKind.None;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task ConfirmAsync()
    {
        var action = PendingConfirmation;
        PendingConfirmation = ConfirmationKind.None;
        switch (action)
        {
            case ConfirmationKind.Restore:
                await RestoreSelectedAsync();
                break;
            case ConfirmationKind.Delete:
                await DeleteSelectedAsync();
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(CanActOnCheckpoint))]
    private async Task ExportAsync()
    {
        var file = SelectedFile;
        var checkpoint = SelectedCheckpoint;
        if (file is null || checkpoint is null)
        {
            return;
        }

        var extension = Path.GetExtension(file.Path);
        var suggested = $"{Path.GetFileNameWithoutExtension(file.Path)} ({checkpoint.ShortId}){extension}";
        var destination = await _dialogs.PickSaveLocationAsync(suggested, extension);
        if (destination is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Task.Run(() => _documents.ExportAsync(file.Path, checkpoint.Id, destination));
            Notify($"Exported “{checkpoint.Title}” to {Path.GetFileName(destination)}.", NotificationKind.Success);
        });
    }

    [RelayCommand(CanExecute = nameof(HasSelectedFile))]
    private async Task OpenFileAsync()
    {
        if (SelectedFile is { } file && !await _launcher.OpenFileAsync(file.Path))
        {
            Notify($"Could not open {file.FileName}.", NotificationKind.Error);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedFile))]
    private async Task OpenFolderAsync()
    {
        if (SelectedFile is { } file && !await _launcher.OpenFolderAsync(file.Path))
        {
            Notify($"Could not open the folder of {file.FileName}.", NotificationKind.Error);
        }
    }

    [RelayCommand]
    private void DismissNotification() => Notification = null;

    /// <summary>Re-reads the status of every tracked file, e.g. when the window gets focus again.</summary>
    public async Task RefreshStatusesAsync()
    {
        foreach (var file in Files.ToList())
        {
            var overview = await Task.Run(() => _documents.GetOverviewAsync(file.Path));
            file.Apply(overview);
            if (file == SelectedFile && Overview is not null
                && (overview.State != Overview.State || overview.OpenIn != Overview.OpenIn || overview.RecoveredCheckpointCount != Overview.RecoveredCheckpointCount
                    || overview.BackupError != Overview.BackupError))
            {
                await ReloadSelectedAsync();
            }
        }
    }

    partial void OnSelectedFileChanged(TrackedFileViewModel? value)
    {
        PendingConfirmation = ConfirmationKind.None;
        _ = ReloadSelectedAsync();
    }

    partial void OnSelectedCheckpointChanged(CheckpointViewModel? value) =>
        PendingConfirmation = ConfirmationKind.None;

    private async Task RestoreSelectedAsync()
    {
        var file = SelectedFile;
        var checkpoint = SelectedCheckpoint;
        if (file is null || checkpoint is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var result = await Task.Run(() => _documents.RestoreAsync(file.Path, checkpoint.Id));
            await ReloadSelectedAsync(result.Restored.Id);
            var safety = result.SafetyCheckpoint is null ? string.Empty : " Your previous edits were saved as a checkpoint.";
            Notify($"Restored “{result.Restored.Message}”.{safety}", NotificationKind.Success);
        });
    }

    private async Task DeleteSelectedAsync()
    {
        var file = SelectedFile;
        var checkpoint = SelectedCheckpoint;
        if (file is null || checkpoint is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await Task.Run(() => _documents.DeleteAsync(file.Path, checkpoint.Id));
            await ReloadSelectedAsync();
            Notify($"Deleted checkpoint “{checkpoint.Title}”.", NotificationKind.Success);
        });
    }

    /// <summary>Loads the selected file's overview; keeps or sets the checkpoint selection.</summary>
    private async Task ReloadSelectedAsync(CheckpointId? select = null)
    {
        var generation = Interlocked.Increment(ref _loadGeneration);
        var file = SelectedFile;
        var keep = select ?? SelectedCheckpoint?.Id;

        if (file is null)
        {
            Overview = null;
            Checkpoints.Clear();
            SetPendingChanges([]);
            SelectedCheckpoint = null;
            return;
        }

        DocumentOverview overview;
        try
        {
            overview = await Task.Run(() => _documents.GetOverviewAsync(file.Path));
        }
        catch (WephException exception)
        {
            Notify(exception.Message, NotificationKind.Error);
            return;
        }

        if (generation != _loadGeneration)
        {
            return; // A newer selection won the race.
        }

        file.Apply(overview);
        var now = _time.GetLocalNow();
        Checkpoints.Clear();
        for (var i = 0; i < overview.Checkpoints.Count; i++)
        {
            Checkpoints.Add(new CheckpointViewModel(overview.Checkpoints[i], now, isNewest: i == 0, isOldest: i == overview.Checkpoints.Count - 1));
        }

        SetPendingChanges(overview.PendingChanges);
        Overview = overview;
        SelectedCheckpoint = Checkpoints.FirstOrDefault(c => c.Id == keep);
    }

    private void SetPendingChanges(IEnumerable<Engine.Domain.Packages.PartChange> changes)
    {
        PendingChanges.Clear();
        foreach (var change in changes)
        {
            PendingChanges.Add(new PartChangeViewModel(change));
        }

        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(PendingSummary));
    }

    private void InsertSorted(TrackedFileViewModel file)
    {
        var index = 0;
        while (index < Files.Count && string.Compare(Files[index].FileName, file.FileName, StringComparison.CurrentCultureIgnoreCase) <= 0)
        {
            index++;
        }

        Files.Insert(index, file);
    }

    private async Task RunAsync(Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (WephException exception)
        {
            Notify(exception.Message, NotificationKind.Error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Notify(exception.Message, NotificationKind.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Notify(string message, NotificationKind kind) => Notification = new Notification(message, kind);

    private bool CanRunAction() => !IsBusy;

    private bool CanUntrack(TrackedFileViewModel? file) => !IsBusy && (file ?? SelectedFile) is not null;

    private bool CanCommit() => !IsBusy && CanCommitState && !string.IsNullOrWhiteSpace(CommitMessage);

    private bool CanActOnCheckpoint() => !IsBusy && SelectedCheckpoint is not null;

    private bool CanDeleteCheckpoint() => CanActOnCheckpoint() && CanDeleteSelected;

    private bool CanConfirm() => !IsBusy && PendingConfirmation != ConfirmationKind.None;
}
