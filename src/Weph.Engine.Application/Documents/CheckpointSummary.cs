using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Application.Documents;

public sealed record CheckpointSummary(
    CheckpointId Id,
    CheckpointId? ParentId,
    string Message,
    string Author,
    DateTimeOffset CreatedAt,
    bool IsHead,
    long ContentLength,
    int PartCount,
    IReadOnlyList<PartChange> Changes)
{
    public static CheckpointSummary From(CheckpointHistory history, Checkpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(checkpoint);

        return new CheckpointSummary(
            checkpoint.Id,
            checkpoint.ParentId,
            checkpoint.Message,
            checkpoint.Author,
            checkpoint.CreatedAt,
            checkpoint.Id == history.HeadId,
            checkpoint.Snapshot.TotalLength,
            checkpoint.Snapshot.Entries.Count,
            history.GetChanges(checkpoint.Id));
    }
}
