using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Documents;

/// <summary>Everything the UI needs to show about one document.</summary>
public sealed record DocumentOverview(
    string Path,
    DocumentKind Kind,
    WorkingState State,
    long FileLength,
    DateTimeOffset? LastModified,
    long EmbeddedHistoryLength,
    long StoredContentLength,
    int StoredBlobCount,
    IReadOnlyList<CheckpointSummary> Checkpoints,
    IReadOnlyList<PartChange> PendingChanges,
    string? ErrorMessage = null)
{
    public string FileName => System.IO.Path.GetFileName(Path);

    public CheckpointSummary? Head => Checkpoints.FirstOrDefault(c => c.IsHead);

    public bool CanCommit => State is WorkingState.Untracked or WorkingState.Modified;

    /// <summary>Checkpoints missing from the file that were recovered from Weph's backup.</summary>
    public int RecoveredCheckpointCount { get; init; }

    /// <summary>
    /// Why Weph's backup of the history could not be updated, or <c>null</c> when it is up to date.
    /// The document and its embedded history are fine; only the safety net is stale.
    /// </summary>
    public string? BackupError { get; init; }

    /// <summary>The application that has the document open right now, if any (e.g. "WPS Office").</summary>
    public string? OpenIn { get; init; }
}
