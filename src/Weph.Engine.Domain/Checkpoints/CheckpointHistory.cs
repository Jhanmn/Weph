using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Packages;

namespace Weph.Engine.Domain.Checkpoints;

/// <summary>
/// Aggregate root: every checkpoint of one document plus the blobs they reference, and which
/// checkpoint the document currently represents (the head).
/// </summary>
public sealed class CheckpointHistory
{
    private readonly List<Checkpoint> _checkpoints = [];
    private readonly HashSet<CheckpointId> _deletedIds = [];

    public CheckpointHistory()
    {
    }

    /// <summary>Rehydrates a history, e.g. after reading it from a document.</summary>
    /// <param name="deletedIds">Checkpoints that were deleted on purpose; ids that still exist are ignored.</param>
    public CheckpointHistory(
        IEnumerable<Checkpoint> checkpoints,
        CheckpointId? headId,
        BlobStore blobs,
        IEnumerable<CheckpointId>? deletedIds = null)
    {
        ArgumentNullException.ThrowIfNull(checkpoints);
        ArgumentNullException.ThrowIfNull(blobs);

        Blobs = blobs;
        foreach (var checkpoint in checkpoints.OrderBy(c => c.CreatedAt))
        {
            if (_checkpoints.Any(c => c.Id == checkpoint.Id))
            {
                throw new CorruptHistoryException($"Checkpoint '{checkpoint.Id}' appears twice.");
            }

            _checkpoints.Add(checkpoint);
        }

        foreach (var checkpoint in _checkpoints)
        {
            EnsureBlobsPresent(checkpoint.Snapshot);
        }

        if (headId is { } head)
        {
            HeadId = Find(head)?.Id ?? throw new CorruptHistoryException($"Head '{head}' is not a known checkpoint.");
        }
        else if (_checkpoints.Count > 0)
        {
            throw new CorruptHistoryException("History has checkpoints but no head.");
        }

        _deletedIds.UnionWith((deletedIds ?? []).Where(id => Find(id) is null));
    }

    public BlobStore Blobs { get; } = new();

    /// <summary>All checkpoints, oldest first.</summary>
    public IReadOnlyList<Checkpoint> Checkpoints => _checkpoints;

    /// <summary>
    /// Ids of deleted checkpoints. They tell a deleted checkpoint from a lost one when two copies
    /// of a history are merged.
    /// </summary>
    public IReadOnlySet<CheckpointId> DeletedIds => _deletedIds;

    public CheckpointId? HeadId { get; private set; }

    public Checkpoint? Head => HeadId is { } id ? Get(id) : null;

    public bool IsEmpty => _checkpoints.Count == 0;

    public Checkpoint? Find(CheckpointId id) => _checkpoints.Find(c => c.Id == id);

    public Checkpoint Get(CheckpointId id) =>
        Find(id) ?? throw new CheckpointNotFoundException(id.ToString());

    /// <summary>
    /// Records <paramref name="snapshot"/> as a new checkpoint on top of the current head.
    /// </summary>
    /// <param name="content">Blob content for every entry of the snapshot that is not stored yet.</param>
    public Checkpoint Commit(
        Snapshot snapshot,
        IReadOnlyDictionary<ContentHash, byte[]> content,
        string message,
        string author,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(content);

        if (Head is { } head && head.Snapshot.HasSameContentAs(snapshot))
        {
            throw new NothingToCommitException();
        }

        foreach (var entry in snapshot.Entries)
        {
            if (!Blobs.Contains(entry.Hash))
            {
                if (!content.TryGetValue(entry.Hash, out var bytes))
                {
                    throw new MissingBlobException(entry.Hash.Value);
                }

                Blobs.Add(entry.Hash, bytes);
            }
        }

        // Keep the list strictly ordered even if the clock went backwards.
        var timestamp = _checkpoints.Count > 0 && createdAt < _checkpoints[^1].CreatedAt
            ? _checkpoints[^1].CreatedAt
            : createdAt;

        var checkpoint = new Checkpoint(CheckpointId.New(), HeadId, message, author, timestamp, snapshot);
        _checkpoints.Add(checkpoint);
        HeadId = checkpoint.Id;
        return checkpoint;
    }

    /// <summary>Makes <paramref name="id"/> the checkpoint the document represents.</summary>
    public Checkpoint MoveHead(CheckpointId id)
    {
        var checkpoint = Get(id);
        HeadId = checkpoint.Id;
        return checkpoint;
    }

    /// <summary>The checkpoint that matches <paramref name="snapshot"/>, if any.</summary>
    public Checkpoint? FindByContent(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return _checkpoints.LastOrDefault(c => c.Snapshot.HasSameContentAs(snapshot));
    }

    public Checkpoint? GetParent(Checkpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        return checkpoint.ParentId is { } parentId ? Find(parentId) : null;
    }

    /// <summary>Part-level changes a checkpoint introduced relative to its parent.</summary>
    public IReadOnlyList<PartChange> GetChanges(CheckpointId id)
    {
        var checkpoint = Get(id);
        return SnapshotComparer.Compare(GetParent(checkpoint)?.Snapshot, checkpoint.Snapshot);
    }

    /// <summary>
    /// Removes a checkpoint. Children are re-parented onto the removed checkpoint's parent.
    /// The head cannot be removed.
    /// </summary>
    public void Remove(CheckpointId id)
    {
        var checkpoint = Get(id);
        if (checkpoint.Id == HeadId)
        {
            throw new WephException("The current checkpoint cannot be deleted. Restore another checkpoint first.");
        }

        var index = _checkpoints.IndexOf(checkpoint);
        _checkpoints.RemoveAt(index);
        _deletedIds.Add(checkpoint.Id);

        for (var i = 0; i < _checkpoints.Count; i++)
        {
            var child = _checkpoints[i];
            if (child.ParentId == checkpoint.Id)
            {
                _checkpoints[i] = new Checkpoint(child.Id, checkpoint.ParentId, child.Message, child.Author, child.CreatedAt, child.Snapshot);
            }
        }

        var reachable = _checkpoints.SelectMany(c => c.Snapshot.Entries).Select(e => e.Hash).ToHashSet();
        Blobs.RemoveAllExcept(reachable);
    }

    private void EnsureBlobsPresent(Snapshot snapshot)
    {
        var missing = snapshot.Entries.FirstOrDefault(e => !Blobs.Contains(e.Hash));
        if (missing is not null)
        {
            throw new MissingBlobException(missing.Hash.Value);
        }
    }
}
