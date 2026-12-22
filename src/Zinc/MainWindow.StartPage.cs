using Microsoft.UI.Xaml.Controls;
using Zinc.Input;
using Zinc.Panes;
using Zinc.Session;
using Zinc.Terminal;

namespace Zinc;

// The new-workspace page (StartPage) is a tab item of its own (not a WorkspaceTab, so AllTabs skips
// it) until it starts, when a workspace takes its place. A workspace started in a folder keeps it
// (WorkspaceTab.Folder), so its new tabs start there and its splits start where you are (StartFor).
public sealed partial class MainWindow
{
    /// <summary>Opens a new workspace, which is the page unless it's turned off (or this is the quick terminal).</summary>
    private void OpenNewWorkspace()
    {
        if (_quick || !_config.Global.NewWorkspacePage)
        {
            OpenTab(_config.DefaultProfile);
            return;
        }

        // One page per window, so asking again goes back to it.
        if (StartPageItem() is { Tag: StartPage open } existing)
        {
            Tabs.SelectedItem = existing;
            open.FocusFilter();
            return;
        }

        var page = new StartPage(_config.VisibleProfiles.ToList(), _config.DefaultProfile, App.Instance.RecentFolders, BrowseFolder,
            App.Instance.ClosedWorkspaces.All);
        var item = new TabViewItem
        {
            Header = "New workspace",
            IconSource = new FontIconSource { Glyph = ((char)0xE710).ToString() },
            Tag = page,
            Content = page,
            // Off for test captures, because the page's focus outline shows only when the window happens to be in front.
            UseSystemFocusVisuals = !TestHooks.Deterministic,
        };
        page.Started += choice => Ui.Guard("starting a workspace", () => StartWorkspace(item, choice));
        page.Cancelled += () => Ui.Guard("leaving the new workspace page", () => LeaveStartPage(item));
        page.ShowPageChanged += SetNewWorkspacePage;
        page.Reopen += closed => Ui.Guard("reopening a workspace", () => ReopenWorkspace(closed, item));
        Tabs.TabItems.Add(item);
        Tabs.SelectedItem = item;
        RefreshWorkspaceList();
        page.FocusFilter();
        Log.Write("start page: opened");
    }

    /// <summary>
    /// A window shortcut pressed on the page: switching and closing tabs, new workspaces and windows,
    /// reopening, settings, quitting, the sidebar and title bar, and the palette (with the window's
    /// commands, from <see cref="BuildPageCommands"/>). Pane actions have nothing to act on here.
    /// </summary>
    private bool HandlePageAction(ActionInvocation invocation, TabViewItem page)
    {
        var count = Tabs.TabItems.Count;
        switch (invocation.Action)
        {
            case TerminalAction.CloseTab:
                RemoveStartPage(page);
                return true;
            case TerminalAction.NextTab:
                Tabs.SelectedIndex = (Tabs.SelectedIndex + 1) % count;
                return true;
            case TerminalAction.PreviousTab:
                Tabs.SelectedIndex = (Tabs.SelectedIndex - 1 + count) % count;
                return true;
            case TerminalAction.SwitchToTab:
                var target = invocation.Index < 0 ? count - 1 : invocation.Index;
                if (target < count)
                {
                    Tabs.SelectedIndex = target;
                }

                return true;
            case TerminalAction.NewTab or TerminalAction.NewWorkspace:
                OpenNewWorkspace();
                return true;
            case TerminalAction.NewWindow:
                App.Instance.OpenNewWindow();
                return true;
            case TerminalAction.ReopenWorkspace:
                if (App.Instance.ClosedWorkspaces.All.FirstOrDefault() is { } last)
                {
                    ReopenWorkspace(last, page);
                }

                return true;
            case TerminalAction.ReopenWindow:
                App.Instance.ReopenWindow();
                return true;
            case TerminalAction.NextAttention:
                GoToNextAttention();
                return true;
            case TerminalAction.OpenNewTabMenu:
                NewTabMenu.ShowAt(NewTabMenuButton);
                return true;
            case TerminalAction.OpenSettings:
                App.Instance.ShowSettings();
                return true;
            case TerminalAction.OpenCommandPalette:
                OpenCommandPalette();
                return true;
            case TerminalAction.TabSwitcher:
                OpenCommandPalette(TabPrefix);
                return true;
            case TerminalAction.ReloadConfig:
                App.Instance.ReloadConfig();
                return true;
            case TerminalAction.Quit:
                App.Instance.AskQuit();
                return true;
            case TerminalAction.QuitFresh:
                App.Instance.AskQuit(fresh: true);
                return true;
            case TerminalAction.ToggleSidebar or TerminalAction.ToggleTitleBar or TerminalAction.FocusMode:
                return HandleChromeAction(invocation);
            default:
                return false;
        }
    }

    /// <summary>This window's new-workspace page's tab item, if it's open.</summary>
    private TabViewItem? StartPageItem() => Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(i => i.Tag is StartPage);

    /// <summary>The page's choice becomes a workspace in its place.</summary>
    private void StartWorkspace(TabViewItem item, StartChoice choice)
    {
        var (profile, folder, name, layout) = (choice.Profile, choice.Folder, choice.Name, choice.Layout);
        var (command, directory) = StartIn(folder, profile);
        var index = Tabs.TabItems.IndexOf(item);
        // Every pane of the layout runs the profile in the folder. The workspace is named as asked,
        // else after its folder, and without either, its shell names it.
        var workspace = StartLayouts.Build(layout, () => CreatePane(profile, command, directory));
        // Its color is the one chosen (even "none"), else the automatic one (workspace-colors).
        var color = choice.ColorChosen ? choice.Color : AutoColor(folder);
        var tab = AddWorkspace(workspace, name ?? folder?.Name, color, index < 0 ? null : index, folder, choice.Icon);
        Tabs.TabItems.Remove(item); // no longer selected, because AddWorkspace selected the new one
        RefreshWorkspaceList();
        FocusActive(tab);
        Log.Write($"start page: {profile.Name} in {folder?.Path ?? "its usual folder"}, {layout}{(name != null ? $" as {name}" : "")}");
    }

    /// <summary>
    /// Brings back a workspace you closed as it was saved (tabs, splits, folders, name, color, its own
    /// folder), in the page's place or as a new workspace.
    /// </summary>
    private void ReopenWorkspace(ClosedWorkspace closed, TabViewItem? page = null)
    {
        if (!App.Instance.ClosedWorkspaces.Take(closed))
        {
            return; // reopened already (in another window)
        }

        if (SessionLayout.Restore(closed.State.Layout, OpenSaved) is not { } workspace)
        {
            Log.Write($"reopen: nothing of {closed.Name} could start");
            return;
        }

        var index = page != null ? Tabs.TabItems.IndexOf(page) : -1;
        var tab = AddWorkspace(workspace, closed.State.Title, ParseColor(closed.State.Color), index < 0 ? null : index,
            closed.State.Folder, closed.State.Icon);
        if (page != null)
        {
            Tabs.TabItems.Remove(page);
        }

        RefreshWorkspaceList();
        FocusActive(tab);
        Log.Write($"reopen: {closed.Name} ({closed.Summary})");
    }

    /// <summary>
    /// A copy of the whole workspace beside it, as reopening would bring it back, with its splits and tabs (each where its
    /// shell is now), folder, icon, color, and its name with the next number ("api" becomes "api 2", and "api 2" becomes "api 3").
    /// </summary>
    private static string NextName(string name) =>
        System.Text.RegularExpressions.Regex.Match(name, @"^(.*\S) (\d+)$") is { Success: true } m && int.TryParse(m.Groups[2].Value, out var n)
            ? $"{m.Groups[1].Value} {n + 1}" : $"{name} 2";

    private void DuplicateWorkspace(WorkspaceTab tab)
    {
        if (SessionLayout.Restore(SessionLayout.Capture(tab.Workspace, DescribeTab), OpenSaved) is not { } workspace)
        {
            Log.Write($"duplicate: nothing of {tab.Header.Title} could start");
            return;
        }

        var index = Tabs.TabItems.IndexOf(tab.Item);
        var copy = AddWorkspace(workspace, tab.CustomTitle is { } title ? NextName(title) : null, tab.Color,
            index < 0 ? null : index + 1, tab.Folder, tab.Icon);
        RefreshWorkspaceList();
        FocusActive(copy);
        Log.Write($"duplicate: {tab.Header.Title}");
    }

    /// <summary>A workspace you closed goes on the Reopen list, as a session would save it.</summary>
    private void RememberClosed(WorkspaceTab tab)
    {
        try
        {
            var state = new WorkspaceState(tab.CustomTitle, FormatColor(tab.Color), SessionLayout.Capture(tab.Workspace, DescribeTab),
                tab.Folder, tab.Icon);
            App.Instance.ClosedWorkspaces.Note(new ClosedWorkspace(tab.Header.Title, state, DateTimeOffset.UtcNow));
        }
        catch (Exception ex)
        {
            Log.Write($"reopen: couldn't keep a closed workspace: {ex.Message}");
        }
    }

    /// <summary>
    /// Esc closes the page. A window's only tab starts the default profile instead, because a window is never empty.
    /// </summary>
    private void LeaveStartPage(TabViewItem item)
    {
        if (Tabs.TabItems.Count == 1)
        {
            StartWorkspace(item, new StartChoice(_config.DefaultProfile, null, null, StartLayout.One, null, null, false));
            return;
        }

        RemoveStartPage(item);
    }

    /// <summary>Closes the page's tab (its ×, or Esc) and shows the tab before it.</summary>
    private void RemoveStartPage(TabViewItem item)
    {
        var index = Tabs.TabItems.IndexOf(item);
        var wasSelected = ReferenceEquals(Tabs.SelectedItem, item);
        Tabs.TabItems.Remove(item);
        if (Tabs.TabItems.Count == 0)
        {
            Close();
            return;
        }

        if (wasSelected)
        {
            Tabs.SelectedItem = Tabs.TabItems[Math.Clamp(index - 1, 0, Tabs.TabItems.Count - 1)];
        }

        RefreshWorkspaceList();
        if (SelectedTab is { } shown)
        {
            FocusActive(shown);
        }
    }

    /// <summary>
    /// How <paramref name="profile"/> starts in a workspace with <paramref name="folder"/>. It starts
    /// there, in the shell's own terms, when it can reach the folder, and else in its usual folder.
    /// </summary>
    private static (string Command, string Directory) StartIn(WorkspaceFolder? folder, Profile profile)
    {
        var command = ShellResolver.ForProfile(profile.Config);
        var usual = profile.Config.ResolveWorkingDirectory();
        if (folder == null)
        {
            return (command, usual);
        }

        if (folder.LaunchFor(command, ShellEnvironment.WslDistroOf(command), ShellEnvironment.KnownMountRoot(folder.WslDistro)) is { } launch &&
            (launch.WorkingDirectory is not { } windows || Directory.Exists(windows)))
        {
            return (launch.Command, launch.WorkingDirectory ?? usual);
        }

        Log.Write($"workspace folder {folder.Path} isn't reachable from {profile.Name}: its usual folder");
        return (command, usual);
    }

    /// <summary>
    /// How <paramref name="profile"/> (running <paramref name="command"/>, else its own) starts as a new terminal of
    /// <paramref name="kind"/> in <paramref name="tab"/>, beside <paramref name="origin"/> (the focused or duplicated
    /// terminal). It's the first folder in <see cref="NewTerminalStart.Order"/> that its shell can reach.
    /// </summary>
    private (string Command, string Directory) StartFor(StartKind kind, WorkspaceTab tab, TerminalTab? origin, Profile profile,
        string? command = null)
    {
        command ??= ShellResolver.ForProfile(profile.Config);
        var usual = profile.Config.ResolveWorkingDirectory();
        foreach (var source in NewTerminalStart.Order(kind, tab.Folder != null, _config.Global.StartIn))
        {
            var start = source switch
            {
                StartSource.Current when origin != null => Reach(CurrentFolder(origin), command, usual),
                StartSource.Workspace => Reach(tab.Folder, command, usual),
                StartSource.Original when origin != null && Directory.Exists(origin.WorkingDirectory) => (command, origin.WorkingDirectory),
                StartSource.Usual => (command, usual),
                _ => null,
            };
            if (start is { } found)
            {
                Log.Write($"start: {kind} of {profile.Name} in the {source.ToString().ToLowerInvariant()} folder: {found.Command} in {found.Directory}");
                return found;
            }
        }

        return (command, usual);
    }

    /// <summary>
    /// Where <paramref name="terminal"/>'s shell is now, as a folder any shell can be started in, or null if it never said.
    /// </summary>
    private static WorkspaceFolder? CurrentFolder(TerminalTab terminal)
    {
        var distro = ShellDirectory.IsWsl(terminal.Command) ? ShellEnvironment.WslDistroOf(terminal.Command) : null;
        var folder = NewTerminalStart.Current(terminal.Control.ReportedDirectory, distro);
        // A Linux path from a distro we can't name would pass for an MSYS one.
        return folder is { WslDistro: null } && folder.Path.StartsWith('/') && ShellDirectory.IsWsl(terminal.Command) ? null : folder;
    }

    /// <summary>
    /// How <paramref name="command"/> starts in <paramref name="folder"/>, or null when its shell can't reach it.
    /// </summary>
    private static (string Command, string Directory)? Reach(WorkspaceFolder? folder, string command, string usual) =>
        folder?.LaunchFor(command, ShellEnvironment.WslDistroOf(command), ShellEnvironment.KnownMountRoot(folder.WslDistro)) is { } launch &&
        (launch.WorkingDirectory is not { } windows || Directory.Exists(windows))
            ? (launch.Command, launch.WorkingDirectory ?? usual)
            : null;

    /// <summary>
    /// The automatic color for a new workspace (<c>workspace-colors</c>), which is its folder's or the
    /// next in turn, or null when they're off (or "by folder" without a folder).
    /// </summary>
    private Windows.UI.Color? AutoColor(WorkspaceFolder? folder) => _config.Global.WorkspaceColors switch
    {
        WorkspaceColorMode.Folder when folder != null => FolderColor(folder),
        WorkspaceColorMode.Cycle => WorkspaceLookPickers.ToColor(WorkspaceColors.All[App.Instance.NextWorkspaceColor() % WorkspaceColors.All.Count].Rgb),
        _ => null,
    };

    /// <summary>The page's "Show this page for new workspaces" box, written to config.toml.</summary>
    private void SetNewWorkspacePage(bool show)
    {
        try
        {
            ConfigEditor.SetInFile(_config.Path, ["window", "new-workspace-page"], show);
            Log.Write($"config: window.new-workspace-page = {show}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"config: couldn't set new-workspace-page: {ex.Message}");
        }
    }

    /// <summary>
    /// The page's Browse button, which opens Windows' folder dialog. Unlike FolderPicker, the dialog can open in a WSL
    /// distro's share.
    /// </summary>
    private string? BrowseFolder(string? startIn) =>
        FolderDialog.Pick(WinRT.Interop.WindowNative.GetWindowHandle(this), startIn, "Folder for the new workspace");

    /// <summary>Puts the folder a shell reported on the recent list the page offers.</summary>
    private static void NoteFolder(TerminalTab pane)
    {
        if (ShellDirectory.Parse(pane.Control.ReportedDirectory) is { } path)
        {
            App.Instance.RecentFolders.Note(new RecentFolder(path, pane.Profile.Id, pane.Control.WslDistro, DateTimeOffset.UtcNow));
        }
    }
}
