using System.Text;

namespace Zinc.Terminal;

/// <summary>When a paste asks first. Config: <c>[terminal] paste-warning = auto | multiline | never</c>.</summary>
public enum PasteWarning
{
    /// <summary>
    /// A paste with a line break the program isn't ready for (bracketed paste is off), so each line would run.
    /// </summary>
    Auto,

    /// <summary>Any paste with a line break.</summary>
    Multiline,

    Never,
}

/// <summary>Why a paste asks first.</summary>
public enum PasteConcern
{
    /// <summary>More than one line, and the program would take each line break as Enter.</summary>
    CouldRunCommands,

    /// <summary>More than one line (the program marks pastes, but the setting asks anyway).</summary>
    MultipleLines,

    /// <summary>Longer than <see cref="PasteCheck.LargeBytes"/>.</summary>
    Large,
}

/// <summary>
/// Whether a paste should ask first. A line break is only dangerous when the program hasn't
/// turned on bracketed paste (mode 2004), because then each one reaches the shell as Enter and runs
/// what came before it. This is Ghostty's rule, and inside a bracketed paste escape bytes are stripped anyway.
/// </summary>
public static class PasteCheck
{
    /// <summary>
    /// A paste longer than this asks first (with <c>large-paste-warning</c>, on by default). 5 KB, as in Windows Terminal.
    /// </summary>
    public const int LargeBytes = 5 * 1024;

    public static PasteConcern? Concern(string text, bool bracketed, PasteWarning warning, bool warnLarge)
    {
        var multiline = text.AsSpan().IndexOfAny('\n', '\r') >= 0;
        if (multiline && warning == PasteWarning.Multiline)
        {
            return bracketed ? PasteConcern.MultipleLines : PasteConcern.CouldRunCommands;
        }

        if (multiline && warning == PasteWarning.Auto && !bracketed)
        {
            return PasteConcern.CouldRunCommands;
        }

        return warnLarge && Encoding.UTF8.GetByteCount(text) > LargeBytes ? PasteConcern.Large : null;
    }

    /// <summary>How many lines the paste contains. A final line break doesn't start another.</summary>
    public static int Lines(string text)
    {
        var count = 1;
        for (var i = 0; i < text.Length - 1; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && text[i + 1] != '\n'))
            {
                count++;
            }
        }

        return count;
    }

    public static string LargeTitle(string text) => $"Paste {Encoding.UTF8.GetByteCount(text):N0} bytes?";

    /// <summary>Keep the preview separate from the text that will be pasted or sent.</summary>
    public static (string Text, string? Note) Preview(string text, int maxLines, int maxChars = int.MaxValue)
    {
        var lines = Lines(text);
        var shown = text.Replace("\r\n", "\n").Replace('\r', '\n');
        if (lines > maxLines)
        {
            shown = string.Join('\n', shown.Split('\n', maxLines + 1).Take(maxLines));
        }

        if (shown.Length > maxChars)
        {
            var end = char.IsHighSurrogate(shown[maxChars - 1]) ? maxChars - 1 : maxChars;
            return (shown[..end], "Only the beginning of the text is shown.");
        }

        return (shown, lines > maxLines ? $"Showing the first {maxLines} of {lines} lines." : null);
    }
}
