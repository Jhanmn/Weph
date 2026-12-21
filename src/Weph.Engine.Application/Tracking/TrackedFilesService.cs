using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Domain.Tracking;

namespace Weph.Engine.Application.Tracking;

public sealed class TrackedFilesService(ITrackedFileRepository repository, IFileSystem fileSystem, IClock clock)
    : ITrackedFilesService
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlyList<TrackedFile>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var files = await repository.LoadAsync(cancellationToken).ConfigureAwait(false);
        return [.. files.OrderBy(f => f.FileName, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<TrackedFile> TrackAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        if (!DocumentKinds.IsSupported(fullPath))
        {
            throw new UnsupportedDocumentException(fullPath);
        }

        if (!fileSystem.FileExists(fullPath))
        {
            throw new DocumentNotFoundException(fullPath);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var files = (await repository.LoadAsync(cancellationToken).ConfigureAwait(false)).ToList();
            var existing = files.Find(f => f.Matches(fullPath));
            if (existing is not null)
            {
                return existing;
            }

            var tracked = new TrackedFile(fullPath, clock.Now);
            files.Add(tracked);
            await repository.SaveAsync(files, cancellationToken).ConfigureAwait(false);
            return tracked;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UntrackAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var files = (await repository.LoadAsync(cancellationToken).ConfigureAwait(false)).ToList();
            if (files.RemoveAll(f => f.Matches(path)) > 0)
            {
                await repository.SaveAsync(files, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
