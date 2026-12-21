using Weph.Engine.Application.Ports;
using Weph.Engine.Domain.Exceptions;

namespace Weph.Engine.Infrastructure.Platform;

public sealed class PhysicalFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public FileMetadata GetMetadata(string path)
    {
        var info = new FileInfo(path);
        return info.Exists
            ? new FileMetadata(info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero))
            : throw new DocumentNotFoundException(path);
    }

    public async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            // Office keeps documents open while editing; share access so reading still works.
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
            using var buffer = new MemoryStream(stream.CanSeek ? (int)stream.Length : 0);
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer.ToArray();
        }
        catch (FileNotFoundException exception)
        {
            throw new DocumentNotFoundException(exception.FileName ?? path);
        }
        catch (DirectoryNotFoundException)
        {
            throw new DocumentNotFoundException(path);
        }
        catch (IOException exception) when (IsSharingViolation(exception))
        {
            throw new DocumentLockedException(path, exception);
        }
    }

    public async Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);

        // Write next to the target, then swap, so the document is never half-written.
        var temporary = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.weph-tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary, content, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, fullPath, overwrite: true);
        }
        catch (IOException exception) when (IsSharingViolation(exception))
        {
            throw new DocumentLockedException(fullPath, exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new DocumentLockedException(fullPath, exception);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static bool IsSharingViolation(IOException exception)
    {
        const int sharingViolation = 32;
        const int lockViolation = 33;
        var code = exception.HResult & 0xFFFF;
        return code is sharingViolation or lockViolation;
    }
}
