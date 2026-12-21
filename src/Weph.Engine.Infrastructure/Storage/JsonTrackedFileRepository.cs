using System.Text.Json;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Tracking;

namespace Weph.Engine.Infrastructure.Storage;

public sealed class JsonTrackedFileRepository(WephStorageOptions options) : ITrackedFileRepository
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    public async Task<IReadOnlyList<TrackedFile>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(options.TrackedFilesPath))
        {
            return [];
        }

        try
        {
            await using var stream = File.OpenRead(options.TrackedFilesPath);
            var records = await JsonSerializer.DeserializeAsync<List<TrackedFileRecord>>(stream, SerializerOptions, cancellationToken).ConfigureAwait(false);
            return [.. (records ?? [])
                .Where(r => !string.IsNullOrWhiteSpace(r.Path))
                .Select(r => new TrackedFile(r.Path, r.AddedAt))];
        }
        catch (JsonException)
        {
            // A damaged list must not keep the app from starting; documents keep their own history.
            return [];
        }
    }

    public async Task SaveAsync(IReadOnlyList<TrackedFile> files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);

        Directory.CreateDirectory(options.DataDirectory);
        var records = files.Select(f => new TrackedFileRecord(f.Path, f.AddedAt)).ToList();
        var temporary = options.TrackedFilesPath + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, records, SerializerOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporary, options.TrackedFilesPath, overwrite: true);
    }

    private sealed record TrackedFileRecord(string Path, DateTimeOffset AddedAt);
}
