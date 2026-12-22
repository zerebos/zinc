namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the General section, in the order the window shows them.</summary>
    private static SettingDef[] GeneralSettings() =>
    [
        new("general", "Startup and exit", "window.save-state", "When Zinc starts", "", SettingKind.Choice)
            {
                SearchTerms = "restore session",
                Choices =
                [
                    new("Reopen windows", "always", "Restores workspaces, splits, tabs, and folders. Commands and terminal output aren't restored."),
                    new("Start fresh", "never"),
                ],
                Binding = Bind.Custom((c, v) => v switch
                {
                    true or "always" or "default" => c with { SaveState = true },
                    false or "never" => c with { SaveState = false },
                    _ => null,
                }, [Accepts.Choices]),
            },
        new("general", "Startup and exit", "window.quit-after-last-window-closed", "When the last window closes",
            "", SettingKind.Choice)
            {
                Choices =
                [
                    new("Automatic", null, "Zinc stays in the tray if the quick terminal is visible or its shortcut is available. Otherwise it quits."),
                    new("Quit", true),
                    new("Stay in the tray", false, "Click the tray icon to open a window."),
                ],
                Binding = Bind.Custom((c, v) => v is bool b ? c with { QuitAfterLastWindowClosed = b } : null, [Accepts.Bool]),
            },
        new("general", "Startup and exit", "window.launch-at-login", "When you sign in to Windows", "", SettingKind.Choice)
            {
                Choices =
                [
                    new("Don't start Zinc", "off"),
                    new("Start in the tray", "tray", "The quick terminal shortcut works without an open window."),
                    new("Open Zinc", "windows", "The \"When Zinc starts\" setting determines which windows open."),
                ],
                Binding = Bind.Custom((c, v) => v switch
                {
                    true => c with { LaunchAtLogin = LaunchAtLogin.Windows },
                    false => c with { LaunchAtLogin = LaunchAtLogin.Off },
                    string s when Config.TryMode<LaunchAtLogin>(s, out var login) => c with { LaunchAtLogin = login },
                    _ => null,
                }, [Accepts.Choices]),
            },
        new("general", "Closing", "window.confirm-close", "Ask before closing",
            "Applies when closing multiple tabs at once or interrupting a running command. Zinc uses shell integration to detect running commands.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ConfirmClose, (c, v) => c with { ConfirmClose = v }) },
        new("general", "Closing", "window.confirm-quit", "Ask before quitting",
            "Only when a command is running. This includes restarts for updates.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ConfirmQuit, (c, v) => c with { ConfirmQuit = v }) },
        new("general", "Windows integration", "window.explorer-menu", "Open in Zinc from File Explorer",
            "Right-click a folder or drive to open it in Zinc. On Windows 11, look under \"Show more options\".",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ExplorerMenu, (c, v) => c with { ExplorerMenu = v }) },
    ];
}
