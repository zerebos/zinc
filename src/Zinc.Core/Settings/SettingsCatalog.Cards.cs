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
}

/// <summary>
/// A card that Settings builds itself instead of from a <see cref="SettingDef"/>, because it shows something other than
/// one config.toml value. Its page shows it at the end of <see cref="Group"/>, which is null for a card above the page's
/// first group, and search finds it by its label and description. A card whose detail line shows a value (a path, a
/// reading) shows that value instead of <see cref="Description"/>, so that card's description is only for search.
/// </summary>
public sealed record SettingsCard(SettingsCardId Id, string Section, string? Group, string Label, string Description)
{
    /// <summary>The card's key among the window's cards. It starts with `card:`, which no setting's key does.</summary>
    public string Key => $"card:{Id}";
}

public static partial class SettingsCatalog
{
    /// <summary>The cards Settings builds itself, in the order their groups show them.</summary>
    public static IReadOnlyList<SettingsCard> Cards { get; } =
    [
        new(SettingsCardId.DefaultTerminal, "layout", "When you come back", "Default terminal app",
            "Programs that open a console outside a terminal (a script you double-click, Run, an installer) open in a Zinc tab."),
        new(SettingsCardId.DefaultProfile, "profiles", "Default", "Default profile",
            "Zinc uses this profile for new windows and workspaces. New tabs inside a pane reuse the current profile."),
        new(SettingsCardId.Environment, "terminal", "Shell", "Environment variables",
            "Zinc sets these for every program it starts. %NAME% uses a variable's value, as in PATH = %PATH%;C:\\tools. An empty value removes a variable."),
        new(SettingsCardId.ConfigFile, "about", null, "Config file", "The config.toml file that Zinc reads your settings from."),
        new(SettingsCardId.WelcomePage, "about", null, "Welcome page",
            "Asks the first-run questions again: how you work, colors and font, and the default shell."),
        new(SettingsCardId.SettingsBackup, "about", null, "Settings backup",
            "Save your settings, color schemes, shaders, and window layouts to a zip file."),
        new(SettingsCardId.DebugLogFile, "about", "Troubleshooting", "Debug log file", "The file the debug log writes to."),
        new(SettingsCardId.CrashLog, "about", "Troubleshooting", "Crash log", "The file Zinc writes a report to when something goes wrong."),
        new(SettingsCardId.Memory, "about", "Troubleshooting", "Memory", "How much memory Zinc and the programs it started use."),
    ];

    public static SettingsCard Card(SettingsCardId id) => Cards.First(c => c.Id == id);

    /// <summary>The cards at the end of <paramref name="group"/> on <paramref name="section"/>'s page, in order.</summary>
    public static IEnumerable<SettingsCard> CardsIn(string section, string? group) =>
        Cards.Where(c => c.Section == section && c.Group == group);
}
