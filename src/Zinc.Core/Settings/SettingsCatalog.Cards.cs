namespace Zinc.Settings;

/// <summary>The cards that Settings builds itself instead of from a setting (<see cref="SettingsCatalog.Cards"/>).</summary>
public enum SettingsCardId
{
    DefaultTerminal,
    DefaultProfile,
    Environment,
    ConfigFile,
    WelcomePage,
    SettingsBackup,
    DebugLogFile,
    CrashLog,
    Memory,
    Benchmark,
}

/// <summary>
/// A card that Settings builds itself instead of from a <see cref="SettingDef"/>, because it shows something other than
/// one config.toml value. Its page shows it at the end of <see cref="Group"/>, which is null for a card above the page's
/// first group, and search finds it by its label and description. A card whose detail line shows a value (a path, a
/// reading) shows that value instead of <see cref="Description"/>, so that card's description is only for search.
/// </summary>
public sealed record SettingsCard(SettingsCardId Id, string Section, string? Group, string Label, string Description)
{
    /// <summary>Extra words for search, including actions that appear only on buttons.</summary>
    public string SearchTerms { get; init; } = "";

    /// <summary>The card's key among the window's cards. It starts with `card:`, which no setting's key does.</summary>
    public string Key => $"card:{Id}";
}

public static partial class SettingsCatalog
{
    /// <summary>The cards Settings builds itself, in the order their groups show them.</summary>
    public static IReadOnlyList<SettingsCard> Cards { get; } =
    [
        new(SettingsCardId.DefaultTerminal, "general", "Windows integration", "Default terminal app",
            "Open console programs in Zinc when you launch them from File Explorer, the Run dialog, or an installer."),
        new(SettingsCardId.DefaultProfile, "profiles", "Default", "Default profile",
            "New windows and workspaces use this profile. New tabs inside a pane reuse the current profile."),
        new(SettingsCardId.Environment, "terminal", "Shell", "Environment variables",
            "Zinc sets these for every program it starts. %NAME% uses a variable's value, as in PATH = %PATH%;C:\\tools. An empty value removes a variable."),
        new(SettingsCardId.ConfigFile, "general", "Configuration", "Config file", "Open config.toml in an editor or show it in File Explorer."),
        new(SettingsCardId.SettingsBackup, "general", "Configuration", "Settings backup",
            "Save your settings, color schemes, shaders, and any saved window layout to a zip file.") { SearchTerms = "export import" },
        new(SettingsCardId.WelcomePage, "general", "Configuration", "Welcome page",
            "Revisit your layout, colors, font, default profile, and command notifications."),
        new(SettingsCardId.DebugLogFile, "advanced", "Troubleshooting", "Debug log file", "Copy the log for a bug report, clear it, or open its folder."),
        new(SettingsCardId.CrashLog, "advanced", "Troubleshooting", "Crash log", "Find crash reports in File Explorer."),
        new(SettingsCardId.Memory, "advanced", "Troubleshooting", "Memory usage", "Measure memory use by Zinc and its child processes."),
        new(SettingsCardId.Benchmark, "advanced", "Troubleshooting", "Drawing benchmark",
            "Select \"Compare with software rendering\" to repeat the tests on the CPU.") { SearchTerms = "run" },
    ];

    public static SettingsCard Card(SettingsCardId id) => Cards.First(c => c.Id == id);

    public static bool MatchesSearch(SettingsCard card, IEnumerable<string> words)
    {
        var section = Sections.First(s => s.Id == card.Section).Title;
        var text = $"{section} {card.Group} {card.Label} {card.Description} {card.SearchTerms}";
        return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The cards at the end of <paramref name="group"/> on <paramref name="section"/>'s page, in order.</summary>
    public static IEnumerable<SettingsCard> CardsIn(string section, string? group) =>
        Cards.Where(c => c.Section == section && c.Group == group);
}
