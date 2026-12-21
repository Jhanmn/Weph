using System.Text;

namespace Weph.Engine.Domain.Checkpoints;

/// <summary>
/// Normalises user-entered checkpoint text. Text pasted from Office can carry control characters
/// (e.g. U+000B for a manual line break) that cannot be stored in the document's XML.
/// </summary>
public static class CheckpointText
{
    public static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var builder = new StringBuilder(normalized.Length);
        for (var i = 0; i < normalized.Length; i++)
        {
            var c = normalized[i];
            if (char.IsHighSurrogate(c) && i + 1 < normalized.Length && char.IsLowSurrogate(normalized[i + 1]))
            {
                builder.Append(c).Append(normalized[++i]);
            }
            else if (char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF')
            {
                // Unpaired surrogates and non-characters are dropped.
            }
            else if (c is '\v' or '\f')
            {
                builder.Append('\n');
            }
            else if (!char.IsControl(c) || c is '\n' or '\t')
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }
}
