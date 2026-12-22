using System.Globalization;
using System.Text;

namespace Zinc.Cli;

/// <summary>What zn's command line asks for: a request to send, help to print, or a usage error.</summary>
public sealed record CliParse(CliRequest? Request, bool Json = false, string? Help = null, string? Error = null);

/// <summary>
/// Parses zn commands and generates help from the same command definitions.
/// </summary>
public static class CliCommandLine
{
    private const string Targets = "terminal pane workspace window";

    private sealed record Verb(string Thing, string Name, string Summary, string Usage, string Options, string? Positional = null)
    {
        public string? Detail { get; init; }
        public string[] Examples { get; init; } = [];
    }

    private static readonly Dictionary<string, (string Syntax, string Description)> OptionHelp = new()
    {
        ["profile"] = ("--profile PROFILE", "Use a profile by name or ID"),
        ["cwd"] = ("--cwd DIR", "Start in this directory"),
        ["name"] = ("--name NAME", "Name the new workspace"),
        ["size"] = ("--size SIZE", "Set the new pane's share of the space (30% or 0.3)"),
        ["force"] = ("--force", "Close without asking, even if commands are running"),
        ["json"] = ("--json", "Print the result as JSON"),
        ["paste"] = ("--paste", "Send the text as a paste instead of typing it"),
        ["lines"] = ("--lines N", "Read the last N lines, including scrollback"),
        ["ansi"] = ("--ansi", "Include ANSI escape sequences for colors and styles"),
        ["to-pane"] = ("--to-pane N", "Move the terminal to pane N"),
        ["to-window"] = ("--to-window N|new", "Move to window N or use \"new\" to open a window"),
        ["command"] = ("-- PROGRAM ...", "Run a program instead of the profile's shell"),
    };

    private static readonly string[] Switches = ["json", "force", "paste", "ansi"];

    private static readonly Verb[] Verbs =
    [
        new("", "list", "List all windows, workspaces, panes, and terminals", "zn list", "json"),
        new("", "action", "Run a Zinc action by name", "zn action \"NAME [ARGS]\"", Targets, "action")
        {
            Examples = ["zn action \"zoom-in\""],
        },
        new("", "version", "Show the versions of zn and Zinc", "zn version", "json")
        {
            Detail = "If zn can't connect, it prints its own version as plain text and exits\nwith code 3, even with --json.",
        },
        new("window", "list", "List windows and workspace counts", "zn window list", "json"),
        new("window", "new", "Open a window", "zn window new", "profile cwd command"),
        new("window", "focus", "Bring a window to the front", "zn window focus", Targets),
        new("window", "close", "Close a window and all its workspaces", "zn window close", Targets + " force"),
        new("workspace", "list", "List workspaces and pane counts", "zn workspace list", "json window"),
        new("workspace", "new", "Open a workspace", "zn workspace new", Targets + " name profile cwd command")
        {
            Examples = ["zn workspace new --name Website", "zn workspace new --cwd . -- pwsh"],
        },
        new("workspace", "focus", "Switch to a workspace", "zn workspace focus", Targets),
        new("workspace", "close", "Close a workspace and all its terminals", "zn workspace close", Targets + " force"),
        new("workspace", "rename", "Rename a workspace", "zn workspace rename NAME", Targets, "name")
        {
            Detail = "Use \"\" to go back to the program's title.",
        },
        new("workspace", "color", "Set the workspace color", "zn workspace color COLOR", Targets, "color")
        {
            Detail = "Colors:\n  red, orange, yellow, green, teal, blue, purple, pink\n\n" +
                "  You can also use a hex color (#RRGGBB) or \"none\" to clear the color.",
            Examples = ["zn workspace color blue", "zn workspace color \"#ff8800\"", "zn workspace color none"],
        },
        new("workspace", "icon", "Set the workspace icon", "zn workspace icon NAME", Targets, "icon")
        {
            Detail = "Use \"none\" to go back to the profile's icon.",
        },
        new("workspace", "move", "Move a workspace to another window", "zn workspace move --to-window N|new", Targets + " to-window"),
        new("pane", "list", "List panes and terminal counts", "zn pane list", "json window workspace"),
        new("pane", "split", "Split a pane and open a terminal in the new pane", "zn pane split right|left|down|up",
            Targets + " profile cwd size command", "direction")
        {
            Examples = ["zn pane split right", "zn pane split down --size 30%", "zn pane split right --profile wsl:Fedora"],
        },
        new("pane", "focus", "Focus a pane", "zn pane focus", Targets),
        new("pane", "close", "Close a pane and all its terminals", "zn pane close", Targets + " force"),
        new("terminal", "list", "List terminal IDs, titles, folders, and profiles", "zn terminal list", "json window workspace pane"),
        new("terminal", "new", "Open a terminal in a new tab", "zn terminal new", Targets + " profile cwd command")
        {
            Detail = "If \"Tabs inside panes\" is off, Zinc opens a new workspace instead.",
        },
        new("terminal", "send", "Send text to a terminal", "zn terminal send TEXT|-", Targets + " paste", "text")
        {
            Detail = "Use \\r for Enter and \\e for Esc. Also accepts \\t, \\n, \\xHH, \\uHHHH and \\\\.\n" +
                "Use - to read stdin without interpreting escapes.\nPut -- before text that starts with a dash.",
            Examples = ["zn terminal send \"git status\\r\"", "zn terminal send -- \"--help\""],
        },
        new("terminal", "read", "Print the text on the terminal screen", "zn terminal read", Targets + " lines ansi")
        {
            Examples = ["zn terminal read --terminal 3", "zn terminal read --lines 100 --ansi"],
        },
        new("terminal", "title", "Set the tab title", "zn terminal title TITLE", Targets, "title")
        {
            Detail = "Use \"\" to go back to the program's title.",
        },
        new("terminal", "focus", "Switch to a terminal", "zn terminal focus", Targets),
        new("terminal", "move", "Move a terminal to another pane as a tab", "zn terminal move --to-pane N", Targets + " to-pane"),
        new("terminal", "close", "Close a terminal tab", "zn terminal close", Targets + " force"),
    ];

    // Outermost to innermost. TargetHelp uses this order to describe containment.
    private static readonly string[] Things = ["window", "workspace", "pane", "terminal"];

    private static readonly HashSet<string> KnownOptions = Verbs
        .SelectMany(v => v.Options.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(option => option != "command")
        .ToHashSet(StringComparer.Ordinal);

    public static readonly string[] Directions = ["right", "left", "down", "up"];

    /// <summary>Reads zn's arguments.</summary>
    public static CliParse Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || args[0] is "help" or "--help" or "-h" or "/?")
        {
            return new CliParse(null, Help: args.Count > 1 && Things.Contains(args[1]) ? ThingHelp(args[1]) : MainHelp());
        }

        var thing = Things.Contains(args[0]) ? args[0] : "";
        var at = thing.Length > 0 ? 1 : 0;
        if (thing.Length > 0 && (at >= args.Count || args[at] is "--help" or "-h" or "help"))
        {
            return new CliParse(null, Help: ThingHelp(thing));
        }

        var verbName = args[at];
        if (Verbs.FirstOrDefault(v => v.Thing == thing && v.Name == verbName) is not { } verb)
        {
            return thing.Length > 0
                ? Usage($"Unknown {thing} command \"{verbName}\".{Environment.NewLine}Run zn {thing} --help to see available commands.")
                : Usage($"Unknown command \"{verbName}\".{Environment.NewLine}Run zn --help to see available commands.");
        }

        var request = new CliRequest { Cmd = thing.Length > 0 ? $"{thing} {verb.Name}" : verb.Name };
        var allowed = verb.Options.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var json = false;
        string? positional = null;
        var literal = false; // after --, the text is taken as given, even "-"
        for (var i = at + 1; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg is "--help" or "-h")
            {
                return new CliParse(null, Help: VerbHelp(verb));
            }

            if (arg == "--")
            {
                if (verb.Positional is "text" or "title" or "name" && positional == null && i + 1 < args.Count)
                {
                    // Text that might look like an option: zn terminal send -- "--help".
                    positional = string.Join(' ', args.Skip(i + 1));
                    literal = true;
                    break;
                }

                if (!allowed.Contains("command"))
                {
                    return Usage($"{Name(verb)} doesn't accept a program after --.");
                }

                if (i + 1 >= args.Count)
                {
                    return Usage("Specify a program after --.");
                }

                request.CommandLine = Join(args.Skip(i + 1));
                break;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var name = arg[2..];
                string? value = null;
                if (name.IndexOf('=') is var eq and > 0)
                {
                    (name, value) = (name[..eq], name[(eq + 1)..]);
                }

                if (!allowed.Contains(name) || name == "command")
                {
                    var problem = KnownOptions.Contains(name)
                        ? $"{Name(verb)} doesn't accept --{name}."
                        : $"Unknown option --{name}.";
                    return Usage($"{problem}{Environment.NewLine}Run {Name(verb)} --help to see available options.");
                }

                if (Switches.Contains(name))
                {
                    if (value != null)
                    {
                        return Usage($"--{name} takes no value.");
                    }

                    _ = name switch
                    {
                        "json" => json = true,
                        "force" => request.Force = true,
                        "paste" => request.Paste = true,
                        _ => request.Ansi = true,
                    };
                    continue;
                }

                if (value == null)
                {
                    if (i + 1 >= args.Count)
                    {
                        return Usage($"--{name} needs a value.");
                    }

                    value = args[++i];
                }

                if (name is "terminal" or "pane" or "workspace" or "window" or "to-pane" or "lines" ||
                    name == "to-window" && value != "new")
                {
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
                    {
                        return Usage(name switch
                        {
                            "lines" => "--lines must be a positive integer.",
                            "to-window" => "--to-window requires a window ID or \"new\".",
                            _ => $"--{name} requires a positive integer ID. Run zn list to find IDs.",
                        });
                    }

                    _ = name switch
                    {
                        "terminal" => request.Terminal = number,
                        "pane" => request.Pane = number,
                        "workspace" => request.Workspace = number,
                        "window" => request.Window = number,
                        "to-pane" => request.ToPane = number,
                        "lines" => request.Lines = number,
                        _ => null,
                    };
                    if (name == "to-window")
                    {
                        request.ToWindow = value;
                    }

                    continue;
                }

                if (value.Length == 0)
                {
                    return Usage($"--{name} needs a value.");
                }

                switch (name)
                {
                    case "to-window":
                        request.ToWindow = value;
                        break;
                    case "profile":
                        request.Profile = value;
                        break;
                    case "cwd":
                        request.Cwd = value;
                        break;
                    case "name":
                        request.Name = value;
                        break;
                    case "size":
                        if (ParseSize(value) == null)
                        {
                            return Usage($"Invalid size \"{value}\". Use a value between 10% and 90% (or 0.1 and 0.9).");
                        }

                        request.Size = value;
                        break;
                }

                continue;
            }

            if (verb.Positional == null || positional != null)
            {
                return Usage($"Unexpected argument \"{arg}\".{Environment.NewLine}Run {Name(verb)} --help for usage.");
            }

            positional = arg;
        }

        switch (verb.Positional)
        {
            case "direction" when positional == null || !Directions.Contains(positional):
                return Usage(positional == null
                    ? "Missing split direction. Choose right, left, down, or up."
                    : $"Invalid split direction \"{positional}\". Choose right, left, down, or up.");
            case "direction":
                request.Direction = positional;
                break;
            case "action" when string.IsNullOrWhiteSpace(positional):
                return Usage("Missing action name. Try zn action \"zoom-in\".");
            case "action":
                request.Action = positional;
                break;
            case "text" when string.IsNullOrEmpty(positional):
                return Usage("Missing text. Provide text to send or use - to read from stdin.");
            case "text":
                request.Text = positional == "-" && !literal ? null : Unescape(positional); // "-" means zn reads stdin
                break;
            case "title" or "name" when positional == null:
                return Usage(verb.Positional == "name"
                    ? "Missing workspace name. Use \"\" to restore the program's title."
                    : "Missing tab title. Use \"\" to restore the program's title.");
            case "title":
                request.Title = positional;
                break;
            case "name":
                request.Name = positional;
                break;
            case "color" or "icon" when string.IsNullOrWhiteSpace(positional):
                return Usage(verb.Positional == "color"
                    ? "Missing workspace color. Run zn workspace color --help for available colors."
                    : "Missing icon name. Use \"none\" to restore the profile's icon.");
            case "color":
                request.Color = positional;
                break;
            case "icon":
                request.Icon = positional;
                break;
        }

        if (verb.Name == "move" && request.ToPane == null && request.ToWindow == null)
        {
            return Usage(thing == "terminal"
                ? "Specify a destination with --to-pane N. Run zn pane list to find pane IDs."
                : "Specify a destination with --to-window N or --to-window new.");
        }

        return new CliParse(request, json);
    }

    /// <summary>Whether this send reads its text from stdin (<c>zn terminal send -</c>).</summary>
    public static bool SendsStdin(CliRequest request) => request.Cmd == "terminal send" && request.Text == null;

    /// <summary>
    /// terminal send's escapes: <c>\r</c> (Enter), <c>\n</c>, <c>\t</c>, <c>\e</c> (Esc), <c>\xHH</c>, <c>\uHHHH</c>,
    /// <c>\\</c>. Anything else after a backslash stays as written.
    /// </summary>
    public static string Unescape(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\\' || i + 1 >= text.Length)
            {
                sb.Append(c);
                continue;
            }

            var next = text[i + 1];
            switch (next)
            {
                case 'r':
                    sb.Append('\r');
                    i++;
                    break;
                case 'n':
                    sb.Append('\n');
                    i++;
                    break;
                case 't':
                    sb.Append('\t');
                    i++;
                    break;
                case 'e':
                    sb.Append('\e');
                    i++;
                    break;
                case '\\':
                    sb.Append('\\');
                    i++;
                    break;
                case 'x' when Hex(text, i + 2, 2) is { } x:
                    sb.Append((char)x);
                    i += 3;
                    break;
                case 'u' when Hex(text, i + 2, 4) is { } u:
                    sb.Append((char)u);
                    i += 5;
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    private static int? Hex(string text, int start, int length) =>
        start + length <= text.Length &&
        int.TryParse(text.AsSpan(start, length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    /// <summary>A pane share such as "30%" or "0.3", between 10% and 90%, or null if the text isn't one.</summary>
    public static double? ParseSize(string text)
    {
        var percent = text.EndsWith('%');
        if (!double.TryParse(percent ? text[..^1] : text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        var share = percent || value > 1 ? value / 100 : value;
        return share is >= 0.1 and <= 0.9 ? share : null;
    }

    /// <summary>Arguments as one Windows command line, quoted the way programs read them back (CommandLineToArgvW).</summary>
    public static string Join(IEnumerable<string> args) => string.Join(' ', args.Select(Quote));

    private static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '"']) < 0)
        {
            return arg;
        }

        var sb = new StringBuilder("\"");
        var slashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                slashes++;
                continue;
            }

            // Backslashes before a quote are doubled, and the quote escaped; elsewhere they're literal.
            sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }

        return sb.Append('\\', slashes * 2).Append('"').ToString();
    }

    private static CliParse Usage(string error) => new(null, Error: error);

    private static string Name(Verb verb) => verb.Thing.Length > 0 ? $"zn {verb.Thing} {verb.Name}" : $"zn {verb.Name}";

    public static string MainHelp()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Control Zinc from the command line.");
        sb.AppendLine();
        sb.AppendLine("Usage: zn <group> <command> [options] [-- program]");
        sb.AppendLine("       zn <command> [options]");
        Table(sb, "Commands", Verbs.Where(v => v.Thing == "").Select(v => (v.Usage, v.Summary)));
        Table(sb, "Command groups", Things.Select(group =>
            ($"zn {group}", string.Join(" | ", Verbs.Where(v => v.Thing == group).Select(v => v.Name)))));
        Examples(sb, ["zn workspace new --name Website", "zn pane split right --size 30%", "zn terminal read --terminal 3"]);
        sb.AppendLine();
        sb.AppendLine("Targets:");
        sb.AppendLine("  By default, zn uses the terminal you run it from. Outside Zinc, it uses");
        sb.AppendLine("  the focused terminal in the last active window.");
        sb.AppendLine();
        sb.AppendLine("  Run zn list to find IDs. Choose one target. From highest to lowest");
        sb.AppendLine("  priority, the options are --terminal, --pane, --workspace, --window.");
        sb.AppendLine("  Only the highest-priority option applies. List commands combine filters.");
        sb.AppendLine();
        sb.AppendLine("Run zn <group> --help to see its commands.");
        sb.AppendLine("Run zn <group> <command> --help for details and options.");
        return sb.ToString();
    }

    public static string ThingHelp(string thing)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Manage {thing}s.");
        sb.AppendLine();
        sb.AppendLine($"Usage: zn {thing} <command> [options]");
        var prefix = $"zn {thing} ";
        Table(sb, "Commands", Verbs.Where(v => v.Thing == thing).Select(v => (v.Usage[prefix.Length..], v.Summary)));
        sb.AppendLine();
        sb.AppendLine($"Run zn {thing} <command> --help for details and options.");
        return sb.ToString();
    }

    private static string VerbHelp(Verb verb)
    {
        var sb = new StringBuilder();
        var options = verb.Options.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        sb.AppendLine($"{verb.Summary}.");
        if (verb.Name is "new" or "split")
        {
            sb.AppendLine("Prints the new terminal's ID.");
        }

        sb.AppendLine();
        sb.AppendLine($"Usage: {verb.Usage} [options]{(options.Contains("command") ? " [-- program]" : "")}");
        if (verb.Detail != null)
        {
            sb.AppendLine();
            sb.AppendLine(verb.Detail.ReplaceLineEndings());
        }

        if (verb.Name == "close")
        {
            sb.AppendLine();
            sb.AppendLine("With \"Ask before closing\" on, Zinc asks if it detects a running command.");
        }

        Table(sb, "Options", options.Where(o => !Things.Contains(o)).Select(o =>
            verb.Name == "version" && o == "json" ? ("--json", "Print only the Zinc app version as JSON") : OptionHelp[o]));
        var filters = verb.Name == "list";
        Table(sb, filters ? "Filters" : "Targets", options.Where(Things.Contains)
            .OrderByDescending(o => o == verb.Thing)
            .Select(o => ($"--{o} N", filters ? $"Only show results in {o} N" : TargetHelp(verb, o))));
        Examples(sb, verb.Examples);
        return sb.ToString();
    }

    // New workspaces go in a window, and new terminals go in a pane.
    private static string TargetHelp(Verb verb, string option)
    {
        var target = (verb.Thing, verb.Name) switch
        {
            ("workspace", "new") => "window",
            ("terminal", "new") => "pane",
            ("", "action") => "terminal",
            _ => verb.Thing,
        };
        var action = verb.Name switch
        {
            "split" => "Split",
            "close" => "Close",
            "move" => "Move",
            "rename" => "Rename",
            "read" => "Read from",
            "send" => "Send to",
            "new" => "Open in",
            _ => "Use",
        };
        if (target == option)
        {
            return $"{action} {option} N";
        }

        if (Array.IndexOf(Things, target) < Array.IndexOf(Things, option))
        {
            return $"{action} the {target} containing {option} N";
        }

        var state = target == "workspace" || option == "pane" ? "active" : "focused";
        return $"{action} the {state} {target} in {option} N";
    }

    private static void Table(StringBuilder sb, string title, IEnumerable<(string Syntax, string Description)> rows)
    {
        var entries = rows.ToArray();
        if (entries.Length == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.AppendLine($"{title}:");
        var width = entries.Max(row => row.Syntax.Length) + 2;
        foreach (var (syntax, description) in entries)
        {
            sb.AppendLine($"  {syntax.PadRight(width)}{description}");
        }
    }

    private static void Examples(StringBuilder sb, string[] examples)
    {
        if (examples.Length == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.AppendLine(examples.Length == 1 ? "Example:" : "Examples:");
        foreach (var example in examples)
        {
            sb.AppendLine($"  {example}");
        }
    }
}
