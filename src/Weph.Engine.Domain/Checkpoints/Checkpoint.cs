using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Domain.Checkpoints;

/// <summary>One recorded version of a document.</summary>
public sealed class Checkpoint
{
    public Checkpoint(
        CheckpointId id,
        CheckpointId? parentId,
        string message,
        string author,
        DateTimeOffset createdAt,
        Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(snapshot);

        message = CheckpointText.Clean(message);
        if (message.Length == 0)
        {
            throw new ArgumentException("A checkpoint needs a message.", nameof(message));
        }

        if (parentId == id)
        {
            throw new ArgumentException("A checkpoint cannot be its own parent.", nameof(parentId));
        }

        Id = id;
        ParentId = parentId;
        Message = message;
        Author = CheckpointText.Clean(author);
        CreatedAt = createdAt;
        Snapshot = snapshot;
    }

    public CheckpointId Id { get; }

    /// <summary>The checkpoint that was current when this one was committed.</summary>
    public CheckpointId? ParentId { get; }

    public string Message { get; }

    public string Author { get; }

    public DateTimeOffset CreatedAt { get; }

    public Snapshot Snapshot { get; }
}
