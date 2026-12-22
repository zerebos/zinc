using System.Globalization;
using Zinc.Panes;

namespace Zinc.Input;

/// <summary>One way to invoke an action that takes an argument ("Right" for split), or the action itself.</summary>
public sealed record ActionVariant(string Label, ActionInvocation Invocation);

/// <summary>
/// Every action by name: what the <c>[keys]</c> table binds, what the command palette shows,
/// and what the reference export lists. An action is a name plus at most one argument, written as one
/// string: <c>"split right"</c>, <c>"go-to-workspace 3"</c>, <c>"new-tab wsl:Fedora"</c>.
/// </summary>
public static class Actions
{
    private enum Arg
    {
        None,
        Direction,

        /// <summary>1-based workspace number, or "last".</summary>
        Workspace,

        /// <summary>Optional: a profile id, or its 1-based position in the menu.</summary>
        OptionalProfile,

        /// <summary>Optional: "if-selection".</summary>
        CopyMode,

        /// <summary>Optional: "rail" or "auto-hide" (toggled with full). Without one, the modes cycle.</summary>
        OptionalSidebarMode,

        /// <summary>"previous" or "next".</summary>
        PromptDirection,
    }

    private sealed record Definition(string Name, TerminalAction Action, Arg Arg, string Title, string Description);

    private static readonly Definition[] Definitions =
    [
        new("copy", TerminalAction.Copy, Arg.CopyMode, "Copy",
            "Copy the selection. Use \"copy if-selection\" to pass the shortcut to the program when nothing is selected."),
        new("copy-formatted", TerminalAction.CopyFormatted, Arg.None, "Copy with formatting",
            "Copy the selected text with its colors and formatting."),
        new("paste", TerminalAction.Paste, Arg.None, "Paste", "Paste text from the clipboard."),
        new("find", TerminalAction.Find, Arg.None, "Find", "Search the terminal's text, including scrollback."),
        new("zoom-in", TerminalAction.ZoomIn, Arg.None, "Zoom in", "Zoom in one step (for example, from 110% to 120%)."),
        new("zoom-out", TerminalAction.ZoomOut, Arg.None, "Zoom out", "Zoom out one step (for example, from 110% to 100%)."),
        new("reset-zoom", TerminalAction.ZoomReset, Arg.None, "Reset zoom", "Return to the configured font size (100%)."),
        new("scroll-page-up", TerminalAction.ScrollPageUp, Arg.None, "Scroll page up", "Scroll up one page."),
        new("scroll-page-down", TerminalAction.ScrollPageDown, Arg.None, "Scroll page down", "Scroll down one page."),
        new("scroll-to-top", TerminalAction.ScrollToTop, Arg.None, "Scroll to top", "Scroll to the oldest line in scrollback."),
        new("scroll-to-bottom", TerminalAction.ScrollToBottom, Arg.None, "Scroll to bottom", "Return to the latest output."),
        new("jump-to-prompt", TerminalAction.JumpToPrompt, Arg.PromptDirection, "Jump to prompt",
            "Jump to the previous or next shell prompt. Without prompt marks from shell integration, scroll one line instead."),
        new("select-output", TerminalAction.SelectOutput, Arg.None, "Select command output",
            "Select the last command's output. When scrolled up, use the command at the top of the view instead. Requires shell integration."),
        new("copy-output", TerminalAction.CopyOutput, Arg.None, "Copy command output",
            "Copy the last command's output. When scrolled up, use the command at the top of the view instead. Requires shell integration."),
        new("new-tab", TerminalAction.NewTab, Arg.OptionalProfile, "New tab",
            "Open a tab in the focused pane. By default it uses the current profile. Turn off \"Tabs inside panes\" to open a new workspace instead."),
        new("new-workspace", TerminalAction.NewWorkspace, Arg.None, "New workspace",
            "Show the start page for a new workspace. If it's turned off, open the workspace with the default profile."),
        new("new-window", TerminalAction.NewWindow, Arg.None, "New window",
            "Open a window with the workspace start page. If it's turned off, open the default profile instead."),
        new("reopen-workspace", TerminalAction.ReopenWorkspace, Arg.None, "Reopen closed workspace",
            "Reopen the last workspace you closed, including its tabs, splits, and folders."),
        new("reopen-window", TerminalAction.ReopenWindow, Arg.None, "Reopen closed window",
            "Reopen the last window you closed in its original position, along with its workspaces, tabs, splits, and folders."),
        new("duplicate-tab", TerminalAction.DuplicateTab, Arg.None, "Duplicate tab",
            "Open a new tab with the same launch command as the focused tab."),
        new("close-tab", TerminalAction.CloseTab, Arg.None, "Close tab",
            "Close the focused tab. If it's the last tab in a pane, the pane closes too."),
        new("next-tab", TerminalAction.NextTab, Arg.None, "Next tab",
            "Go to the next tab in this pane. If there's only one tab, go to the next workspace."),
        new("previous-tab", TerminalAction.PreviousTab, Arg.None, "Previous tab",
            "Go to the previous tab in this pane. If there's only one tab, go to the previous workspace."),
        new("go-to-workspace", TerminalAction.SwitchToTab, Arg.Workspace, "Go to workspace", "Switch to a workspace by position."),
        new("split", TerminalAction.SplitPane, Arg.Direction, "Split",
            "Open a new pane in the chosen direction using the focused tab's profile."),
        new("duplicate-pane", TerminalAction.DuplicatePane, Arg.None, "Duplicate pane",
            "Open a pane with the focused tab's launch command. Wide panes split to the right and tall panes split down."),
        new("focus", TerminalAction.MoveFocus, Arg.Direction, "Focus pane",
            "Move keyboard focus to the neighboring pane in the chosen direction."),
        new("resize", TerminalAction.ResizePane, Arg.Direction, "Resize pane",
            "Move the focused pane's divider by one step. You can change the step size in Settings > Layout > Pane behavior."),
        new("maximize-pane", TerminalAction.MaximizePane, Arg.None, "Maximize pane",
            "Fill the workspace with the focused pane. Repeat the action or focus another pane to bring the others back."),
        new("close-pane", TerminalAction.CloseGroup, Arg.None, "Close pane",
            "Close the pane and all its tabs. With \"Ask before closing\" on, Zinc asks first if there are multiple tabs or a command is running."),
        new("profile-menu", TerminalAction.OpenNewTabMenu, Arg.None, "Profile menu", "Open the list of profiles to start a new terminal."),
        new("command-palette", TerminalAction.OpenCommandPalette, Arg.None, "Command palette",
            "Search for a command, profile, or workspace."),
        new("tab-switcher", TerminalAction.TabSwitcher, Arg.None, "Go to tab…",
            "Find a tab by title, workspace, folder, or running command. Typing \"@\" in the command palette opens the same list."),
        new("next-attention", TerminalAction.NextAttention, Arg.None, "Next tab needing attention",
            "Jump to a tab marked with a dot. Zinc checks for program errors first, then failed commands, bells, notifications, and finished commands."),
        new("toggle-sidebar", TerminalAction.ToggleSidebar, Arg.OptionalSidebarMode, "Toggle sidebar",
            "Cycle through all three sidebar modes. Use \"rail\" (icons only) or \"auto-hide\" to switch between that mode and the full sidebar. Requires the sidebar layout."),
        new("toggle-title-bar", TerminalAction.ToggleTitleBar, Arg.None, "Toggle title bar",
            "Switch between showing the title bar and hiding it automatically. Requires the sidebar layout."),
        new("focus-mode", TerminalAction.FocusMode, Arg.None, "Focus mode",
            "Auto-hide the sidebar and title bar together. Repeat to restore their previous settings. Requires the sidebar layout."),
        new("reload-config", TerminalAction.ReloadConfig, Arg.None, "Reload config", "Reload settings from config.toml."),
        new("open-settings", TerminalAction.OpenSettings, Arg.None, "Settings", "Open Settings."),
        new("quit", TerminalAction.Quit, Arg.None, "Quit Zinc", "Close every window and exit."),
        new("quit-fresh", TerminalAction.QuitFresh, Arg.None, "Quit without saving windows",
            "Quit Zinc and start with a fresh window next time, even if you usually reopen windows."),
    ];

    /// <summary>Unbinds a chord in <c>[keys]</c>.</summary>
    public const string None = "none";

    /// <summary>Every action name, with what its argument is and does (for docs and errors).</summary>
    public static IEnumerable<(string Name, string Description)> All => Definitions.Select(d => (d.Name, d.Description));

    /// <summary>
    /// Every action in registry order, for the reference export: its name, title, description, category, and what its
    /// argument is (null for none). An argument named "optional-…" can be left out.
    /// </summary>
    internal static IEnumerable<(string Name, string Title, string Description, string Category, string? Argument)> Families =>
        Definitions.Select(d => (d.Name, d.Title, d.Description, CategoryOf.GetValueOrDefault(d.Name, "Zinc"),
            d.Arg == Arg.None ? null : TypeOf(d.Arg, d.Name).Name));

    /// <summary>
    /// What each kind of argument takes, for the reference export: the fixed words, in the order a person would list
    /// them, and any free-form value in words. An optional argument can be left out. <see cref="Parse"/> and
    /// <see cref="Variants"/> read their words from the same list, so the export can't miss one.
    /// </summary>
    internal static IReadOnlyList<(string Name, IReadOnlyList<string> Values, bool Optional, string? Text)> Arguments =>
        [.. ArgumentTypes.Select(t => (t.Name, (IReadOnlyList<string>)[.. t.Values.Select(v => v.Word)], t.Optional, t.Text))];

    // Each fixed word carries the label Settings shows for it, so a word can't be added without one.
    private static readonly (Arg Arg, string Name, (string Word, string Label)[] Values, bool Optional, string? Text)[] ArgumentTypes =
    [
        (Arg.Direction, "direction", [("right", "Right"), ("down", "Down"), ("left", "Left"), ("up", "Up")], false, null),
        (Arg.Workspace, "workspace", [("last", "The last one")], false, "A workspace number (starting at 1) or last"),
        (Arg.OptionalProfile, "optional-profile", [], true, "A profile ID or menu position (starting at 1)"),
        (Arg.CopyMode, "copy-mode", [("if-selection", "Only when text is selected")], true, null),
        (Arg.OptionalSidebarMode, "optional-sidebar-mode", [("rail", "Icons only"), ("auto-hide", "Auto-hide")], true, null),
        (Arg.PromptDirection, "prompt-direction", [("previous", "Previous"), ("next", "Next")], false, null),
    ];

    private static (Arg Arg, string Name, (string Word, string Label)[] Values, bool Optional, string? Text) TypeOf(Arg arg, string action) =>
        ArgumentTypes.FirstOrDefault(t => t.Arg == arg) is { Name: not null } type
            ? type
            : throw new InvalidOperationException($"{action}: its argument kind {arg} isn't in ArgumentTypes");

    private static IEnumerable<string> Words(Arg arg) => TypeOf(arg, arg.ToString()).Values.Select(v => v.Word);

    /// <summary>The fixed words of <paramref name="arg"/> as Variants lists them, label first.</summary>
    private static IEnumerable<(string Label, string Arg)> Fixed(Arg arg) => TypeOf(arg, arg.ToString()).Values.Select(v => (v.Label, v.Word));

    /// <summary>The word in <paramref name="arg"/>'s fixed list that matches <paramref name="text"/> in any case, spelled as the list spells it, or null when none does.</summary>
    private static string? Word(Arg arg, string text) => Words(arg).FirstOrDefault(w => w.Equals(text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Every action that needs no argument, as an invocation (for the settings' key list).</summary>
    public static IEnumerable<ActionInvocation> WithoutArguments =>
        Definitions.Where(d => d.Arg is Arg.None or Arg.OptionalProfile or Arg.CopyMode or Arg.OptionalSidebarMode)
            .Select(d => Parse(d.Name, out _)!.Value); // as the parser makes it, so "toggle-sidebar" alone cycles (Index -1)

    /// <summary>The registry name an invocation belongs to: "split" for "split right", "new-tab" for "new-tab wsl:Fedora".</summary>
    public static string Family(ActionInvocation invocation) => Definitions[Math.Max(0, Order(invocation))].Name;

    /// <summary>
    /// A family's title ("Split", "Go to workspace"). Without tabs inside panes (<paramref name="paneTabs"/> false)
    /// a new tab is a new workspace, so new-tab is titled "New workspace with a profile" to tell it apart from
    /// new-workspace's own card.
    /// </summary>
    public static string FamilyTitle(string family, bool paneTabs = true) =>
        !paneTabs && family == "new-tab" ? $"{WorkspaceTitle} with a profile" : DefinitionOf(family).Title;

    private const string WorkspaceTitle = "New workspace";

    public static string CloseFollowingWorkspaces(bool sidebar) =>
        sidebar ? "Close workspaces below" : "Close workspaces to the right";

    public static string MaximizePaneTitle(bool maximized) =>
        maximized ? "Restore panes" : Title(TerminalAction.MaximizePane);

    public static string ClosePaneTitle(int tabs) =>
        tabs > 1 ? $"Close pane ({tabs} tabs)" : Title(TerminalAction.CloseGroup);

    /// <summary>Whether a family takes an argument (a direction, a workspace, a profile…).</summary>
    public static bool TakesArgument(string family) => DefinitionOf(family).Arg != Arg.None;

    /// <summary>What a family's argument is, in words ("direction", "workspace", "profile").</summary>
    public static string ArgumentName(string family) => DefinitionOf(family).Arg switch
    {
        Arg.Direction or Arg.PromptDirection => "direction",
        Arg.Workspace => "workspace",
        Arg.OptionalProfile => "profile",
        Arg.OptionalSidebarMode => "mode",
        Arg.CopyMode => "way",
        _ => "",
    };

    /// <summary>
    /// Every way to invoke <paramref name="family"/>, labeled for a person ("Right", "The last one",
    /// "Ubuntu"): directions, workspaces 1-9 and the last, the configured new-tab behavior and each of
    /// <paramref name="profiles"/> (id, name). Each is what <see cref="Parse"/> makes of it, so it
    /// writes and reads back the same.
    /// </summary>
    public static IReadOnlyList<ActionVariant> Variants(string family, IEnumerable<(string Id, string Name)> profiles, Config? config = null)
    {
        var definition = DefinitionOf(family);
        IEnumerable<(string Label, string Arg)> args = definition.Arg switch
        {
            Arg.Direction or Arg.PromptDirection => Fixed(definition.Arg),
            Arg.Workspace => Enumerable.Range(1, 9).Select(i => (i.ToString(CultureInfo.InvariantCulture), i.ToString(CultureInfo.InvariantCulture)))
                .Concat(Fixed(Arg.Workspace)),
            Arg.OptionalProfile => profiles.Select(p => (p.Name, p.Id)).Prepend((NewTabVariant(config), "")),
            Arg.CopyMode => Fixed(Arg.CopyMode).Prepend(("Always", "")),
            Arg.OptionalSidebarMode => Fixed(Arg.OptionalSidebarMode).Prepend(("Each in turn", "")),
            _ => [(definition.Title, "")],
        };
        return
        [
            .. args.Select(a => Parse(a.Arg.Length == 0 ? family : $"{family} {a.Arg}", out _) is { } invocation
                ? new ActionVariant(a.Label, invocation)
                : null).OfType<ActionVariant>(),
        ];
    }

    public static string NewTabVariant(Config? config) => config switch
    {
        { PaneTabs: false, NewWorkspacePage: true } => "Workspace start page",
        { PaneTabs: false } => "Default profile",
        _ => "Current profile",
    };

    /// <summary>
    /// <paramref name="invocation"/>'s label among its family's variants ("Right", "Ubuntu"). An invocation that isn't
    /// among them gets a label that names its argument ("Profile 3 in the menu", or as written).
    /// </summary>
    public static string VariantLabel(ActionInvocation invocation, IEnumerable<(string Id, string Name)> profiles, Config? config = null) =>
        Variants(Family(invocation), profiles, config).FirstOrDefault(v => v.Invocation == invocation)?.Label
        ?? (invocation is { Action: TerminalAction.NewTabFromProfile, Profile: null }
            ? $"Profile {invocation.Index + 1} in the menu"
            : Format(invocation));

    private static Definition DefinitionOf(string family) =>
        Definitions.FirstOrDefault(d => d.Name == family) ?? throw new ArgumentException($"unknown action '{family}'", nameof(family));

    /// <summary>The groups actions are listed under (the settings' Keyboard page), in order.</summary>
    public static IReadOnlyList<string> Categories { get; } =
        ["Clipboard", "Find and scroll", "Zoom", "Tabs", "Panes", "Workspaces and windows", "Sidebar and title bar", "Zinc"];

    private static readonly Dictionary<string, string> CategoryOf = new()
    {
        ["copy"] = "Clipboard", ["copy-formatted"] = "Clipboard", ["paste"] = "Clipboard", ["copy-output"] = "Clipboard",
        ["find"] = "Find and scroll", ["scroll-page-up"] = "Find and scroll", ["scroll-page-down"] = "Find and scroll",
        ["scroll-to-top"] = "Find and scroll", ["scroll-to-bottom"] = "Find and scroll", ["jump-to-prompt"] = "Find and scroll",
        ["select-output"] = "Find and scroll",
        ["zoom-in"] = "Zoom", ["zoom-out"] = "Zoom", ["reset-zoom"] = "Zoom",
        ["new-tab"] = "Tabs", ["duplicate-tab"] = "Tabs", ["close-tab"] = "Tabs", ["next-tab"] = "Tabs", ["previous-tab"] = "Tabs",
        ["tab-switcher"] = "Tabs", ["next-attention"] = "Tabs", ["profile-menu"] = "Tabs",
        ["split"] = "Panes", ["duplicate-pane"] = "Panes", ["focus"] = "Panes", ["resize"] = "Panes", ["maximize-pane"] = "Panes", ["close-pane"] = "Panes",
        ["new-workspace"] = "Workspaces and windows", ["go-to-workspace"] = "Workspaces and windows", ["new-window"] = "Workspaces and windows", ["reopen-workspace"] = "Workspaces and windows", ["reopen-window"] = "Workspaces and windows",
        ["toggle-sidebar"] = "Sidebar and title bar", ["toggle-title-bar"] = "Sidebar and title bar", ["focus-mode"] = "Sidebar and title bar",
        ["command-palette"] = "Zinc", ["reload-config"] = "Zinc", ["open-settings"] = "Zinc", ["quit"] = "Zinc", ["quit-fresh"] = "Zinc",
    };

    private static readonly Dictionary<string, string> SearchWordsOf = new()
    {
        ["maximize-pane"] = "zoom restore fullscreen full screen",
        ["zoom-in"] = "font size bigger larger text",
        ["zoom-out"] = "font size smaller text",
        ["reset-zoom"] = "font size",
    };

    /// <summary>Words besides the title that find the action in the command palette, if any.</summary>
    public static string? SearchWords(ActionInvocation invocation) =>
        Order(invocation) is var at and >= 0 && SearchWordsOf.TryGetValue(Definitions[at].Name, out var words) ? words : null;

    /// <summary>The group <paramref name="invocation"/>'s action is listed under (one of <see cref="Categories"/>).</summary>
    public static string Category(ActionInvocation invocation) =>
        Order(invocation) is var at and >= 0 && CategoryOf.TryGetValue(Definitions[at].Name, out var category) ? category : "Zinc";

    /// <summary>
    /// Every action name without a category. A test checks that there are none, so a new action isn't filed under "Zinc"
    /// by accident.
    /// </summary>
    internal static IEnumerable<string> Uncategorized => Definitions.Select(d => d.Name).Where(n => !CategoryOf.ContainsKey(n));

    /// <summary>Where <paramref name="invocation"/>'s action sits in the registry (for listing in its order).</summary>
    public static int Order(ActionInvocation invocation) =>
        Array.FindIndex(Definitions, d => d.Action == invocation.Action switch
        {
            TerminalAction.CopyIfSelection => TerminalAction.Copy,
            TerminalAction.NewTabFromProfile => TerminalAction.NewTab,
            var a => a,
        });

    /// <summary>
    /// Parses an action string. Returns null (with <paramref name="error"/>) if it isn't an action.
    /// The caller handles <see cref="None"/>.
    /// </summary>
    public static ActionInvocation? Parse(string text, out string? error)
    {
        error = null;
        var trimmed = text.Trim();
        var space = trimmed.IndexOf(' ');
        var name = (space < 0 ? trimmed : trimmed[..space]).ToLowerInvariant();
        var arg = space < 0 ? "" : trimmed[(space + 1)..].Trim();

        // CopyIfSelection's old spelling, for anyone coming from Ghostty/WT naming.
        if (name == "copy-if-selection")
        {
            (name, arg) = ("copy", "if-selection");
        }

        if (Definitions.FirstOrDefault(d => d.Name == name) is not { } def)
        {
            error = $"unknown action \"{name}\"";
            return null;
        }

        switch (def.Arg)
        {
            case Arg.None when arg.Length > 0:
                error = $"\"{name}\" takes no argument";
                return null;
            case Arg.None:
                return new ActionInvocation(def.Action);
            case Arg.CopyMode when arg.Length == 0:
                return new ActionInvocation(TerminalAction.Copy);
            case Arg.CopyMode when Word(Arg.CopyMode, arg) != null:
                return new ActionInvocation(TerminalAction.CopyIfSelection);
            case Arg.CopyMode:
                error = $"\"copy\" takes nothing or \"if-selection\", not \"{arg}\"";
                return null;
            case Arg.Direction when Word(Arg.Direction, arg) is { } word && Enum.TryParse<PaneDirection>(word, true, out var dir):
                return new ActionInvocation(def.Action, Direction: dir);
            case Arg.Direction:
                error = $"\"{name}\" takes \"left\", \"right\", \"up\", or \"down\"{(arg.Length > 0 ? $", not \"{arg}\"" : "")}";
                return null;
            case Arg.Workspace when Word(Arg.Workspace, arg) != null:
                return new ActionInvocation(def.Action, -1);
            case Arg.Workspace when int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1:
                return new ActionInvocation(def.Action, n - 1);
            case Arg.Workspace:
                error = $"\"{name}\" takes a workspace number from 1, or \"last\"";
                return null;
            case Arg.OptionalProfile when arg.Length == 0:
                return new ActionInvocation(def.Action);
            case Arg.OptionalProfile when int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1:
                return new ActionInvocation(TerminalAction.NewTabFromProfile, n - 1);
            case Arg.OptionalProfile when arg == "0":
                error = "profile positions start at 1";
                return null;
            case Arg.OptionalProfile:
                return new ActionInvocation(TerminalAction.NewTabFromProfile, Profile: arg);
            case Arg.OptionalSidebarMode when arg.Length == 0:
                return new ActionInvocation(def.Action, -1);
            // This reads the mode with the setting's own reader, which also forgives other spellings ("autohide"). The
            // listed words are the ones the docs give, and a test checks that each reads back.
            case Arg.OptionalSidebarMode when Config.TryMode<SidebarMode>(arg, out var mode) && mode != SidebarMode.Full:
                return new ActionInvocation(def.Action, (int)mode);
            case Arg.OptionalSidebarMode:
                error = $"\"{name}\" takes nothing, \"rail\", or \"auto-hide\", not \"{arg}\"";
                return null;
            case Arg.PromptDirection when Word(Arg.PromptDirection, arg) is { } word:
                return new ActionInvocation(def.Action, word == "previous" ? -1 : 1);
            case Arg.PromptDirection:
                error = $"\"{name}\" takes \"previous\" or \"next\"{(arg.Length > 0 ? $", not \"{arg}\"" : "")}";
                return null;
        }

        error = $"unsupported argument for \"{name}\"";
        return null;
    }

    /// <summary>An invocation written the way <see cref="Parse"/> reads it (e.g. "split right").</summary>
    public static string Format(ActionInvocation invocation) => invocation.Action switch
    {
        TerminalAction.CopyIfSelection => "copy if-selection",
        TerminalAction.NewTabFromProfile => $"new-tab {invocation.Profile ?? (invocation.Index + 1).ToString(CultureInfo.InvariantCulture)}",
        _ => Definitions.First(d => d.Action == invocation.Action) switch
        {
            { Arg: Arg.Direction } d => $"{d.Name} {invocation.Direction.ToString().ToLowerInvariant()}",
            { Arg: Arg.Workspace } d => $"{d.Name} {(invocation.Index < 0 ? "last" : (invocation.Index + 1).ToString(CultureInfo.InvariantCulture))}",
            { Arg: Arg.OptionalSidebarMode } d when invocation.Index >= 0 => $"{d.Name} {SidebarModeName(invocation.Index)}",
            { Arg: Arg.PromptDirection } d => $"{d.Name} {(invocation.Index < 0 ? "previous" : "next")}",
            var d => d.Name,
        },
    };

    /// <summary>
    /// The command palette's title for an invocation (e.g. "Split right", "Focus pane left"). Without tabs inside panes
    /// (<paramref name="paneTabs"/> false), new-tab is titled for what it does, "New workspace". With
    /// <paramref name="profiles"/>, a new tab for a profile id is titled with that profile's name ("New tab: Ubuntu")
    /// instead of its id, and an id that isn't among them stays as written.
    /// </summary>
    public static string Title(ActionInvocation invocation, bool paneTabs = true, IEnumerable<(string Id, string Name)>? profiles = null) =>
        invocation.Action switch
        {
            TerminalAction.CopyIfSelection => "Copy",
            TerminalAction.NewTab when !paneTabs => WorkspaceTitle,
            TerminalAction.NewTabFromProfile =>
                $"{(paneTabs ? "New tab" : WorkspaceTitle)}: {ProfileName(invocation.Profile, profiles) ?? $"profile {invocation.Index + 1}"}",
            _ => Definitions.First(d => d.Action == invocation.Action) switch
            {
                { Arg: Arg.Direction } d => $"{d.Title} {invocation.Direction.ToString().ToLowerInvariant()}",
                { Arg: Arg.Workspace } d => invocation.Index < 0 ? "Go to the last workspace" : $"{d.Title} {invocation.Index + 1}",
                { Arg: Arg.OptionalSidebarMode } d when invocation.Index >= 0 =>
                    $"{d.Title}: {((SidebarMode)invocation.Index == SidebarMode.AutoHide ? "auto-hide" : "icons only")}",
                { Arg: Arg.PromptDirection } => invocation.Index < 0 ? "Jump to previous prompt" : "Jump to next prompt",
                var d => d.Title,
            },
        };

    private static string? ProfileName(string? id, IEnumerable<(string Id, string Name)>? profiles) =>
        id == null ? null : profiles?.FirstOrDefault(p => p.Id == id) is { Name: { Length: > 0 } name } ? name : id;

    private static string SidebarModeName(int mode) => (SidebarMode)mode == SidebarMode.AutoHide ? "auto-hide" : "rail";
}
