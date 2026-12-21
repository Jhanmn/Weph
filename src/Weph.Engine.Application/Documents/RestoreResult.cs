namespace Weph.Engine.Application.Documents;

/// <param name="Restored">The checkpoint that is now the document's content.</param>
/// <param name="SafetyCheckpoint">
/// Set when the document had uncommitted edits: they were committed automatically before restoring.
/// </param>
public sealed record RestoreResult(CheckpointSummary Restored, CheckpointSummary? SafetyCheckpoint);
