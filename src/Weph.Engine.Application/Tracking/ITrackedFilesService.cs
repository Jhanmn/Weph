using Weph.Engine.Domain.Tracking;

namespace Weph.Engine.Application.Tracking;

public interface ITrackedFilesService
{
    Task<IReadOnlyList<TrackedFile>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds a document to the list. Adding a file twice returns the existing entry.</summary>
    Task<TrackedFile> TrackAsync(string path, CancellationToken cancellationToken = default);

    Task UntrackAsync(string path, CancellationToken cancellationToken = default);
}
