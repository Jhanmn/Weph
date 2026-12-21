namespace Weph.Engine.Domain.Documents;

/// <summary>How the file on disk relates to its embedded history.</summary>
public enum WorkingState
{
    /// <summary>The document carries no Weph history yet.</summary>
    Untracked,

    /// <summary>The document matches the current checkpoint.</summary>
    Clean,

    /// <summary>The document was edited after the current checkpoint.</summary>
    Modified,

    /// <summary>The file does not exist (any more).</summary>
    Missing,

    /// <summary>The file exists but could not be read.</summary>
    Unreadable,
}
