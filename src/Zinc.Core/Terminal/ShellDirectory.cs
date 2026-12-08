namespace Zinc.Terminal;

/// <summary>
/// Decodes the working directory a shell reports. OSC 7 sends a <c>file://host/path</c> URI
/// (percent-encoded), and OSC 9;9 and OSC 1337 CurrentDir send a bare path. Windows paths come back
/// with backslashes (<c>file:///C:/x</c> → <c>C:\x</c>), and POSIX paths (WSL, MSYS) stay as sent.
/// A URI naming another machine (not one of the <see cref="LocalHosts"/>) reports nothing.
/// </summary>
public static class ShellDirectory
{
    /// <summary>The path in <paramref name="reported"/>, or null if there's none worth using.</summary>
    public static string? Parse(string? reported)
    {
        var s = reported?.Trim().Trim('"');
        if (string.IsNullOrEmpty(s))
        {
            return null;
        }

        if (s.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            // In file://host/path, the path starts at the first slash after the host. A shell on another
            // machine (ssh) names its own host, and its /c/x isn't C:\x here. (A session never keeps a remote report
            // as its `ReportedDirectory`, but callers like `NewTerminalStart.Current` take any text, so this check
            // stays.)
            var slash = s.IndexOf('/', "file://".Length);
            if (slash < 0 || RemoteHost(s) != null)
            {
                return null;
            }

            s = Uri.UnescapeDataString(s[slash..]);
            // "/C:/Users/x" is a Windows path.
            if (s.Length >= 3 && s[0] == '/' && char.IsAsciiLetter(s[1]) && s[2] == ':')
            {
                s = s[1..];
            }
        }

        if (s.Length >= 2 && char.IsAsciiLetter(s[0]) && s[1] == ':')
        {
            s = s.Replace('/', '\\');
            return s.Length == 2 ? s + "\\" : s;
        }

        return s.StartsWith('/') || s.StartsWith(@"\\") ? s : null;
    }

    /// <summary>
    /// The host a <c>file://host/path</c> report names when that host isn't this PC (<see cref="LocalHosts"/>), which
    /// means a shell on another machine. Null for a local host, and for reports without a host (OSC 9;9 and OSC 1337
    /// CurrentDir), which are taken as local because they can't be told apart.
    /// </summary>
    public static string? RemoteHost(string? reported)
    {
        var s = reported?.Trim().Trim('"');
        if (s == null || !s.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var slash = s.IndexOf('/', "file://".Length);
        var host = Uri.UnescapeDataString(slash < 0 ? s["file://".Length..] : s["file://".Length..slash]);
        return LocalHosts.Is(host) ? null : host;
    }

    /// <summary>
    /// How to start <paramref name="command"/> in <paramref name="directory"/> (as <see cref="Parse"/>
    /// returns it). WSL gets a Linux path, or a folder on a Windows drive, through <c>--cd</c> in place of any it had,
    /// and a drive folder is its working directory too. For other shells, a Windows path becomes the working
    /// directory, and an MSYS path (<c>/c/Users</c>) is mapped to its drive.
    /// Null when the directory can't be used with this command (the caller falls back).
    /// </summary>
    public static (string Command, string? WorkingDirectory)? LaunchIn(string command, string directory)
    {
        if (IsWsl(command))
        {
            // POSIX, or home-relative, because wsl --cd understands "~" and "~/sub" (checked).
            if (IsLinuxPath(directory))
            {
                return (WithCd(command, directory), null);
            }

            // wsl.exe translates a folder on a Windows drive with the distro's own mount settings. The folder is the
            // working directory too, so the caller checks that it exists, as it does for other shells. Anything else,
            // like a network share, gets null, so the tab starts where it usually does.
            return IsOnDrive(directory) ? (WithCd(command, directory), directory) : null;
        }

        if (directory.Length >= 2 && directory[1] == ':' || directory.StartsWith(@"\\"))
        {
            return (command, directory);
        }

        // MSYS / Git Bash: "/c/Users/x" is C:\Users\x.
        var msys = System.Text.RegularExpressions.Regex.Match(directory, "^/([a-zA-Z])(/.*)?$");
        return msys.Success
            ? (command, $"{char.ToUpperInvariant(msys.Groups[1].Value[0])}:{(msys.Groups[2].Value is { Length: > 0 } p ? p : "/")}".Replace('/', '\\'))
            : null;
    }

    /// <summary>
    /// A WSL <paramref name="command"/> that starts in <paramref name="folder"/>, a profile's <c>working-directory</c>,
    /// which takes the place of any <c>--cd</c> the command has. wsl.exe reads the folder itself. <c>~</c> is the Linux
    /// home, a path that starts with <c>/</c> is a Linux path, and anything else is a Windows path, which wsl.exe
    /// translates with the distro's own mount settings. <c>home</c> and <c>~\sub</c> become <c>~</c> and
    /// <c>~/sub</c>, and a Windows path can use <c>%VARIABLES%</c>.
    /// </summary>
    public static string WslStartIn(string command, string folder)
    {
        var s = folder.Trim().Trim('"');
        if (s == "home")
        {
            s = "~";
        }
        else if (s.StartsWith(@"~\", StringComparison.Ordinal))
        {
            s = "~/" + s[2..].Replace('\\', '/');
        }
        else if (!IsLinuxPath(s))
        {
            s = Environment.ExpandEnvironmentVariables(s);
        }

        return WithCd(command, s);
    }

    /// <summary>Whether wsl.exe's <c>--cd</c> reads <paramref name="folder"/> as a folder in the distro: <c>~</c>, <c>~/sub</c>, or <c>/sub</c>.</summary>
    public static bool IsLinuxPath(string folder) =>
        folder.StartsWith('/') || folder == "~" || folder.StartsWith("~/", StringComparison.Ordinal);

    /// <summary>Whether <paramref name="folder"/> is an absolute path on a Windows drive (<c>C:\src</c>).</summary>
    private static bool IsOnDrive(string folder) =>
        folder.Length >= 3 && char.IsAsciiLetter(folder[0]) && folder[1] == ':' && folder[2] is '\\' or '/';

    /// <summary>A WSL command with <paramref name="directory"/> as its <c>--cd</c>, in place of any it had.</summary>
    private static string WithCd(string command, string directory)
    {
        var exe = FirstToken(command);
        var rest = System.Text.RegularExpressions.Regex.Replace(command[exe.Length..], @"\s--cd\s+(""[^""]*""|\S+)", "");
        return $"{exe} --cd \"{directory}\"{rest}";
    }

    /// <summary>
    /// A folder someone typed, in the form <see cref="LaunchIn"/> takes for <paramref name="command"/>.
    /// For WSL that's a Linux path (<c>~</c> kept for WSL to expand), or a folder on a Windows drive, which stays a
    /// Windows path for wsl.exe to translate.
    /// Otherwise it's a Windows path (<c>~</c> is the user's home, environment variables expand) or an
    /// MSYS one (<c>/c/src</c>). A relative path starts from <paramref name="current"/> (where the
    /// shell is, as reported). Null if the text can't be a folder.
    /// </summary>
    public static string? ResolveTyped(string typed, string command, string current, string? home = null)
    {
        var s = typed.Trim().Trim('"');
        if (s.Length == 0)
        {
            return null;
        }

        if (IsWsl(command))
        {
            if (s.StartsWith('/') || s == "~" || s.StartsWith("~/", StringComparison.Ordinal))
            {
                return s;
            }

            var drive = System.Text.RegularExpressions.Regex.Match(s, @"^([a-zA-Z]):[\\/]?(.*)$");
            if (drive.Success)
            {
                return Path.GetFullPath($@"{char.ToUpperInvariant(drive.Groups[1].Value[0])}:\{drive.Groups[2].Value}");
            }

            return current.StartsWith('/') ? JoinPosix(current, s) : null;
        }

        s = Environment.ExpandEnvironmentVariables(s);
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (s == "~")
        {
            return home;
        }

        if (s.StartsWith("~/", StringComparison.Ordinal) || s.StartsWith(@"~\", StringComparison.Ordinal))
        {
            return Path.GetFullPath(Path.Combine(home, s[2..]));
        }

        if (s.StartsWith('/'))
        {
            return s; // MSYS: LaunchIn maps /c/... to its drive
        }

        if (Path.IsPathFullyQualified(s))
        {
            return Path.GetFullPath(s);
        }

        return current.StartsWith('/') ? JoinPosix(current, s)
            : current.Length > 0 ? Path.GetFullPath(Path.Combine(current, s))
            : null;
    }

    /// <summary>A POSIX path joined and normalized ("." and ".." resolved).</summary>
    private static string JoinPosix(string start, string relative)
    {
        var parts = new List<string>();
        foreach (var part in $"{start}/{relative}".Replace('\\', '/').Split('/'))
        {
            if (part is "" or ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }

                continue;
            }

            parts.Add(part);
        }

        return "/" + string.Join('/', parts);
    }

    /// <summary>Whether <paramref name="command"/> starts a WSL distro.</summary>
    public static bool IsWsl(string command) =>
        Path.GetFileNameWithoutExtension(FirstToken(command).Trim('"')).Equals("wsl", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="command"/> starts cmd, which can't start in a share (<c>\\server\…</c>) folder.</summary>
    public static bool IsCmd(string command) =>
        Path.GetFileNameWithoutExtension(FirstToken(command).Trim('"')).Equals("cmd", StringComparison.OrdinalIgnoreCase);

    /// <summary>The executable part of a command line (quoted or not), as written.</summary>
    private static string FirstToken(string command)
    {
        var s = command.TrimStart();
        if (s.StartsWith('"'))
        {
            var close = s.IndexOf('"', 1);
            return close < 0 ? s : s[..(close + 1)];
        }

        var space = s.IndexOf(' ');
        return space < 0 ? s : s[..space];
    }
}
