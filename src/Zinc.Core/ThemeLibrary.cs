namespace Zinc;

/// <summary>
/// Named color schemes, with the user's (a themes folder next to the config file) taking precedence over the ones
/// that ship with Zinc. Files use Ghostty's theme format (as iTerm2-Color-Schemes publishes it), which is
/// <c>key = value</c> lines, of which only the colors apply.
/// </summary>
public sealed class ThemeLibrary(string userFolder, string bundledFolder)
{
    /// <summary>Zinc's own scheme for dark mode, the same colors as <see cref="Terminal.TerminalTheme.Default"/>.</summary>
    public const string ZincScheme = "Lit Cell";

    /// <summary>Zinc's own scheme for light mode.</summary>
    public const string ZincLightScheme = "Lit Cell Light";

    /// <summary>
    /// Zinc's own pair, which is in force where no scheme is chosen, so the terminal follows Zinc's light or dark mode as
    /// the window does.
    /// </summary>
    public const string ZincPair = $"light:{ZincLightScheme},dark:{ZincScheme}";

    /// <summary>Whether <paramref name="value"/> is a pair of Zinc's own two schemes, which is what no value means.</summary>
    public static bool IsZincPair(string? value) =>
        value != null && TryParsePair(value, out var light, out var dark) &&
        light.Equals(ZincLightScheme, StringComparison.OrdinalIgnoreCase) && dark.Equals(ZincScheme, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The library for a config file, which looks in its folder's <c>themes</c>, then in <paramref name="bundledFolder"/>.
    /// </summary>
    public static ThemeLibrary For(string configPath, string bundledFolder) =>
        new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath)) ?? ".", "themes"), bundledFolder);

    public string UserFolder => userFolder;

    /// <summary>The schemes that come with Zinc.</summary>
    public string BundledFolder => bundledFolder;

    /// <summary>
    /// A theme that follows light and dark mode, written as Ghostty does:
    /// <c>"light:Catppuccin Latte,dark:Catppuccin Mocha"</c> (in either order, and a missing side uses
    /// the other). False for a plain scheme name.
    /// </summary>
    public static bool TryParsePair(string value, out string light, out string dark)
    {
        light = dark = "";
        string? l = null, d = null;
        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = part.IndexOf(':');
            var side = colon > 0 ? part[..colon].Trim().ToLowerInvariant() : "";
            if (side == "light")
            {
                l = part[(colon + 1)..].Trim();
            }
            else if (side == "dark")
            {
                d = part[(colon + 1)..].Trim();
            }
            else
            {
                return false; // a scheme's own name (they may contain neither ':' sides nor commas)
            }
        }

        if (string.IsNullOrEmpty(l) && string.IsNullOrEmpty(d))
        {
            return false;
        }

        light = string.IsNullOrEmpty(l) ? d! : l;
        dark = string.IsNullOrEmpty(d) ? l! : d;
        return true;
    }

    /// <summary>
    /// Whether a <c>colors.theme</c> value chooses <paramref name="scheme"/>, alone or as either side of a light/dark pair.
    /// </summary>
    public static bool Names(string value, string scheme) =>
        TryParsePair(value, out var light, out var dark)
            ? light.Equals(scheme, StringComparison.OrdinalIgnoreCase) || dark.Equals(scheme, StringComparison.OrdinalIgnoreCase)
            : value.Equals(scheme, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A light scheme to pair with <paramref name="dark"/>. That's its obvious counterpart where the
    /// collection has one ("Catppuccin Mocha" → "Catppuccin Latte", "Solarized Dark" → "Solarized
    /// Light", "Tokyo Night" → "Tokyo Night Day", "Rose Pine" → "Rose Pine Dawn", "Lit Cell" → "Lit Cell
    /// Light"). For Zinc's own colors (null) it's Lit Cell Light, and otherwise Catppuccin Latte.
    /// </summary>
    public static string? LightCounterpart(string? dark, IReadOnlyList<string> names)
    {
        string? Named(string name) => names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (dark != null)
        {
            foreach (var (from, to) in new[] { ("Mocha", "Latte"), ("Macchiato", "Latte"), ("Frappe", "Latte"), ("Frappé", "Latte"),
                         ("Dark", "Light"), ("Night", "Day"), ("Moon", "Dawn"), ("Storm", "Day"), ("Black", "White") })
            {
                if (dark.Contains(from, StringComparison.OrdinalIgnoreCase) &&
                    Named(dark.Replace(from, to, StringComparison.OrdinalIgnoreCase)) is { } swapped)
                {
                    return swapped;
                }
            }

            foreach (var suffix in new[] { " Light", " Day", " Dawn" })
            {
                if (Named(dark + suffix) is { } added)
                {
                    return added;
                }
            }
        }

        return (dark == null ? Named(ZincLightScheme) : null) ?? Named("Catppuccin Latte") ?? names.FirstOrDefault();
    }

    /// <summary>The scheme in force for <paramref name="value"/> (a name, or a light/dark pair) in <paramref name="scheme"/> mode.</summary>
    public static string Resolve(string value, Zinc.Ghostty.ColorScheme scheme) =>
        TryParsePair(value, out var light, out var dark) ? (scheme == Zinc.Ghostty.ColorScheme.Light ? light : dark) : value;

    private IEnumerable<string> Folders => [userFolder, bundledFolder];

    /// <summary>Every scheme's name, sorted. A user's scheme hides a bundled one of the same name.</summary>
    public IReadOnlyList<string> Names() =>
        Folders.SelectMany(Files)
            .Select(f => Path.GetFileName(f))
            .DistinctBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// A folder's scheme files, or none if it's missing or can't be read (a scheme folder isn't worth failing over).
    /// </summary>
    private static IReadOnlyList<string> Files(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.GetFiles(folder).Where(f => !IsDocument(Path.GetFileName(f))).ToArray() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"themes: couldn't list {folder}: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// Whether a file beside the schemes is a license or a readme (the bundled folder's <c>LICENSE.txt</c>), which isn't
    /// a scheme. Scheme files have no extension.
    /// </summary>
    private static bool IsDocument(string fileName) =>
        fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>Scheme <paramref name="name"/>'s file in one folder, or null.</summary>
    private static string? In(string folder, string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        // Return the file's own spelling, because the file system also finds "Dracula" when asked for "dracula" and a
        // path built from the name would keep the spelling as asked.
        return File.Exists(Path.Combine(folder, name))
            ? Files(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>Whether scheme <paramref name="name"/> is the user's (a file in their themes folder, maybe a copy of a bundled one).</summary>
    public bool IsUsers(string name) => In(userFolder, name) != null;

    /// <summary>Whether the user's scheme <paramref name="name"/> stands in for a bundled one of that name.</summary>
    public bool ReplacesBundled(string name) => IsUsers(name) && In(bundledFolder, name) != null;

    /// <summary>
    /// The file to edit for scheme <paramref name="name"/>. That's the user's, or else a copy of the bundled
    /// one made in their themes folder, which then stands in for it everywhere it's used. Null if
    /// there's no such scheme.
    /// </summary>
    public string? Customize(string name)
    {
        if (In(userFolder, name) is { } own)
        {
            return own;
        }

        if (In(bundledFolder, name) is not { } bundled)
        {
            return null;
        }

        Directory.CreateDirectory(userFolder);
        var copy = Path.Combine(userFolder, Path.GetFileName(bundled));
        File.Copy(bundled, copy);
        return copy;
    }

    /// <summary>
    /// Why <paramref name="name"/> can't be a new scheme's name (it's empty, it's taken, it has a character a file
    /// name can't have, or it ends like a document that the list leaves out), or null.
    /// </summary>
    public string? NameProblem(string name)
    {
        name = name.Trim();
        if (name.Length == 0)
        {
            return "Give the scheme a name.";
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains(':') || name.Contains(','))
        {
            return "A name can't have \\ / : * ? \" < > | or a comma.";
        }

        if (IsDocument(name))
        {
            return "A name can't end in .txt or .md.";
        }

        return Find(name) != null ? $"There's a scheme called \"{name}\" already." : null;
    }

    /// <summary>
    /// A new scheme of the user's, <paramref name="name"/>, starting as a copy of scheme
    /// <paramref name="from"/>. Returns its file, or null if the name won't do or there's no such scheme.
    /// </summary>
    public string? Create(string name, string from)
    {
        name = name.Trim();
        if (NameProblem(name) != null || Find(from) is not { } source)
        {
            return null;
        }

        Directory.CreateDirectory(userFolder);
        var file = Path.Combine(userFolder, name);
        File.WriteAllText(file, $"# {name}, made from {from}{Environment.NewLine}" + File.ReadAllText(source));
        return file;
    }

    /// <summary>Deletes one of the user's own schemes (not a copy of a bundled one, which <see cref="BackToOriginal"/> removes).</summary>
    public void Delete(string name)
    {
        if (!ReplacesBundled(name) && In(userFolder, name) is { } own)
        {
            File.Delete(own);
        }
    }

    /// <summary>Removes the user's copy of a bundled scheme, so the bundled one is used again.</summary>
    public void BackToOriginal(string name)
    {
        if (ReplacesBundled(name) && In(userFolder, name) is { } own)
        {
            File.Delete(own);
        }
    }

    /// <summary>
    /// The file for scheme <paramref name="name"/> (the user's first, with names matched case-insensitively), or null.
    /// </summary>
    public string? Find(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || IsDocument(name))
        {
            return null;
        }

        foreach (var folder in Folders)
        {
            var candidate = Path.Combine(folder, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            // Case-insensitive fallback (the collection's names are mixed case).
            if (Files(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)) is { } match)
            {
                return match;
            }
        }

        return null;
    }

    /// <summary><paramref name="config"/> with scheme <paramref name="name"/>'s colors, or null if there's no such scheme.</summary>
    public Config? Apply(Config config, string name)
    {
        if (Find(name) is not { } file)
        {
            return null;
        }

        try
        {
            // One scheme, whatever came before, so its colors replace the theme's instead of adding to them.
            return ApplyFile(config with { Theme = Zinc.Terminal.TerminalTheme.SchemeBase }, file) with { PairedDark = null };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"themes: couldn't read {file}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Applies a scheme file's colors.</summary>
    public static Config ApplyFile(Config config, string file)
    {
        foreach (var raw in File.ReadLines(file))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=');
            if (line.StartsWith('#') || eq < 1)
            {
                continue;
            }

            if (ApplySchemeKey(config, line[..eq].Trim(), line[(eq + 1)..].Trim()) is { } next)
            {
                config = next;
            }
        }

        return config;
    }

    /// <summary>
    /// One color of a Ghostty-format scheme (<c>background = #1e1e2e</c>, <c>palette = 1=#ac4242</c>) applied to
    /// <paramref name="config"/>'s theme. Null for any other key, or a value that doesn't parse.
    /// </summary>
    public static Config? ApplySchemeKey(Config config, string key, string value)
    {
        var theme = config.Theme;
        if (key == "palette")
        {
            return Config.TryPaletteEntry(value, out var index, out var entry)
                ? config with { Theme = theme with { Palette = new Dictionary<int, Zinc.Ghostty.GhosttyColorRgb>(theme.Palette) { [index] = entry } } }
                : null;
        }

        if (!Config.TryColor(value, out var c))
        {
            return null;
        }

        return key switch
        {
            "background" => config with { Theme = theme with { Background = c } },
            "foreground" => config with { Theme = theme with { Foreground = c } },
            "cursor-color" => config with { Theme = theme with { Cursor = c } },
            "cursor-text" => config with { Theme = theme with { CursorText = c } },
            "selection-background" => config with { Theme = theme with { SelectionBackground = c } },
            "selection-foreground" => config with { Theme = theme with { SelectionForeground = c } },
            _ => null,
        };
    }
}
