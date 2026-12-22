using System.Text.RegularExpressions;

namespace Zinc.Terminal;

/// <summary>
/// A pane header's title: what leads, and the quieter text after it (null for none). A part that's a folder
/// (<paramref name="LeadIsFolder"/>, <paramref name="DetailIsFolder"/>) loses its start when narrow, not its end
/// (<see cref="ShellTitle.FitFolder"/>).
/// </summary>
public sealed record HeaderTitle(string Lead, string? Detail, bool LeadIsFolder = false, bool DetailIsFolder = false);

/// <summary>
/// What a terminal's tab is called (<c>[terminal] shell-titles</c>, Ghostty's <c>title</c> feature). It's worked out from
/// the marks instead of in each shell's script, so every shell that marks its prompt gets it. The tab shows the folder
/// while the shell waits at its prompt, and the command while one runs. A title the running program sets itself (vim,
/// htop) wins until the program ends. The command and that title each wait <see cref="CommandLeadsAfter"/> before they
/// show. The command's wait starts when the command starts, and the title's wait starts when the program sets it
/// (<see cref="RunningProgramTitle"/>). Shells that mark nothing get the program's title. A shell that Zinc set up keeps
/// its profile's name until its first prompt (<see cref="UntilFirstPromptWaitEnds"/>).
/// </summary>
public static partial class ShellTitle
{
    /// <param name="shellTitles"><c>shell-titles</c>.</param>
    /// <param name="programTitles"><c>program-titles</c> (off: programs can't name the tab).</param>
    /// <param name="atPrompt">From the marks: true at the prompt, false while a command runs, null if the shell marks nothing.</param>
    /// <param name="folder">The folder the shell last reported (decoded), if any.</param>
    /// <param name="command">The running command's text, if known.</param>
    /// <param name="commandStarted">When the running command started, if one runs.</param>
    /// <param name="programTitle">The last title a program set ("" if none).</param>
    /// <param name="runningProgramTitle">
    /// The title the running command's program set that may lead now (<see cref="RunningProgramTitle.Leading"/>), or null.
    /// </param>
    /// <param name="home">The user's Windows home folder (shown as ~).</param>
    /// <returns>The title, or "" to leave it to the profile's name.</returns>
    /// <remarks>
    /// A command names the tab once it has run <see cref="CommandLeadsAfter"/>, and until then the folder stays, as in
    /// a pane header. A title the running program set (vim) names the tab instead of the command, once that title has
    /// lasted that long.
    /// </remarks>
    public static string Choose(bool shellTitles, bool programTitles, bool? atPrompt, string? folder, string? command,
        DateTime? commandStarted, DateTime now, string programTitle, string? runningProgramTitle, string? home) =>
        Pick(shellTitles, programTitles, atPrompt, folder, command, commandStarted, now, programTitle, runningProgramTitle, home).Title;

    /// <summary>Whether <see cref="Choose"/> names the tab by its folder (which then shortens from its start, as a header's).</summary>
    public static bool ChoosesFolder(bool shellTitles, bool programTitles, bool? atPrompt, string? folder, string? command,
        DateTime? commandStarted, DateTime now, string programTitle, string? runningProgramTitle) =>
        Pick(shellTitles, programTitles, atPrompt, folder, command, commandStarted, now, programTitle, runningProgramTitle, null).IsFolder;

    private static (string Title, bool IsFolder) Pick(bool shellTitles, bool programTitles, bool? atPrompt, string? folder, string? command,
        DateTime? commandStarted, DateTime now, string programTitle, string? runningProgramTitle, string? home)
    {
        var program = programTitles ? programTitle : "";
        if (!shellTitles || atPrompt == null)
        {
            return (program, false);
        }

        if (atPrompt == false)
        {
            if (programTitles && runningProgramTitle is { Length: > 0 } own)
            {
                return (own, false);
            }

            if (UntilLeads(commandStarted, now) == TimeSpan.Zero && FirstLine(command) is { Length: > 0 } text)
            {
                return (text, false);
            }
        }

        return folder != null ? (Folder(folder, home), true) : (program, false);
    }

    /// <summary>
    /// How long a command runs before it names the tab, leads a pane header's title and shows in the title bar, so quick
    /// ones (ls, git status) never flash there.
    /// </summary>
    public static readonly TimeSpan CommandLeadsAfter = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// How long until a command or a program's title that started at <paramref name="started"/> leads (zero when it
    /// already does), or null if there's none.
    /// </summary>
    public static TimeSpan? UntilLeads(DateTime? started, DateTime now)
    {
        if (started is not { } at)
        {
            return null;
        }

        var left = CommandLeadsAfter - (now - at);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>
    /// How long a new terminal waits for its shell's first prompt before it shows a title the shell set. pwsh
    /// and cmd set their own path as the title while they start, which would show for a moment before the folder does.
    /// </summary>
    public static readonly TimeSpan FirstPromptWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How much longer, as of <paramref name="now"/>, a new terminal keeps its profile's name, or null when it
    /// doesn't. It keeps the name while its shell has marked no prompt, for at most <see cref="FirstPromptWait"/> after
    /// <paramref name="started"/>. Only a shell that Zinc set up to mark its prompts (<paramref name="marksExpected"/>)
    /// waits, because any other program has only its own title to show.
    /// </summary>
    public static TimeSpan? UntilFirstPromptWaitEnds(bool marksExpected, bool? atPrompt, DateTime? started, DateTime now)
    {
        if (!marksExpected || atPrompt != null || started is not { } at)
        {
            return null;
        }

        var left = FirstPromptWait - (now - at);
        return left > TimeSpan.Zero ? left : null;
    }

    /// <summary>
    /// The program's title as <see cref="Choose"/> and <see cref="Header"/> take it, which is "" while a new terminal
    /// waits for its shell's first prompt (<see cref="UntilFirstPromptWaitEnds"/>), so the profile's name stays.
    /// </summary>
    public static string ProgramTitleAt(string programTitle, bool marksExpected, bool? atPrompt, DateTime? started, DateTime now) =>
        UntilFirstPromptWaitEnds(marksExpected, atPrompt, started, now) != null ? "" : programTitle;

    /// <summary>
    /// A one-tab pane header's title: what leads, and quieter text after it. At the prompt the folder leads and the
    /// profile follows. Once a command has run <see cref="CommandLeadsAfter"/>, the command leads and the folder follows,
    /// and once a title the running program set (vim) has lasted that long, it leads instead. Without the marks, the
    /// program's title (or the profile's name) leads and the profile follows. <c>shell-titles</c> is about tab labels and
    /// isn't read here.
    /// </summary>
    /// <param name="commandStarted">When the running command started, if one runs.</param>
    /// <param name="profileName">The tab's profile ("PowerShell").</param>
    public static HeaderTitle Header(bool programTitles, bool? atPrompt, string? folder, string? command, DateTime? commandStarted,
        DateTime now, string programTitle, string? runningProgramTitle, string? home, string profileName)
    {
        var program = programTitles ? programTitle : "";
        var place = folder != null ? Folder(folder, home) : null;
        if (atPrompt == false)
        {
            if (programTitles && runningProgramTitle is { Length: > 0 } own)
            {
                return Make(own, place, detailIsFolder: true);
            }

            if (UntilLeads(commandStarted, now) == TimeSpan.Zero && FirstLine(command) is { Length: > 0 } text)
            {
                return Make(text, place, detailIsFolder: true);
            }
        }

        // At the prompt (or a command that hasn't led yet): the folder, else the program's title, else the profile.
        return atPrompt != null && place != null
            ? Make(place, profileName, leadIsFolder: true)
            : Make(program.Length > 0 ? program : profileName, profileName);

        // Drops quieter text the title already says, because a program's title often names the folder itself, as
        // written (~/dev/x) or in full (/home/jdoe/dev/x). The command center skips it the same way.
        HeaderTitle Make(string lead, string? detail, bool leadIsFolder = false, bool detailIsFolder = false)
        {
            var said = detail == null || Says(lead, detail) || (detailIsFolder && Says(lead, folder));
            return new(lead, said ? null : detail, leadIsFolder, !said && detailIsFolder);
        }
    }

    /// <summary>
    /// The folder to show after a title ("npm test  ·  ~\dev\zinc" in the command center and the tab switcher), or
    /// none when the title already names it, as written or in full.
    /// </summary>
    public static string? FolderAfter(string title, string folder, string? home)
    {
        var place = Folder(folder, home);
        return Says(title, place) || Says(title, folder) ? null : place;
    }

    private static bool Says(string lead, string? text) => text is { Length: > 0 } && lead.Contains(text, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A folder shortened from its start, longest first, as far as its last name: "…\dev\zinc", "…\zinc" for
    /// "~\dev\zinc". The end of a path says where you are, so that's what stays. None for a root ("~", "C:\", "/").
    /// </summary>
    public static IEnumerable<string> FolderShortenings(string folder)
    {
        var separator = folder.Contains('\\') ? '\\' : '/';
        var path = folder.TrimEnd(separator);
        var first = path.Length - path.TrimStart(separator).Length; // a leading / or \\server isn't a folder to drop
        for (var i = path.IndexOf(separator, first); i > 0; i = path.IndexOf(separator, i + 1))
        {
            if (i > 1) // "~" for "…" saves nothing
            {
                yield return "…" + path[i..];
            }
        }
    }

    /// <summary>
    /// A folder as it fits in <paramref name="room"/> (by <paramref name="measure"/>): whole, else the longest of its
    /// <see cref="FolderShortenings"/> that fits, else the shortest (it's then trimmed at the end like any text).
    /// </summary>
    public static string FitFolder(string folder, double room, Func<string, double> measure)
    {
        var fitted = folder;
        if (measure(folder) <= room)
        {
            return folder;
        }

        foreach (var shorter in FolderShortenings(folder))
        {
            fitted = shorter;
            if (measure(shorter) <= room)
            {
                break;
            }
        }

        return fitted;
    }

    /// <summary>A folder as a title: the home folder as ~ (Windows, MSYS's /c/Users/x, a Linux /home/x or /root).</summary>
    public static string Folder(string path, string? home)
    {
        if (home is { Length: > 0 })
        {
            var windows = home.TrimEnd('\\');
            var msys = MsysForm(windows);
            foreach (var (form, separator) in new[] { (windows, '\\'), (msys, '/') })
            {
                if (form != null && Under(path, form, separator) is { } rest)
                {
                    return rest.Length == 0 ? "~" : "~" + separator + rest;
                }
            }
        }

        var linux = LinuxHome().Match(path);
        if (linux.Success)
        {
            return "~" + path[linux.Length..];
        }

        return path;
    }

    /// <summary>
    /// What follows <paramref name="root"/> in <paramref name="path"/> ("" for the root itself), or null if the path is
    /// elsewhere.
    /// </summary>
    private static string? Under(string path, string root, char separator)
    {
        var trimmed = path.TrimEnd(separator);
        if (trimmed.Equals(root, StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }

        return trimmed.StartsWith(root + separator, StringComparison.OrdinalIgnoreCase) ? trimmed[(root.Length + 1)..] : null;
    }

    /// <summary>C:\Users\x as MSYS writes it (/c/Users/x), or null if it isn't a drive path.</summary>
    private static string? MsysForm(string windows) =>
        windows.Length >= 3 && windows[1] == ':' && windows[2] == '\\'
            ? "/" + char.ToLowerInvariant(windows[0]) + windows[2..].Replace('\\', '/')
            : null;

    /// <summary>A command's first line, trimmed and cut at 80 characters.</summary>
    private static string? FirstLine(string? command)
    {
        if (command == null)
        {
            return null;
        }

        var line = command.Split('\n', 2)[0].Trim();
        return line.Length > 80 ? line[..79] + "…" : line;
    }

    // A home in WSL or another Linux: /home/<name> (whoever it belongs to, which is nearly always the distro's user)
    // or /root.
    [GeneratedRegex(@"^(/home/[^/]+|/root)(?=/|$)")]
    private static partial Regex LinuxHome();
}
