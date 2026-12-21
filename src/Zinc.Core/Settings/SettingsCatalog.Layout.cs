namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the Layout section, in the order the window shows them.</summary>
    private static SettingDef[] LayoutSettings() =>
    [
        new("layout", "Workspaces", "window.workspace-tabs", "Workspaces", "Applies to new windows.", SettingKind.Choice)
            {
                Choices = [new("Along the top", "top"), new("In a sidebar", "left")],
                Binding = Bind.Enum<WorkspaceTabs>((c, v) => c with { WorkspaceTabs = v }),
            },
        new("layout", "Workspaces", "window.sidebar", "Sidebar", "Applies only when \"Workspaces\" is \"In a sidebar\".", SettingKind.Choice)
            {
                Choices = [new("Full", "full"), new("Icons only", "rail"), new("Auto-hide", "auto-hide", "Move the pointer to the left edge of the window to show the sidebar.")],
                Binding = Bind.Enum<SidebarMode>((c, v) => c with { Sidebar = v }),
            },
        new("layout", "Workspaces", "window.title-bar", "Title bar", "Applies only when \"Workspaces\" is \"In a sidebar\".", SettingKind.Choice)
            {
                Choices = [new("Shown", "show"), new("Auto-hide", "auto-hide", "Move the pointer to the top of the window to show the title bar.")],
                Binding = Bind.Enum<TitleBarMode>((c, v) => c with { TitleBar = v }),
            },
        new("layout", "Workspaces", "window.new-workspace-page", "Start page for new workspaces",
            "Choose a profile, folder, and workspace name, or press Enter to start with the default profile.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.NewWorkspacePage, (c, v) => c with { NewWorkspacePage = v }) },
        new("layout", "Workspaces", "window.workspace-colors", "Automatic workspace colors", "",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("None", "off"),
                    new("By folder", "folder", "Workspaces with the same folder get the same color."),
                    new("Cycle through colors", "cycle"),
                ],
                Binding = Bind.Enum<Panes.WorkspaceColorMode>((c, v) => c with { WorkspaceColors = v }),
            },
        new("layout", "Panes", "window.start-in", "Starting folder for new tabs and splits",
            "When \"Tabs inside panes\" is off, this only affects splits.",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Current folder", "current", "Splits start in the current folder. New tabs use the workspace folder if set, otherwise the current folder."),
                    new("Profile's starting folder", "profile", "New tabs and splits use the workspace folder if set. Otherwise they use the profile's starting folder."),
                ],
                Binding = Bind.Enum<Terminal.NewTerminalFolder>((c, v) => c with { StartIn = v }),
            },
        new("layout", "Panes", "window.pane-tabs", "Tabs inside panes", "New tabs open in the focused pane. Turn this off to open a new workspace instead.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.PaneTabs, (c, v) => c with { PaneTabs = v }) },
        new("layout", "Panes", "window.pane-tabs-as", "Show pane tabs as", "Applies only while \"Tabs inside panes\" is on.", SettingKind.Choice)
            {
                Choices =
                [
                    new("Tabs", "tabs", "As space runs out, tabs shrink to icons and then move into a menu."),
                    new("A menu", "menu", "Click the count next to the current tab (like \"2 of 5\") to switch tabs. Keyboard shortcuts still work."),
                ],
                Binding = Bind.Enum<PaneTabsAs>((c, v) => c with { PaneTabsAs = v }),
            },
        new("layout", "Panes", "window.pane-headers", "Pane headers", "Shows the pane title or tabs above the terminal.", SettingKind.Choice)
            {
                Choices =
                [
                    new("Automatic", "auto", "Headers appear when you split the workspace or open a second tab in a pane."),
                    new("With several tabs", "with-tabs", "Requires \"Tabs inside panes\"."),
                    new("Always", "always"),
                    new("Never", "never"),
                ],
                Binding = Bind.Enum<PaneHeaders>((c, v) => c with { PaneHeaders = v }),
            },
        new("layout", "Panes", "window.pane-header-buttons", "Header buttons", "Controls when the split, maximize, and other pane buttons appear.",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Always", "always"),
                    new("Focused pane", "focused", "Hover over another pane's header to see its buttons too."),
                    new("On hover", "hover",
                        "With touch or a pen, use the command palette or the pane's right-click menu."),
                    new("Hide", "hide"),
                ],
                Binding = Bind.Enum<PaneHeaderButtons>((c, v) => c with { PaneHeaderButtons = v }),
            },
        new("layout", "Panes", "window.pane-gap", "Gap between panes",
            "Set the gap to 0 to replace rounded cards with a thin divider.", SettingKind.Number)
            {
                Unit = "px", Minimum = 0, Maximum = 32, Step = 1,
                Binding = Bind.Number(c => c.PaneGap, (c, v) => c with { PaneGap = (int)v }, whole: true),
            },
        new("layout", "Panes", "window.pane-gap-edges", "Gap at the workspace edges",
            "Keeps the outer edges in place when you split a pane. Requires \"Gap between panes\" above 0.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.PaneGapEdges, (c, v) => c with { PaneGapEdges = v }) },
        new("layout", "Panes", "window.pane-focus", "Pane focus indicator", "",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Ring", "ring", "Outlines the focused pane in the accent color."),
                    new("Tab accent", "tab-accent", "Adds a line in the accent color along the top of the focused pane."),
                    new("None", "none",
                        "Dimming is the only focus indicator left. Setting \"Unfocused panes\" to 1 turns that off too."),
                ],
                Binding = Bind.Enum<PaneFocus>((c, v) => c with { PaneFocus = v }),
            },
        new("layout", "Panes", "window.pane-animations", "Pane animations",
            "Panes slide into place when you split, close, maximize, or move them. Requires \"Animation effects\" in Windows Settings.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.PaneAnimations, (c, v) => c with { PaneAnimations = v }) },
        new("layout", "Panes", "window.pane-resize-step", "Resize step",
            "Each resize shortcut moves the divider by this percentage of the split's width or height.", SettingKind.Number)
            {
                Unit = "%", Minimum = 1, Maximum = 50, Step = 1,
                Binding = Bind.Number(c => c.PaneResizeStep * 100, (c, v) => c with { PaneResizeStep = v / 100 }),
            },
        new("layout", "Panes", "window.unfocused-pane-opacity", "Unfocused panes",
            "Lower values dim unfocused panes. Set this to 1 to turn off dimming.", SettingKind.Number)
            {
                Minimum = 0.15, Maximum = 1, Step = 0.05,
                Binding = Bind.Number(c => c.UnfocusedPaneOpacity, (c, v) => c with { UnfocusedPaneOpacity = v }, clamp: true),
            },
        new("layout", "Panes", "window.unfocused-pane-fill", "Dimming color", "Unfocused panes fade toward this color.", SettingKind.Color)
            { Placeholder = "The pane's background", Binding = Bind.Color((c, v) => c with { UnfocusedPaneFill = v }) },
        new("layout", "Panes", "window.divider-color", "Divider color", "Only visible when \"Gap between panes\" is 0.", SettingKind.Color)
            { Placeholder = "Zinc's grey", Binding = Bind.Color((c, v) => c with { DividerColor = v }) },
        new("layout", "Startup and exit", "window.save-state", "When Zinc starts", "", SettingKind.Choice)
            {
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
        new("layout", "Startup and exit", "window.quit-after-last-window-closed", "When the last window closes",
            "", SettingKind.Choice)
            {
                Choices =
                [
                    new("Automatic", null, "Zinc stays in the tray if you've set a quick terminal shortcut. Otherwise it quits."),
                    new("Quit", true),
                    new("Stay in the tray", false, "Click the tray icon to open a window."),
                ],
                Binding = Bind.Custom((c, v) => v is bool b ? c with { QuitAfterLastWindowClosed = b } : null, [Accepts.Bool]),
            },
        new("layout", "Startup and exit", "window.launch-at-login", "When you sign in to Windows", "", SettingKind.Choice)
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
        new("layout", "Windows integration", "window.explorer-menu", "Open in Zinc from File Explorer",
            "Right-click a folder or drive to open it in Zinc. On Windows 11, look under \"Show more options\".",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ExplorerMenu, (c, v) => c with { ExplorerMenu = v }) },
        new("layout", "Closing", "window.confirm-close", "Ask before closing",
            "Applies when closing multiple tabs at once or interrupting a running command. Zinc uses shell integration to detect running commands.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ConfirmClose, (c, v) => c with { ConfirmClose = v }) },
        new("layout", "Closing", "window.confirm-quit", "Ask before quitting",
            "Only when a command is running. This includes restarts for updates.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ConfirmQuit, (c, v) => c with { ConfirmQuit = v }) },
    ];
}
