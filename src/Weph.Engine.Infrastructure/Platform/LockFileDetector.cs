using Weph.Engine.Application.Ports;

namespace Weph.Engine.Infrastructure.Platform;

/// <summary>
/// Recognizes the lock files office suites create next to a document they have open.
/// On Linux nothing stops another app from writing to a file Weph also writes to, so these
/// lock files are the only hint that the editor will later save its own copy over Weph's.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Microsoft Office: <c>~$</c> + name, with the first one or two characters dropped for longer names.</item>
/// <item>LibreOffice / OpenOffice: <c>.~lock.</c> + name + <c>#</c>.</item>
/// <item>WPS Office: <c>.~</c> + name without its first two characters (<c>~$</c> + name on Windows).</item>
/// </list>
/// A crashed editor can leave a stale lock file behind, so the result is a hint, not a fact.
/// </remarks>
public sealed class LockFileDetector : IOpenDocumentDetector
{
    public string? FindEditor(string documentPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);

        var directory = Path.GetDirectoryName(Path.GetFullPath(documentPath));
        var name = Path.GetFileName(documentPath);
        if (directory is null || name.Length == 0)
        {
            return null;
        }

        foreach (var (lockName, editor) in Candidates(name))
        {
            if (File.Exists(Path.Combine(directory, lockName)))
            {
                return editor;
            }
        }

        return null;
    }

    public static IEnumerable<(string LockName, string Editor)> Candidates(string fileName)
    {
        yield return (".~lock." + fileName + "#", "LibreOffice");

        if (fileName.Length > 2)
        {
            yield return (".~" + fileName[2..], "WPS Office");
        }

        yield return ("~$" + fileName, "Microsoft Office");
        if (fileName.Length > 1)
        {
            yield return ("~$" + fileName[1..], "Microsoft Office");
        }

        if (fileName.Length > 2)
        {
            yield return ("~$" + fileName[2..], "Microsoft Office");
        }
    }
}
