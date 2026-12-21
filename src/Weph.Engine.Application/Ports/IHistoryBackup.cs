using Weph.Engine.Domain.Checkpoints;

namespace Weph.Engine.Application.Ports;

/// <summary>
/// A copy of each document's history kept outside the document. Editors that save over Weph's
/// embedded history (because they loaded the file before Weph wrote to it, or because they drop
/// custom XML) would otherwise make checkpoints disappear.
/// </summary>
public interface IHistoryBackup
{
    /// <returns>The backed-up history, or <c>null</c> when there is none (or it is unreadable).</returns>
    Task<CheckpointHistory?> LoadAsync(string documentPath, CancellationToken cancellationToken = default);

    /// <exception cref="IOException">The backup could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The backup location is not writable.</exception>
    Task SaveAsync(string documentPath, CheckpointHistory history, CancellationToken cancellationToken = default);
}
