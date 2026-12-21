namespace Weph.Engine.Domain.Documents;

public static class DocumentPath
{
    /// <summary>How file paths compare on the current platform's default file system.</summary>
    public static StringComparison Comparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    public static bool AreSame(string first, string second) =>
        string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), Comparison);
}
