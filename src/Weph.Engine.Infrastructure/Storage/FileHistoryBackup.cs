using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Exceptions;
using Weph.Engine.Infrastructure.Embedding;

namespace Weph.Engine.Infrastructure.Storage;

/// <summary>
/// Keeps a copy of each document's history in <c>DataDirectory/history</c>, one file per
/// document path, in the same XML format that is embedded in the documents.
/// </summary>
public sealed class FileHistoryBackup(WephStorageOptions options, HistoryXmlSerializer serializer) : IHistoryBackup
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    public string GetBackupPath(string documentPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);

        var fullPath = Path.GetFullPath(documentPath);
        if (DocumentPath.Comparison == StringComparison.OrdinalIgnoreCase)
        {
            fullPath = fullPath.ToUpperInvariant();
        }

        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath)));
        return Path.Combine(options.HistoryBackupDirectory, key + ".xml");
    }

    public async Task<CheckpointHistory?> LoadAsync(string documentPath, CancellationToken cancellationToken = default)
    {
        var path = GetBackupPath(documentPath);
        var gate = GateFor(path);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            await using var stream = File.OpenRead(path);
            return serializer.Deserialize(stream);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or WephException or OverflowException)
        {
            // The backup is a safety net; a damaged one must not keep the document from loading.
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(string documentPath, CheckpointHistory history, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(history);

        var path = GetBackupPath(documentPath);
        var gate = GateFor(path);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (history.IsEmpty)
            {
                File.Delete(path);
                return;
            }

            Directory.CreateDirectory(options.HistoryBackupDirectory);
            var temporary = path + ".tmp";
            await File.WriteAllBytesAsync(temporary, serializer.Serialize(history), cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            gate.Release();
        }
    }

    private SemaphoreSlim GateFor(string backupPath) => _gates.GetOrAdd(backupPath, _ => new SemaphoreSlim(1, 1));
}
