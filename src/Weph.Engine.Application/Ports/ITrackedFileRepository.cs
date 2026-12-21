using Weph.Engine.Domain.Tracking;

namespace Weph.Engine.Application.Ports;

/// <summary>Persists the list of documents shown in the app.</summary>
public interface ITrackedFileRepository
{
    Task<IReadOnlyList<TrackedFile>> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(IReadOnlyList<TrackedFile> files, CancellationToken cancellationToken = default);
}
