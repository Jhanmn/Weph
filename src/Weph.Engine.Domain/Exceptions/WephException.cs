namespace Weph.Engine.Domain.Exceptions;

/// <summary>Base type for expected, user-presentable failures.</summary>
public class WephException : Exception
{
    public WephException(string message)
        : base(message)
    {
    }

    public WephException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class UnsupportedDocumentException(string path)
    : WephException($"'{System.IO.Path.GetFileName(path)}' is not a Word, Excel or PowerPoint document.")
{
    public string Path { get; } = path;
}

public sealed class CheckpointNotFoundException(string checkpointId)
    : WephException($"Checkpoint '{checkpointId}' does not exist in this document.")
{
    public string CheckpointId { get; } = checkpointId;
}

public sealed class NothingToCommitException()
    : WephException("The document has not changed since the current checkpoint.");

public sealed class MissingBlobException(string hash)
    : WephException($"The embedded history is damaged: content '{hash}' is missing.")
{
    public string Hash { get; } = hash;
}

public sealed class CorruptHistoryException : WephException
{
    public CorruptHistoryException(string message)
        : base(message)
    {
    }

    public CorruptHistoryException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class DocumentNotFoundException(string path)
    : WephException($"'{path}' does not exist.")
{
    public string Path { get; } = path;
}

public sealed class DocumentLockedException(string path, Exception innerException)
    : WephException($"'{System.IO.Path.GetFileName(path)}' is locked. Close it in Office and try again.", innerException)
{
    public string Path { get; } = path;
}

public sealed class InvalidDocumentException(string path, Exception innerException)
    : WephException($"'{System.IO.Path.GetFileName(path)}' could not be read as an Office document.", innerException)
{
    public string Path { get; } = path;
}
