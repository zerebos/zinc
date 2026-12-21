namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the About section, in the order the window shows them.</summary>
    private static SettingDef[] AboutSettings() =>
    [
        new("about", "Updates", "updates.check", "Check for updates automatically",
            "Zinc checks daily and downloads updates in the background. Updates install when you quit or restart Zinc.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.UpdateCheck, (c, v) => c with { UpdateCheck = v }) },
        new("about", "Troubleshooting", "debug.logging", "Debug log",
            "For a bug report, turn this on, reproduce the problem, then choose \"Copy log\".",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.Logging, (c, v) => c with { Logging = v }) },
    ];
}
