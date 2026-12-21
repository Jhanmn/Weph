using Weph.Engine.Domain.Checkpoints;

namespace Weph.Engine.Application.Documents;

/// <summary>Use cases around the history embedded in one document.</summary>
/// <remarks>
/// Commit, restore and delete succeed once the document is written. A backup that could not be
/// updated does not fail them: every overview retries it and reports
/// <see cref="DocumentOverview.BackupError"/> if it still fails.
/// </remarks>
public interface IDocumentHistoryService
{
    /// <summary>Reads the document and its embedded history. Never throws for missing or broken files.</summary>
    Task<DocumentOverview> GetOverviewAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Records the current file content as a new checkpoint and embeds it.</summary>
    Task<CheckpointSummary> CommitAsync(string path, string message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes <paramref name="checkpointId"/> the document's content again. All other checkpoints are
    /// re-embedded; uncommitted edits are saved as a safety checkpoint first.
    /// </summary>
    Task<RestoreResult> RestoreAsync(string path, CheckpointId checkpointId, CancellationToken cancellationToken = default);

    /// <summary>Writes a checkpoint as a standalone document without any history.</summary>
    Task ExportAsync(string path, CheckpointId checkpointId, string destinationPath, CancellationToken cancellationToken = default);

    /// <summary>Removes a checkpoint (not the current one) and drops content only it referenced.</summary>
    Task DeleteAsync(string path, CheckpointId checkpointId, CancellationToken cancellationToken = default);
}
