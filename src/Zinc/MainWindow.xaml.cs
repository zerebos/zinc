using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Zinc.Input;
using Zinc.Panes;
using Zinc.Shaders;
using Zinc.Terminal;

namespace Zinc;

/// <summary>
/// A window of workspaces (the title-bar tabs). Each workspace is a split layout of tab
/// groups, which the UI calls panes, and each tab in a group is one terminal.
/// </summary>
public sealed partial class MainWindow : Window
{
    private ConfigFile _config; // replaced on a config reload (ApplyConfig)
    private readonly Keybindings _keybindings;
    /// <summary>
    /// The line between split panes, a quiet gray for the app's light or dark theme, unless <c>divider-color</c> says otherwise.
    /// </summary>
    private static readonly Windows.UI.Color DefaultDividerColor = Application.Current.RequestedTheme == ApplicationTheme.Light
        ? Windows.UI.Color.FromArgb(0xFF, 0xC8, 0xC8, 0xC8)
        : Windows.UI.Color.FromArgb(0xFF, 0x3A, 0x3A, 0x3A);

    private readonly SolidColorBrush _dividerBrush = new(DefaultDividerColor);
    private readonly Brush _focusBrush;

    /// <summary>Keeps a new window off the screen until it has drawn. Null in the quick terminal, which fades in.</summary>
    private readonly WindowCloak? _cloak;

    /// <summary>One terminal tab: the profile/command it was opened with, and its control.</summary>
    internal sealed class TerminalTab(Profile profile, string command, string workingDirectory, TerminalControl control)
    {
        /// <summary>Its profile, replaced by the profile with the same id on a config reload.</summary>
        public Profile Profile { get; set; } = profile;
        public string Command { get; } = command;
        public string WorkingDirectory { get; } = workingDirectory;
        public TerminalControl Control { get; } = control;

        /// <summary>The terminal's number for zn while Zinc runs (its shell gets it as ZINC_TERMINAL_ID).</summary>
        public int Id { get; } = CliServer.NewTerminal(control);

        /// <summary>A title given to this tab (zn terminal title) over the program's, or null for the program's.</summary>
        public string? CustomTitle { get; set; }

        /// <summary>What its tab says, which is the given title, else the program's, else the profile's name.</summary>
        public string Title => CustomTitle ?? (string.IsNullOrWhiteSpace(Control.Title) ? Profile.Name : Control.Title);

        /// <summary><see cref="Title"/> is the shell's folder.</summary>
        public bool TitleIsFolder => CustomTitle == null && Control.TitleIsFolder;

        /// <summary>A console Windows handed over (default terminal), which isn't saved with the session.</summary>
        public bool HandedOver { get; set; }

        /// <summary>Removes the owning window's event wiring (set by <see cref="Wire"/>).</summary>
        public Action? Unwire { get; set; }

        /// <summary>A long command finished (or failed) here out of view; cleared once seen.</summary>
        public Attention Attention { get; set; }

        /// <summary>
        /// The exit code of the command that failed here (with <see cref="Attention.Failed"/>), or of its program that
        /// exited (<see cref="Attention.Exited"/>, as a uint's bits), for its words.
        /// </summary>
        public int? FailedExit { get; set; }

        /// <summary>
        /// A color scheme chosen for this tab alone (the palette's "Change tab color scheme…"), and its
        /// <see cref="Profile"/> then carries that scheme. Re-applied on reload and restore.
        /// </summary>
        public string? ColorScheme { get; set; }
    }

    /// <summary>
    /// A workspace on its way to another window, whose terminals keep running, detached from
    /// the old window's elements and events.
    /// </summary>
    internal sealed record WorkspaceTransfer(Workspace<TerminalTab> Workspace, string? CustomTitle, Windows.UI.Color? Color,
        WorkspaceFolder? Folder = null, string? Icon = null, int? Id = null);

    private static int _lastWorkspaceId, _lastWindowId;

    /// <summary>The window's number for zn while Zinc runs.</summary>
    internal int Id { get; } = Interlocked.Increment(ref _lastWindowId);

    /// <summary>A title-bar tab and the workspace it shows.</summary>
    internal sealed class WorkspaceTab(TabViewItem item, Workspace<TerminalTab> workspace)
    {
        public TabViewItem Item { get; } = item;

        /// <summary>The workspace's number for zn while Zinc runs (kept when it moves to another window).</summary>
        public required int Id { get; init; }

        /// <summary>
        /// The tab's content, set once. Layouts are rebuilt inside it so pane hosts only
        /// ever live in Panels, where removing a child detaches it immediately (a
        /// ContentControl's content lets go only on its next layout pass).
        /// </summary>
        public Grid Container { get; } = new();
        public Workspace<TerminalTab> Workspace { get; } = workspace;

        /// <summary>The focused terminal tab.</summary>
        public TerminalTab Active => Workspace.Active;

        /// <summary>Icon + title, updated in place.</summary>
        public TabHeader Header { get; } = new(item);

        /// <summary>Set by "Rename workspace…", and overrides the app or profile title until cleared.</summary>
        public string? CustomTitle { get; set; }

        /// <summary>Set by "Workspace color".</summary>
        public Windows.UI.Color? Color { get; set; }

        /// <summary>The (tab color, pane background) last applied to the item's resources.</summary>
        public object? AppliedColors { get; set; }

        /// <summary>Its own folder (chosen on the new-workspace page), where new tabs and splits start.</summary>
        public WorkspaceFolder? Folder { get; set; }

        /// <summary>Its own icon (a <see cref="WorkspaceIcons"/> name), shown instead of the active tab's profile icon.</summary>
        public string? Icon { get; set; }
    }

    public MainWindow(ConfigFile config, Keybindings keybindings, Profile profile, string command, bool quick = false)
        : this(config, keybindings, quick)
    {
        OpenTab(profile, command, profile.Config.ResolveWorkingDirectory());
        ReplayTestKeys();
    }

    /// <summary>A new window, opening on the new-workspace page (or the default profile, with the page turned off).</summary>
    internal MainWindow(ConfigFile config, Keybindings keybindings)
        : this(config, keybindings, quick: false)
    {
        OpenNewWorkspace();
        ReplayTestKeys();
    }

    /// <summary>A window for a console handed over by Windows (default terminal) when none is open.</summary>
    internal MainWindow(ConfigFile config, Keybindings keybindings, Zinc.Pty.ConPty handedOver, string title)
        : this(config, keybindings, quick: false)
    {
        OpenHandedOver(handedOver, title);
    }

    /// <summary>
    /// Opens a console Windows handed over (Zinc as the default terminal, for a script double-clicked,
    /// Run or an installer) as a new workspace with the default profile's look, running what it runs.
    /// It isn't saved with the session (it can't be reopened), and Duplicate starts its program again.
    /// </summary>
    internal void OpenHandedOver(Zinc.Pty.ConPty pty, string title)
    {
        // Its program, not the title, because from a shortcut the title is the shortcut's name ("Command Prompt").
        var program = pty.ProgramPath ?? title;
        var profile = ProfileForHandedOver(program);
        var pane = CreatePane(profile, program, profile.Config.ResolveWorkingDirectory(), recent: false);
        pane.Control.HandedOver = pty;
        pane.HandedOver = true;
        AddWorkspace(new Workspace<TerminalTab>(pane), color: AutoColor(null));
        BringForward(); // a handover doesn't give Zinc the foreground, so Activate alone leaves the window behind
    }

    /// <summary>
    /// Who a handed-over console's tab says it is. It's the one profile running the same program
    /// (Command Prompt for cmd.exe), else the program itself, named after it with its own icon, in the
    /// default profile's look. Several profiles run wsl.exe and which distro isn't known, so that one
    /// is just "wsl".
    /// </summary>
    private Profile ProfileForHandedOver(string program)
    {
        var exe = Path.GetFileName(program);
        bool Runs(Profile p)
        {
            var (command, _) = ProfileIcons.SplitCommand(ShellResolver.ForProfile(p.Config));
            var name = Path.GetFileName(command);
            return name.Equals(exe, StringComparison.OrdinalIgnoreCase) ||
                   (name + ".exe").Equals(exe, StringComparison.OrdinalIgnoreCase);
        }

        var matches = _config.VisibleProfiles.Where(Runs).Take(2).ToList();
        if (matches.Count == 1)
        {
            return matches[0];
        }

        var look = _config.DefaultProfile;
        return look with
        {
            Id = "handed-over:" + exe.ToLowerInvariant(),
            Name = Path.GetFileNameWithoutExtension(program),
            Config = look.Config with { Command = program, Icon = null },
        };
    }

    /// <summary>A window that takes over a workspace moved from another window.</summary>
    internal MainWindow(ConfigFile config, Keybindings keybindings, WorkspaceTransfer adopt)
        : this(config, keybindings, quick: false)
    {
        AddWorkspace(adopt.Workspace, adopt.CustomTitle, adopt.Color, folder: adopt.Folder, icon: adopt.Icon, id: adopt.Id);
    }

    private MainWindow(ConfigFile config, Keybindings keybindings, bool quick)
    {
        _config = config;
        _keybindings = keybindings;
        _quick = quick;
        _focusBrush = new SolidColorBrush((Windows.UI.Color)Application.Current.Resources["SystemAccentColor"]);
        InitializeComponent();
        MemoryLog.AllWindows.Add(this);
        App.Instance.NoteMemory(quick ? "quick terminal" : "window", "opened");
        Root.KeyDown += OnWindowKeyDown;

        if (quick)
        {
            // Sized and placed by ShowQuick each time it's summoned.
            ConfigureQuickWindow();
        }
        else
        {
            _cloak = WindowCloak.UntilDrawn(this, Root);
            WindowPlacement.Resize(this, 1100, 700);
        }

        Activated += OnActivated;
        TrackNormalBounds();
        TrackMinimized();
        ChangeShortcutButton.Click += (_, _) => App.Instance.ShowSettings("quick");
        HotkeyNotice.Closed += (_, _) => _hotkeyNoticeDismissed = true;
        if (!quick)
        {
            // The tab strip is the title bar. (The quick terminal has none, because extending into one leaves a light
            // strip across its top.)
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(DragRegion);
        }

        var titleBar = AppWindow.TitleBar;
        // Standard (32 px) caption buttons fit inside the ~41 px tab strip, while Tall (48 px) ones
        // hang below it, so their hover highlight covers the top of the terminal.
        titleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        Brand.StyleCaptionButtons(titleBar);
        ApplyBackdrop();
        // Unpackaged WinUI windows don't pick up the exe's icon on their own.
        WindowIcon.Apply(this, Path.Combine(AppContext.BaseDirectory, "Assets", "Zinc.ico"));
        MenuKeySuppressor.Attach(this);
        ConfirmWindowClose();

        ToolTipService.SetToolTip(NewTabMenuButton, ShortcutTip("Open a profile", new ActionInvocation(TerminalAction.OpenNewTabMenu)));
        Tabs.Loaded += (_, _) => DisableTabAnimations();
        if (config.Global.WorkspaceTabs == WorkspaceTabs.Left && !quick)
        {
            UseWorkspaceList();
        }

        Root.Loaded += (_, _) =>
        {
            UpdateCaptionInset();
            Root.XamlRoot.Changed += (_, _) => UpdateCaptionInset();
        };

        BuildNewTabMenu();
        NewTabMenu.Opening += (_, _) => UpdateProfileShortcuts();
        SolidNoticeBacks();
        SaveTextNotice.CloseButtonClick += (_, _) => RetrySaveTextButton.Command = null;
        SetUpConfigNotice();
        SetUpUpdateNotice();
        ApplyDividerColor();

        this.OnClosed(() =>
        {
            // Nothing may reach for this window once it's gone (its AppWindow is null by now), so the
            // timers stop, and the terminals are unwired before they close, so events already
            // queued (titles, commands, progress) find no handler here.
            if (!_quick)
            {
                // This runs first, because it reads the shells' folders from them before they close.
                Ui.Guard("remembering a closed window", () => App.Instance.NoteClosedWindow(this));
            }

            _windowClosed = true;
            Activated -= OnActivated; // left on, it would keep the closed window alive
            Updater.Changed -= ShowUpdateNotice;
            _chromeTimer?.Stop();
            _commandClock?.Stop();
            _commandSettle?.Stop();
            _springTimer?.Stop();
            _replayTimer?.Stop();
            _fadeOutTimer?.Stop();
            _shadowTimer?.Stop();
            _cloak?.Stop();
            foreach (var tab in AllTabs().ToList())
            {
                foreach (var pane in tab.Workspace.Tabs)
                {
                    pane.Unwire?.Invoke();
                    pane.Control.Close();
                }
            }

            // TabView keeps its tabs in a list that XAML's collector doesn't see through, so a tab left in the list
            // lives as long as the TabView does. This window holds the TabView, and the tabs' content refers to this
            // window, so the list is emptied, or the closed window would stay alive for good.
            Tabs.TabItems.Clear();
            MemoryLog.AllWindows.MarkClosed(this);
            App.Instance.NoteMemory(_quick ? "quick terminal" : "window", "closed");
        });
    }

    /// <summary>How many terminals this window holds.</summary>
    internal int PaneCount => AllTabs().Sum(t => t.Workspace.Tabs.Count());

    /// <summary>
    /// This window's size in pixels, its scale, how many terminals it holds, and whether it's shown, for Settings >
    /// About's memory row.
    /// </summary>
    internal Zinc.Pty.WindowReading MemoryReading(Zinc.Pty.WindowKind kind) =>
        new(kind, AppWindow?.Size.Width ?? 0, AppWindow?.Size.Height ?? 0, Root.XamlRoot?.RasterizationScale ?? 1, PaneCount, AppWindow?.IsVisible ?? false);

    /// <summary>The workspaces, in order (a new-workspace page among them isn't one).</summary>
    private IEnumerable<WorkspaceTab> AllTabs() => Tabs.TabItems.Cast<TabViewItem>().Select(i => i.Tag).OfType<WorkspaceTab>();

    private WorkspaceTab? SelectedTab => (Tabs.SelectedItem as TabViewItem)?.Tag as WorkspaceTab;

    /// <summary>
    /// Key bindings while focus is outside the terminals (the tab strip, the sidebar, a menu
    /// button). A terminal runs its own bindings, so what bubbles up here unhandled comes from
    /// elsewhere. Only chords with Ctrl or Alt count, because plain keys and Shift+key belong to
    /// the lists and buttons. Pane actions (copy, find…) go to the focused terminal of the shown workspace.
    /// </summary>
    private void OnWindowKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Handled || _windowClosed)
        {
            return;
        }

        var state = Keyboard.State.Capture();
        if (!(state.Ctrl || state.Alt) || !_keybindings.TryGet(new KeyChord((KeyCode)e.Key, state.Ctrl, state.Alt, state.Shift), out var invocation))
        {
            return;
        }

        if (SelectedTab?.Active is { } active)
        {
            Log.Write($"keys: {invocation} from outside a terminal");
            active.Control.Invoke(invocation);
            e.Handled = true;
        }
        else if (StartPageItem() is { } page && ReferenceEquals(Tabs.SelectedItem, page))
        {
            // On the new-workspace page, only the window's own shortcuts run, because it has no pane to act on.
            e.Handled = HandlePageAction(invocation, page);
            Log.Write($"keys: {invocation} on the new-workspace page{(e.Handled ? "" : ": nothing to do there")}");
        }
    }

    // ---------------------------------------------------------------- panes

    /// <summary>What the next pane created types into its shell once it's ready ("Run command in new tab…").</summary>
    private string? _startupInput;

    /// <param name="recent">Whether it counts as opening its profile (the jump list's recent profiles), which restored
    /// terminals and consoles Windows handed over don't.</param>
    private TerminalTab CreatePane(Profile profile, string command, string workingDirectory, bool recent = true)
    {
        if (recent && !_quick)
        {
            App.Instance.NoteProfileOpened(profile.Id);
        }

        var control = new TerminalControl(profile.Config, _keybindings, command, workingDirectory)
        {
            // A canvas has no desired size of its own, so make sure it fills its slot.
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            StartupInput = _startupInput,
            ProfileNames = () => _config.VisibleProfiles.Select(p => (p.Id, p.Name)),
        };
        return new TerminalTab(profile, command, workingDirectory, control);
    }

    /// <summary>
    /// Connects a terminal's events to this window, as part of <paramref name="tab"/>.
    /// Undone by <see cref="TerminalTab.Unwire"/> when it moves elsewhere.
    /// </summary>
    private void Wire(TerminalTab pane, WorkspaceTab tab)
    {
        pane.Unwire?.Invoke();
        var control = pane.Control;
        control.SetWindowHidden(_windowHidden); // a pane from a minimized window draws again here
        Action<string> title = _ =>
        {
            UpdateTitle(tab, fromShell: true);
            UpdateFocusBorders(tab); // group strips show titles too
        };
        Action header = () => UpdateFocusBorders(tab); // a one-tab pane's header title
        Action close = () => ClosePaneTab(tab, pane);
        Action directory = () =>
        {
            UpdateTitle(tab, fromShell: true); // the command center shows the folder
            NoteFolder(pane);
        };
        Action<ShellCommand> finished = command => OnCommandFinished(tab, pane, command);
        Action<string, string> notified = (title, body) => OnProgramNotified(tab, pane, title, body);
        Action bell = () => OnBell(tab, pane);
        Action<uint> exited = code => OnExited(tab, pane, code);
        Action progress = () => OnProgress(tab);
        Action<IReadOnlyList<ShaderProblem>> shaders = problems => ShowShaderProblems(control, problems);
        RoutedEventHandler focus = (_, _) =>
        {
            tab.Workspace.Activate(pane);
            UpdateFocusBorders(tab);
            UpdateTitle(tab);
        };

        control.ActionHandler = invocation => HandleAction(invocation, tab, pane);
        control.TitleChanged += title;
        control.HeaderTitleChanged += header;
        control.DirectoryChanged += directory;
        control.CommandsChanged += directory; // and the running command
        control.CommandFinished += finished;
        control.Notified += notified;
        control.BellRang += bell;
        control.ExitedAndKept += exited;
        control.ProgressChanged += progress;
        control.ShaderProblems += shaders;
        control.CloseRequested += close;
        control.GotFocus += focus;
        pane.Unwire = () =>
        {
            control.ActionHandler = null;
            control.TitleChanged -= title;
            control.HeaderTitleChanged -= header;
            control.DirectoryChanged -= directory;
            control.CommandsChanged -= directory;
            control.CommandFinished -= finished;
            control.Notified -= notified;
            control.BellRang -= bell;
            control.ExitedAndKept -= exited;
            control.ProgressChanged -= progress;
            control.ShaderProblems -= shaders;
            ForgetShaderProblems(control);
            control.CloseRequested -= close;
            control.GotFocus -= focus;
            pane.Unwire = null;
        };
    }

    /// <summary>Opens a terminal in a new group beside <paramref name="origin"/>'s group.</summary>
    private void SplitPane(WorkspaceTab tab, TerminalTab origin, PaneDirection where, Profile profile, string command, string workingDirectory)
    {
        if (tab.Workspace.GroupOf(origin) is not { } group)
        {
            return;
        }

        var pane = CreatePane(profile, command, workingDirectory);
        Wire(pane, tab);
        tab.Workspace.Split(group, where, pane);
        Rebuild(tab);
    }

    /// <summary>Closes one terminal tab, and an emptied group, then an emptied workspace, goes with it.</summary>
    private void ClosePaneTab(WorkspaceTab tab, TerminalTab pane)
    {
        if (tab.Workspace.GroupOf(pane) == null || CloseAnimated(tab, pane))
        {
            return;
        }

        // Its events go first, because a click on its tab's × leaves focus there, and when that × leaves the header, XAML
        // hands focus to the next thing it finds, which can be this terminal, still shown until the pane switches. Its
        // focus handler would then activate a tab the workspace no longer has (ArgumentException).
        pane.Unwire?.Invoke();
        pane.Control.Close();
        if (!tab.Workspace.Close(pane))
        {
            RemoveTab(tab);
            return;
        }

        Rebuild(tab);
    }

    /// <summary>Rebuilds a workspace's content from its layout and focuses the active tab.</summary>
    private void Rebuild(WorkspaceTab tab)
    {
        _noLift++;
        try
        {
            RebuildLayout(tab);
        }
        finally
        {
            _noLift--;
        }
    }

    /// <summary>
    /// True during a rebuild that the caller animates itself (PlayShape), so the split animation skips it.
    /// </summary>
    private bool _reshaping;

    /// <summary>
    /// Rebuilds after a pane moved, then animates every pane from where <paramref name="shape"/> recorded it (when the
    /// workspace was on screen).
    /// </summary>
    private void RebuildShaped(WorkspaceTab tab, ShapeBefore? shape, TabGroup<TerminalTab> moved)
    {
        _reshaping = shape != null;
        try
        {
            Rebuild(tab);
        }
        finally
        {
            _reshaping = false;
        }

        PlayShape(tab, shape, moved);
    }

    private void RebuildLayout(WorkspaceTab tab)
    {
        SettleTween(tab, run: false);
        var before = _reshaping ? null : NoteLayout(tab);

        // Swap each pane's shown terminal while its host is still in the tree: removing a
        // terminal from a subtree that was just detached makes XAML report its Unloaded
        // twice, and Win2D's canvas (which counts Loaded/Unloaded) then never draws again.
        UpdateFocusBorders(tab);

        // Take the old layout apart first, because pane hosts are reused and XAML elements can't
        // have two parents (0x800F1000). FrameworkElement.Parent is null for children
        // added to a Panel in code, so detaching by asking each host for its parent fails.
        Dismantle(tab.Container);
        if (tab.Workspace.Layout.Root is { } root)
        {
            tab.Container.Children.Add(Build(root));
        }

        UpdateFocusBorders(tab);
        UpdateTitle(tab);
        FocusActive(tab);
        PlayLayout(tab, before);
    }

    private UIElement Build(PaneNode node)
    {
        if (node is PaneLeaf<TabGroup<TerminalTab>> leaf)
        {
            return HostOf(leaf.Content);
        }

        var split = (PaneSplit)node;
        var grid = new Grid { Tag = split };
        var horizontal = split.Orientation == SplitOrientation.Horizontal;
        for (var i = 0; i < 3; i++)
        {
            if (horizontal)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition());
            }
            else
            {
                grid.RowDefinitions.Add(new RowDefinition());
            }
        }

        if (horizontal)
        {
            grid.ColumnDefinitions[1].Width = new GridLength(PaneGap.Band(Gap));
        }
        else
        {
            grid.RowDefinitions[1].Height = new GridLength(PaneGap.Band(Gap));
        }

        PaneDivider.ApplyRatio(grid, split);
        var slots = new[] { Build(split.First), new PaneDivider(split, grid, _dividerBrush), Build(split.Second) };
        for (var slot = 0; slot < 3; slot++)
        {
            var element = (FrameworkElement)slots[slot];
            if (horizontal)
            {
                Grid.SetColumn(element, slot);
            }
            else
            {
                Grid.SetRow(element, slot);
            }

            grid.Children.Add(element);
        }

        return grid;
    }

    /// <summary>
    /// A group's element in the layout, which is a border (marking focus once a workspace is split)
    /// around the shown tab's terminal. Kept on the group and reused across rebuilds.
    /// </summary>
    private Border HostOf(TabGroup<TerminalTab> group)
    {
        if (group.Tag is not Border host)
        {
            var view = new GroupView();
            view.SetAddToolTip(ShortcutTip("New tab in this pane", new ActionInvocation(TerminalAction.NewTab)));
            view.SetButtonToolTips(ShortcutTip("Split right", new ActionInvocation(TerminalAction.SplitPane, Direction: PaneDirection.Right)),
                ShortcutTip("Maximize pane", new ActionInvocation(TerminalAction.MaximizePane)),
                ShortcutTip("Restore panes", new ActionInvocation(TerminalAction.MaximizePane)),
                ShortcutTip("Close pane", new ActionInvocation(TerminalAction.CloseGroup)));
            // The header's buttons act on their own pane, focused or not, as its keys would there.
            view.HeaderAction += invocation => WithTabOf(group, t => HandleAction(invocation, t, group.Active));
            view.MoreRequested += anchor => WithTabOf(group, t => ShowPaneMenu(t, group, anchor));
            // Groups can move between workspaces, so look the workspace up when it's needed.
            view.TabClicked += pane => WithTabOf(group, t => ShowGroupTab(t, pane));
            view.TabCloseClicked += pane => WithTabOf(group, t => AskClosePaneTab(t, pane));
            view.NewTabClicked += () => WithTabOf(group, t => NewTabInGroup(t, group, group.Active.Profile));
            view.TabMenuRequested += (pane, anchor) => WithTabOf(group, t => ShowGroupTabMenu(t, pane, anchor));
            view.TabDragStarting += (pane, e) =>
            {
                e.AllowedOperations = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
                App.Instance.Drag = new TabDrag(this, pane);
                ShowPanesForDrag(group);
            };
            view.TabDragCompleted += OnTerminalTabDragCompleted;
            view.PaneDragStarting += e =>
            {
                e.AllowedOperations = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
                App.Instance.Drag = new TabDrag(this, group);
                ShowPanesForDrag(group);
            };
            view.PaneDragCompleted += result => OnPaneDragCompleted(group, result);
            view.StripDragOver += (e, _) => AcceptStripDrop(group, e);
            view.StripDrop += (e, index) => OnStripDrop(group, index);
            // The host knows its group, so a tab dropped on it knows where to go.
            host = new Border { Tag = group, Child = view };
            EnableDrop(host);
            group.Tag = host;
        }

        return host;
    }

    private void WithTabOf(TabGroup<TerminalTab> group, Action<WorkspaceTab> action)
    {
        if (AllTabs().FirstOrDefault(t => t.Workspace.Groups.Contains(group)) is { } tab)
        {
            action(tab);
        }
    }

    /// <summary>
    /// A group's header (pane-headers, pane-tabs), in a workspace that's split (<paramref name="split"/>, which counts a
    /// workspace with a maximized pane) or not. The quick terminal has none.
    /// </summary>
    private PaneHeaderKind HeaderOf(TabGroup<TerminalTab> group, bool split) => _quick ? PaneHeaderKind.None
        : PaneHeader.For(_config.Global.PaneHeaders, _config.Global.PaneTabs, split, group.Tabs.Count);

    /// <summary>Pixels between panes (pane-gap). The quick terminal has none, as it has no header.</summary>
    private int Gap => _quick ? 0 : _config.Global.PaneGap;

    private static void Dismantle(Panel panel)
    {
        foreach (var child in panel.Children.OfType<Panel>().ToList())
        {
            Dismantle(child);
        }

        panel.Children.Clear();
    }

    /// <summary>Brings each group's pane up to date: focus marks, header, shown terminal.</summary>
    private void UpdateFocusBorders(WorkspaceTab tab)
    {
        var lift = NoteMaximizeChange(tab);
        ClearSeenAttention(tab);
        // A shown tab carries the accent line whenever its pane has focus. Otherwise focus is only marked once a
        // workspace is split (and no pane is maximized), with the line on the focused pane's title header or along its
        // top, and optionally dimmed others (PaneHeader.AccentLine).
        var split = tab.Workspace.Layout.Count > 1;
        var several = split && tab.Workspace.Maximized == null;
        var dim = 1 - _config.Global.UnfocusedPaneOpacity;
        var settings = new HeaderSettings(_config.Global.PaneFocus, _config.Global.PaneHeaderButtons, _config.Global.PaneTabs,
            _config.Global.PaneTabsAs);
        var card = PaneCard.At(Gap);
        foreach (var group in tab.Workspace.Groups)
        {
            var host = HostOf(group);
            var focused = group == tab.Workspace.ActiveGroup;
            var fill = _config.Global.UnfocusedPaneFill ?? group.Active.Profile.Config.Theme.Background;
            var config = group.Active.Profile.Config;
            var ring = PaneHeader.Ring(_config.Global.PaneFocus, focused, several)
                ? Contrast.AccentOn(TerminalRenderer.ToColor(config.Theme.Background), _focusBrush) : null;
            var headerFill = card ? ShowCard(host, config, several && !focused ? dim : 0, fill, ring)
                : ShowFlat(host, config);
            ((GroupView)host.Child).Update(group, HeaderOf(group, split), settings, focused, _focusBrush, split, several,
                tab.Workspace.Maximized == group, dim, TerminalRenderer.ToColor(fill), headerFill, card, HiddenTabFill(config));
            host.Visibility = Visibility.Visible; // (a pane hidden by a maximized one, which ShowMaximized hides again)
        }

        tab.Container.Padding = new Thickness(PaneGap.Edge(Gap, _config.Global.PaneGapEdges));
        if (!Tweening(tab))
        {
            ShowMaximized(tab, Gap);
        }

        if (lift is var (lifted, before))
        {
            PlayLift(tab, lifted, before);
        }

        _shownMaximized[tab] = tab.Workspace.Maximized;

        ShowWorkspaceAttention(tab);
        UpdateTaskbarProgress(); // the shown workspace's progress wins; closed panes drop theirs
    }

    /// <summary>
    /// While this is above 0, FocusActive does nothing. It's raised while a pane leaves this window for another one,
    /// which takes focus itself. Focusing a terminal in a window that isn't active activates that window, so if both
    /// windows focused their panes, activation would pass back and forth and every switch would redraw both windows in
    /// the middle of the animation.
    /// </summary>
    private int _noFocus;

    private void FocusActive(WorkspaceTab tab)
    {
        if (_noFocus > 0)
        {
            return;
        }

        // After a rebuild the panes are re-parented and not loaded yet, so focus once
        // layout has run.
        var control = tab.Active.Control;
        DispatcherQueue.SafeEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () => control.Focus(FocusState.Programmatic));
    }

    /// <summary>
    /// Shows the workspace's maximized pane alone (maximize-pane), or every pane. Along the path from the maximized
    /// pane's host up to the root, each split shows only the side holding it. Nothing leaves the tree (PaneDivider.ShowOnly).
    /// </summary>
    private static void ShowMaximized(WorkspaceTab tab, int gap, bool everyPane = false)
    {
        var path = new HashSet<PaneNode>();
        for (PaneNode? node = !everyPane && tab.Workspace.Maximized is { } group ? tab.Workspace.Layout.Find(group) : null; node != null;
             node = node.Parent)
        {
            path.Add(node);
        }

        foreach (var grid in Descendants(tab.Container).OfType<Grid>())
        {
            if (grid.Tag is PaneSplit split)
            {
                PaneDivider.ShowOnly(grid, split, path.Contains(split) ? path.Contains(split.First) : null, gap);
            }
        }
    }

    /// <summary>Finds the Grid built for a split in a tab's current content.</summary>
    private static Grid? GridFor(WorkspaceTab tab, PaneSplit split) =>
        Descendants(tab.Container).OfType<Grid>().FirstOrDefault(g => g.Tag == split);

    private static IEnumerable<UIElement> Descendants(UIElement? element)
    {
        if (element == null)
        {
            yield break;
        }

        yield return element;
        if (element is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                foreach (var d in Descendants(child))
                {
                    yield return d;
                }
            }
        }
    }

    // ---------------------------------------------------------------- tabs

    /// <summary>A new workspace running <paramref name="command"/> (colored per <c>workspace-colors</c>).</summary>
    private void OpenTab(Profile profile, string command, string workingDirectory) =>
        AddWorkspace(new Workspace<TerminalTab>(CreatePane(profile, command, workingDirectory)), color: AutoColor(null));

    /// <summary>Shows a workspace (new, or moved from another window) as a new, selected tab.</summary>
    private WorkspaceTab AddWorkspace(Workspace<TerminalTab> workspace, string? customTitle = null, Windows.UI.Color? color = null,
        int? index = null, WorkspaceFolder? folder = null, string? icon = null, int? id = null)
    {
        // No Horizontal/VerticalContentAlignment here, because TabViewItem applies them
        // to its header, and Stretch would push the label above the icon.
        var item = new TabViewItem();
        var tab = new WorkspaceTab(item, workspace)
        {
            Id = id ?? Interlocked.Increment(ref _lastWorkspaceId), CustomTitle = customTitle, Color = color, Folder = folder, Icon = icon,
        };
        tab.Header.SetIcon(WorkspaceIcons.Glyph(icon));
        if (_workspaceList == null)
        {
            item.Header = tab.Header; // with the list, the header is shown there instead
            _ = new TabItemDot(item, tab.Header); // the dot in the close button's place (the item's events keep it)
        }

        item.Tag = tab;
        item.Content = tab.Container;
        item.ContextFlyout = BuildTabMenu(tab);
        foreach (var pane in workspace.Tabs)
        {
            Wire(pane, tab);
        }

        Tabs.TabItems.Insert(Math.Clamp(index ?? Tabs.TabItems.Count, 0, Tabs.TabItems.Count), item);
        Rebuild(tab);
        Tabs.SelectedItem = item;
        RefreshWorkspaceList();
        return tab;
    }

    /// <summary>
    /// Takes a workspace out of this window without ending its terminals. Its tab goes, its
    /// layout elements are taken apart and its terminals unwired, ready for another window.
    /// The caller closes this window if it's now empty, once the workspace has a new home
    /// (closing first could quit the app, because it would have no windows left).
    /// </summary>
    private WorkspaceTransfer DetachWorkspace(WorkspaceTab tab)
    {
        // Terminals leave their panes before the panes leave the layout (see RebuildLayout), because
        // the other order unloads each terminal twice, which stops Win2D drawing it.
        foreach (var group in tab.Workspace.Groups)
        {
            ReleaseHost(group);
        }

        Dismantle(tab.Container);

        foreach (var pane in tab.Workspace.Tabs)
        {
            pane.Unwire?.Invoke();
        }

        var transfer = new WorkspaceTransfer(tab.Workspace, tab.CustomTitle, tab.Color, tab.Folder, tab.Icon, tab.Id);
        RemoveTab(tab, closeWhenEmpty: false);
        return transfer;
    }

    /// <summary>Moves a workspace, running terminals and all, to a new window.</summary>
    private void MoveToNewWindow(WorkspaceTab tab)
    {
        App.Instance.OpenWindow(DetachWorkspace(tab));
        CloseIfEmpty();
    }

    /// <summary>Moves the group showing <paramref name="pane"/> out into a new tab of this window.</summary>
    private void MovePaneToNewTab(WorkspaceTab tab, TerminalTab pane)
    {
        if (TakeGroup(tab, pane) is { } group)
        {
            AddWorkspace(new Workspace<TerminalTab>(group));
        }
    }

    /// <summary>Moves the group showing <paramref name="pane"/> to a new window (a lone group moves its whole tab).</summary>
    private void MovePaneToNewWindow(WorkspaceTab tab, TerminalTab pane)
    {
        if (tab.Workspace.Layout.Count == 1)
        {
            MoveToNewWindow(tab);
            return;
        }

        if (tab.Workspace.GroupOf(pane) is { } group)
        {
            TakeGroupOut(tab, group);
            App.Instance.OpenWindow(new WorkspaceTransfer(new Workspace<TerminalTab>(group), null, null));
        }
    }

    // ------------------------------------------------------------- tab groups

    /// <summary>Opens a terminal as a new tab in <paramref name="group"/> and shows it.</summary>
    private void NewTabInGroup(WorkspaceTab tab, TabGroup<TerminalTab> group, Profile profile,
        string? command = null, string? workingDirectory = null)
    {
        // Given a command, it runs where asked, and otherwise in the workspace's folder, else where you are.
        var (start, directory) = command != null
            ? (command, workingDirectory ?? profile.Config.ResolveWorkingDirectory())
            : StartFor(StartKind.NewTab, tab, group.Active, profile);
        var pane = CreatePane(profile, start, directory);
        Wire(pane, tab);
        group.Add(pane);
        ShowGroupTab(tab, pane);
    }

    /// <summary>Shows and focuses a tab of its group.</summary>
    private void ShowGroupTab(WorkspaceTab tab, TerminalTab pane)
    {
        tab.Workspace.Activate(pane);
        UpdateFocusBorders(tab);
        UpdateTitle(tab);
        FocusActive(tab);
    }

    /// <summary>Shows the next (or previous) tab of <paramref name="group"/>, wrapping.</summary>
    private void CycleGroup(WorkspaceTab tab, TabGroup<TerminalTab> group, int step)
    {
        var index = (group.Tabs.ToList().IndexOf(group.Active) + step + group.Tabs.Count) % group.Tabs.Count;
        ShowGroupTab(tab, group.Tabs[index]);
    }

    private void ShowGroupTabMenu(WorkspaceTab tab, TerminalTab pane, FrameworkElement anchor)
    {
        var group = tab.Workspace.GroupOf(pane);
        var alone = tab.Workspace.Tabs.Count() == 1;
        var menu = new MenuFlyout();
        menu.Items.Add(Item("Close tab", "", Shortcut(TerminalAction.CloseTab), () => AskClosePaneTab(tab, pane)));
        if (group is { Tabs.Count: > 1 })
        {
            menu.Items.Add(Item("Close other tabs", null, null, () => AskClosePaneTabs(tab, group.Tabs.Where(t => t != pane).ToList())));
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Rename tab…", "", null, () => ShowRenameTab(tab, pane, anchor)));
        AddMoveTabItems(menu, tab, pane, alone);
        menu.RunAfterClose().ShowAt(anchor);
    }

    private void AddMoveTabItems(MenuFlyout menu, WorkspaceTab tab, TerminalTab pane, bool alone)
    {
        var toWorkspace = Item("Move tab to new workspace", null, null, () => MoveTabToNewWorkspace(tab, pane));
        toWorkspace.IsEnabled = !alone;
        menu.Items.Add(toWorkspace);
        menu.Items.Add(Item("Move tab to new window", "", null, () => MoveTabToNewWindow(tab, pane)));
    }

    /// <summary>
    /// A pane header's ⋯ menu: its buttons' actions (which fold into it when the header is narrow), then its shown tab's
    /// menu, then closing the pane with all its tabs. Everything else stays in the right-click menu and the palette.
    /// </summary>
    private void ShowPaneMenu(WorkspaceTab tab, TabGroup<TerminalTab> group, FrameworkElement anchor)
    {
        var pane = group.Active;
        var menu = new MenuFlyout();
        void Run(ActionInvocation invocation) => HandleAction(invocation, tab, pane);
        var right = new ActionInvocation(TerminalAction.SplitPane, Direction: PaneDirection.Right);
        var down = new ActionInvocation(TerminalAction.SplitPane, Direction: PaneDirection.Down);
        menu.Items.Add(Item("Split right", "", Shortcut(right), () => Run(right)));
        menu.Items.Add(Item("Split down", "", Shortcut(down), () => Run(down)));
        if (tab.Workspace.Layout.Count > 1)
        {
            var maximize = new ActionInvocation(TerminalAction.MaximizePane);
            var maximized = tab.Workspace.Maximized == group;
            menu.Items.Add(Item(Actions.MaximizePaneTitle(maximized), maximized ? "" : "", Shortcut(maximize),
                () => Run(maximize)));
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        if (_config.Global.PaneTabs)
        {
            menu.Items.Add(Item("New tab in this pane", "", Shortcut(TerminalAction.NewTab),
                () => NewTabInGroup(tab, group, pane.Profile)));
        }

        menu.Items.Add(Item("Rename tab…", "", null, () => ShowRenameTab(tab, pane, anchor)));
        AddMoveTabItems(menu, tab, pane, tab.Workspace.Tabs.Count() == 1);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Close tab", "", Shortcut(TerminalAction.CloseTab), () => AskClosePaneTab(tab, pane)));
        if (group.Tabs.Count > 1)
        {
            menu.Items.Add(Item("Close other tabs", null, null, () => AskClosePaneTabs(tab, group.Tabs.Where(t => t != pane).ToList())));
            menu.Items.Add(Item(Actions.ClosePaneTitle(group.Tabs.Count), null, Shortcut(TerminalAction.CloseGroup),
                () => AskClosePaneTabs(tab, [.. group.Tabs], "pane")));
        }

        // Below the button, right edges aligned, like other app menus (the default opens above when there's room).
        menu.RunAfterClose().ShowAt(anchor, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
        {
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight,
        });
    }

    /// <summary>Takes one terminal tab out of its workspace, running, and gives it a workspace of its own.</summary>
    private void MoveTabToNewWorkspace(WorkspaceTab tab, TerminalTab pane)
    {
        if (tab.Workspace.Tabs.Count() > 1)
        {
            TakeTab(tab, pane);
            AddWorkspace(new Workspace<TerminalTab>(pane));
        }
    }

    /// <summary>Moves one terminal tab to a new window (the only tab moves its whole workspace).</summary>
    private void MoveTabToNewWindow(WorkspaceTab tab, TerminalTab pane)
    {
        if (tab.Workspace.Tabs.Count() == 1)
        {
            MoveToNewWindow(tab);
            return;
        }

        TakeTab(tab, pane);
        App.Instance.OpenWindow(new WorkspaceTransfer(new Workspace<TerminalTab>(pane), null, null));
    }

    /// <summary>
    /// Takes one terminal tab out of its workspace, still running and free to be added anywhere
    /// (another pane, workspace or window). Its terminal leaves the pane showing it, its window
    /// wiring comes off, and an emptied pane (then workspace) goes. The caller closes this
    /// window if it's now empty, once the tab has its new home.
    /// </summary>
    private void TakeTab(WorkspaceTab tab, TerminalTab pane)
    {
        // Let go of the terminal while its pane is still in the layout, because if the pane empties,
        // it leaves the layout without being updated again, and the terminal would stay attached
        // to it. Releasing the terminal from a detached pane would also unload it twice (see RebuildLayout).
        if (tab.Workspace.GroupOf(pane) is { Tag: Border { Child: GroupView view } } group && group.Active == pane)
        {
            view.Release();
        }

        pane.Unwire?.Invoke();
        if (tab.Workspace.Close(pane))
        {
            Rebuild(tab);
        }
        else
        {
            DetachEmptyWorkspace(tab);
        }
    }

    /// <summary>Removes a workspace whose last tab just left, without closing this window.</summary>
    private void DetachEmptyWorkspace(WorkspaceTab tab)
    {
        Dismantle(tab.Container);
        RemoveTab(tab, closeWhenEmpty: false);
    }

    /// <summary>
    /// Moves terminal tab <paramref name="pane"/> (from <paramref name="source"/>, maybe this
    /// window) into <paramref name="tab"/>, as a new pane beside <paramref name="group"/> on side
    /// <paramref name="edge"/>, or into <paramref name="group"/> at <paramref name="index"/>.
    /// </summary>
    private void MoveTerminalTab(MainWindow source, TerminalTab pane, WorkspaceTab tab, TabGroup<TerminalTab> group,
        PaneDirection? edge, int? index = null)
    {
        // Within its own pane without an edge, the tab just takes a new position.
        if (edge == null && group.Contains(pane))
        {
            group.Move(pane, index ?? group.Tabs.Count);
            ShowGroupTab(tab, pane);
            return;
        }

        if (source.WorkspaceOf(pane) is not { } from)
        {
            return;
        }

        // A pane's only tab takes the whole pane, as dragging the pane by its header does, so it animates the same way.
        // (Taking the tab out and splitting the target would rebuild twice, and the second rebuild would cut the first
        // one's animation short.)
        if (from.Workspace.GroupOf(pane) is { Tabs.Count: 1 } alone && alone != group)
        {
            MovePane(source, alone, tab, group, edge, index);
            return;
        }

        // Taking the tab out rebuilds its workspace, and placing it rebuilds this one. Within one workspace, the layout
        // is recorded once before both and animated once after them, because a pane read right after a rebuild has no size
        // yet, so the second rebuild would find nothing on screen to animate from.
        var before = from == tab ? NoteLayout(tab) : null;
        _reshaping = before != null;
        try
        {
            source._noFocus++;
            try
            {
                source.TakeTab(from, pane);
            }
            finally
            {
                source._noFocus--;
            }

            if (edge is { } side && tab.Workspace.Groups.Contains(group))
            {
                tab.Workspace.Split(group, side, pane);
            }
            else if (tab.Workspace.Groups.Contains(group))
            {
                group.Add(pane, index);
                tab.Workspace.Activate(pane);
            }
            else
            {
                // The target pane went away with the tab (it was the tab's only pane), so there's
                // nothing to attach to and the tab gets a workspace of its own.
                AddWorkspace(new Workspace<TerminalTab>(pane));
                source.CloseIfEmpty();
                return;
            }

            Wire(pane, tab);
            Rebuild(tab);
        }
        finally
        {
            _reshaping = false;
        }

        PlayLayout(tab, before);
        if (source != this)
        {
            source.CloseIfEmpty();
            Activate();
        }
    }

    /// <summary>
    /// Moves pane <paramref name="group"/> (from <paramref name="source"/>, maybe this window) into <paramref name="tab"/>,
    /// beside <paramref name="target"/> on side <paramref name="edge"/>, or into its tabs at <paramref name="index"/> when
    /// <paramref name="edge"/> is null. A workspace's only pane takes its workspace with it, which isn't remembered as
    /// closed because its terminals live on.
    /// </summary>
    private void MovePane(MainWindow source, TabGroup<TerminalTab> group, WorkspaceTab tab, TabGroup<TerminalTab> target,
        PaneDirection? edge, int? index = null)
    {
        // Ignore moves onto itself, or to a pane that's gone.
        if (group == target || !tab.Workspace.Groups.Contains(target) || source.WorkspaceOf(group) is not { } from)
        {
            return;
        }

        if (from == tab)
        {
            // Every pane travels to its new place (PlayShape) instead of the split animation, which can't follow a
            // layout that changes shape.
            var shape = NoteShape(tab);
            if (edge == null)
            {
                // Its tabs join another pane, whose view shows its terminal next. Release the terminal while this pane is
                // still in the layout (see `RebuildLayout`). The pane's own host goes with it.
                ReleaseHost(group);
            }

            tab.Workspace.MoveGroup(group, target, edge, index);
            RebuildShaped(tab, shape, group);
            return;
        }

        source._noFocus++;
        try
        {
            source.TakeGroupOut(from, group);
        }
        finally
        {
            source._noFocus--;
        }

        if (edge is { } side)
        {
            tab.Workspace.Place(group, target, side);
        }
        else
        {
            tab.Workspace.Join(group, target, index);
        }

        foreach (var pane in group.Tabs)
        {
            Wire(pane, tab);
        }

        Rebuild(tab);
        if (source != this)
        {
            source.CloseIfEmpty();
            Activate();
        }
    }

    /// <summary>
    /// Takes pane <paramref name="group"/> out of <paramref name="tab"/>, terminals running and unwired, ready for another
    /// workspace or window. It leaves its host behind (the new place builds its own). An emptied workspace goes, and isn't
    /// remembered as closed. The caller closes this window if it's now empty, once the pane has its new home.
    /// </summary>
    private void TakeGroupOut(WorkspaceTab tab, TabGroup<TerminalTab> group)
    {
        var shape = NoteShape(tab);

        // Release the pane's terminal while the pane is still in the layout (see RebuildLayout).
        ReleaseHost(group);
        foreach (var pane in group.Tabs)
        {
            pane.Unwire?.Invoke();
        }

        if (tab.Workspace.Detach(group))
        {
            RebuildShaped(tab, shape, group); // the panes left behind grow into its place, when they're on screen
        }
        else
        {
            DetachEmptyWorkspace(tab);
        }
    }

    /// <summary>The workspace holding a pane, in this window.</summary>
    private WorkspaceTab? WorkspaceOf(TabGroup<TerminalTab> group) => AllTabs().FirstOrDefault(t => t.Workspace.Groups.Contains(group));

    /// <summary>The workspace holding a terminal tab, in this window.</summary>
    private WorkspaceTab? WorkspaceOf(TerminalTab pane) => AllTabs().FirstOrDefault(t => t.Workspace.Tabs.Contains(pane));

    /// <summary>
    /// Takes <paramref name="pane"/>'s group out of a split workspace, terminals running, and returns it, or null if it's
    /// the only group.
    /// </summary>
    private TabGroup<TerminalTab>? TakeGroup(WorkspaceTab tab, TerminalTab pane)
    {
        if (tab.Workspace.Layout.Count < 2 || tab.Workspace.GroupOf(pane) is not { } group)
        {
            return null;
        }

        tab.Workspace.Detach(group);
        Rebuild(tab);
        return group;
    }

    /// <summary>Drops a group's host element (it belongs to this window's tree).</summary>
    private static void ReleaseHost(TabGroup<TerminalTab> group)
    {
        if (group.Tag is Border { Child: GroupView view })
        {
            view.Release();
        }

        group.Tag = null;
    }

    private void CloseIfEmpty()
    {
        if (Tabs.TabItems.Count == 0)
        {
            Close();
        }
    }

    private void OpenTab(Profile profile) =>
        OpenTab(profile, ShellResolver.ForProfile(profile.Config), profile.Config.ResolveWorkingDirectory());

    /// <summary>Closes a workspace when you ask to, and asks first if a command is running.</summary>
    private async void CloseWorkspace(WorkspaceTab tab)
    {
        if (await ConfirmClose(tab.Workspace.Tabs.ToList(), "workspace"))
        {
            Ui.Guard("closing a workspace", () => CloseWorkspaceNow(tab));
        }
        else if (SelectedTab is { } shown)
        {
            FocusActive(shown);
        }
    }

    /// <summary>
    /// Closes every terminal in a workspace and removes its tab. It can be reopened (<see cref="RememberClosed"/>).
    /// </summary>
    private void CloseWorkspaceNow(WorkspaceTab tab)
    {
        RememberClosed(tab); // first, because it reads the shells' folders from them
        foreach (var pane in tab.Workspace.Tabs.ToList())
        {
            pane.Control.Close();
        }

        RemoveTab(tab);
    }

    private void RemoveTab(WorkspaceTab tab, bool closeWhenEmpty = true)
    {
        var index = Tabs.TabItems.IndexOf(tab.Item);
        if (index < 0)
        {
            return;
        }

        var wasSelected = ReferenceEquals(Tabs.SelectedItem, tab.Item);
        var selected = Tabs.SelectedItem;
        Tabs.TabItems.RemoveAt(index);
        if (Tabs.TabItems.Count == 0)
        {
            if (closeWhenEmpty)
            {
                Close();
            }

            return;
        }

        // The selection moves only if the removed workspace was the one shown, because removing another
        // (e.g. one dragged into the shown workspace) must not switch away from it.
        Tabs.SelectedItem = wasSelected ? Tabs.TabItems[Math.Min(index, Tabs.TabItems.Count - 1)] : selected;
        RefreshWorkspaceList();
    }

    /// <param name="fromShell">
    /// True when a shell reported a new title or folder, so the command center waits for the rest of the burst.
    /// </param>
    private void UpdateTitle(WorkspaceTab tab, bool fromShell = false)
    {
        var pane = tab.Active;
        var title = tab.CustomTitle ?? pane.Title;

        // Updated in place (see TabHeader), so there's no header transition and no icon re-decode.
        tab.Header.SetTitle(title);
        tab.Header.SetProfile(pane.Profile);
        ApplyTabBackground(tab);

        if (SelectedTab == tab)
        {
            if (Title != title)
            {
                Title = title;
            }

            if (fromShell)
            {
                UpdateCommandCenterSoon();
            }
            else
            {
                UpdateCommandCenter();
            }
        }
    }

    /// <summary>
    /// Keeps the tab strip clear of the caption buttons. The footer's drag area is at
    /// least as wide as the buttons (plus some room to grab), so tabs shrink and then
    /// scroll instead of sliding under Minimize/Maximize/Close.
    /// </summary>
    private void UpdateCaptionInset()
    {
        if (_windowClosed)
        {
            return; // its AppWindow is gone
        }

        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        DragRegion.MinWidth = AppWindow.TitleBar.RightInset / scale + 48;
    }

    /// <summary>
    /// Turns off the tab strip's add/remove/reorder transitions, because new tabs otherwise
    /// slide in visibly after their terminal has already rendered.
    /// </summary>
    private void DisableTabAnimations()
    {
        foreach (var list in VisualDescendants(Tabs).OfType<ListView>())
        {
            list.ItemContainerTransitions = [];
            Log.Write($"tab strip: cleared transitions on {list.Name}");
        }

        // TabView's + says "Add New Tab", but here it opens a workspace, so its name (screen readers, UIA) and tooltip
        // say so.
        if (VisualDescendants(Tabs).OfType<Button>().FirstOrDefault(b => b.Name == "AddButton") is { } add)
        {
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(add, "New workspace");
            ToolTipService.SetToolTip(add, ShortcutTip("New workspace", new ActionInvocation(TerminalAction.NewWorkspace)));
        }
    }

    private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in VisualDescendants(child))
            {
                yield return d;
            }
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_windowClosed)
        {
            return; // the close handler empties the tabs, which changes the selection
        }

        if (SelectedTab is { } tab)
        {
            UpdateTitle(tab);
            UpdateFocusBorders(tab); // now in view: its dots clear
            FocusActive(tab);
        }
        else if (Tabs.SelectedItem is TabViewItem { Tag: StartPage page })
        {
            Title = "New workspace";
            page.FocusFilter();
        }

        RefreshWorkspaceList();
    }

    private void OnAddTabButtonClick(TabView sender, object args) => OpenNewWorkspace();

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Tab.Tag is WorkspaceTab tab)
        {
            CloseWorkspace(tab);
        }
        else
        {
            RemoveStartPage(args.Tab);
        }
    }

    private void BuildNewTabMenu()
    {
        NewTabMenu.Items.Clear(); // rebuilt when the config reloads
        foreach (var profile in _config.VisibleProfiles)
        {
            var item = new MenuFlyoutItem { Text = profile.Name, Icon = new ImageIconElement(ProfileIcons.For(profile)), Tag = profile };
            item.Click += (_, _) => OpenProfile(profile);
            NewTabMenu.Items.Add(item);
        }

        // Then Zinc itself (as Windows Terminal's menu has): settings, the palette, about.
        MenuFlyoutItem AppItem(string text, int glyph, TerminalAction? action, Action run)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = ((char)glyph).ToString() } };
            if (action is { } bound)
            {
                item.KeyboardAcceleratorTextOverride = Shortcut(new ActionInvocation(bound)) ?? "";
            }

            item.Click += (_, _) => run();
            return item;
        }

        NewTabMenu.Items.Add(new MenuFlyoutSeparator());
        NewTabMenu.Items.Add(AppItem("Settings", 0xE713, TerminalAction.OpenSettings, () => App.Instance.ShowSettings()));
        NewTabMenu.Items.Add(AppItem("Command palette", 0xE721, TerminalAction.OpenCommandPalette, () => OpenCommandPalette()));
        NewTabMenu.Items.Add(AppItem("About Zinc", 0xE946, null, () => App.Instance.ShowSettings("about")));

    }

    private void UpdateProfileShortcuts()
    {
        // A click opens a workspace. Profile shortcuts open pane tabs when enabled and don't run on the start page.
        var opensWorkspace = !_config.Global.PaneTabs && SelectedTab != null;
        for (var i = 0; i < NewTabMenu.Items.Count && NewTabMenu.Items[i] is MenuFlyoutItem { Tag: Profile profile } item; i++)
        {
            item.KeyboardAcceleratorTextOverride = opensWorkspace ? ShortcutForProfile(profile, i) ?? "" : "";
        }
    }

    /// <summary>
    /// Opens a profile from the profile menu: a new workspace, or with Alt held a split of the
    /// focused pane (along its longer side), or with Shift held a new window.
    /// </summary>
    private void OpenProfile(Profile profile)
    {
        var keys = Keyboard.State.Capture();
        if (keys.Alt && SelectedTab is { } tab)
        {
            var pane = tab.Active;
            var where = PaneDirections.Auto(pane.Control.ActualWidth, pane.Control.ActualHeight);
            var (command, directory) = StartFor(StartKind.Split, tab, pane, profile);
            SplitPane(tab, pane, where, profile, command, directory);
        }
        else if (keys.Shift)
        {
            App.Instance.OpenWindow(profile);
        }
        else
        {
            OpenTab(profile);
        }
    }

    // ------------------------------------------------------------- actions

    /// <summary>The shortcut shown for an action in menus, from the current bindings.</summary>
    private string? Shortcut(ActionInvocation action) => _keybindings.ShortcutFor(action);

    /// <summary>
    /// A tooltip with <paramref name="text"/> plus the action's shortcut, read from the current bindings each
    /// time it opens (so a key change in config.toml shows), or just the text while the action is unbound.
    /// </summary>
    private ToolTip ShortcutTip(string text, ActionInvocation action)
    {
        string Text() => Shortcut(action) is { } keys ? $"{text} ({keys})" : text;
        var tip = new ToolTip { Content = Text() };
        tip.Opened += (_, _) => tip.Content = Text();
        return tip;
    }

    /// <summary>A profile's shortcut, bound by id or by its position in the menu (0-based).</summary>
    private string? ShortcutForProfile(Profile profile, int index) =>
        Shortcut(new ActionInvocation(TerminalAction.NewTabFromProfile, Profile: profile.Id)) ??
        Shortcut(new ActionInvocation(TerminalAction.NewTabFromProfile, index));

    private bool HandleAction(ActionInvocation invocation, WorkspaceTab tab, TerminalTab origin)
    {
        if (_quick && NotInQuickTerminal(invocation.Action))
        {
            return true; // taken (not typed into the shell), and nothing happens
        }

        var count = Tabs.TabItems.Count;
        // With tab groups, new tabs open in the focused pane (with the focused tab's profile);
        // without, a new tab is a new workspace, as in Windows Terminal.
        var tabGroup = _config.Global.PaneTabs ? tab.Workspace.GroupOf(origin) : null;
        switch (invocation.Action)
        {
            case TerminalAction.NewTab when tabGroup != null:
                NewTabInGroup(tab, tabGroup, origin.Profile);
                return true;
            case TerminalAction.NewTab:
            case TerminalAction.NewWorkspace:
                OpenNewWorkspace();
                return true;
            case TerminalAction.NewTabFromProfile:
                var visible = _config.VisibleProfiles.ToList();
                // By id ("new-tab wsl:Fedora"), or by position in the menu ("new-tab 2", Ctrl+Shift+2).
                var chosen = invocation.Profile != null
                    ? _config.FindProfile(invocation.Profile)
                    : invocation.Index < visible.Count ? visible[invocation.Index] : null;
                if (chosen is { } profile)
                {
                    if (tabGroup != null)
                    {
                        NewTabInGroup(tab, tabGroup, profile);
                    }
                    else
                    {
                        OpenTab(profile);
                    }
                }

                return true;
            case TerminalAction.DuplicateTab:
                // Where the original is now (its shell's reported folder), else where it started.
                var (copyCommand, copyDirectory) = StartFor(StartKind.Duplicate, tab, origin, origin.Profile, origin.Command);
                if (tabGroup != null)
                {
                    NewTabInGroup(tab, tabGroup, origin.Profile, copyCommand, copyDirectory);
                }
                else
                {
                    OpenTab(origin.Profile, copyCommand, copyDirectory);
                }

                return true;
            // Ctrl+Tab flips through the focused pane's tabs when it has several, else workspaces.
            case TerminalAction.NextTab when tabGroup is { Tabs.Count: > 1 }:
                CycleGroup(tab, tabGroup, 1);
                return true;
            case TerminalAction.PreviousTab when tabGroup is { Tabs.Count: > 1 }:
                CycleGroup(tab, tabGroup, -1);
                return true;
            case TerminalAction.TabSwitcher:
                OpenCommandPalette(TabPrefix);
                return true;
            case TerminalAction.NextAttention:
                GoToNextAttention();
                return true;
            case TerminalAction.OpenCommandPalette:
                OpenCommandPalette();
                return true;
            case TerminalAction.OpenNewTabMenu:
                NewTabMenu.ShowAt(NewTabMenuButton);
                return true;
            case TerminalAction.CloseTab:
                AskClosePaneTab(tab, origin);
                return true;
            case TerminalAction.CloseGroup:
                if (tab.Workspace.GroupOf(origin) is { } closing)
                {
                    AskClosePaneTabs(tab, [.. closing.Tabs], "pane");
                }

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
            case TerminalAction.ReopenWorkspace:
                if (App.Instance.ClosedWorkspaces.All.FirstOrDefault() is { } last)
                {
                    ReopenWorkspace(last);
                }

                return true;
            case TerminalAction.ReopenWindow:
                App.Instance.ReopenWindow();
                return true;
            case TerminalAction.NewWindow:
                App.Instance.OpenNewWindow();
                return true;
            case TerminalAction.SplitPane:
                // A new pane opens with the focused tab's profile (splitting a Fedora pane gives Fedora),
                // where that tab is now (see NewTerminalStart).
                var (splitCommand, splitDirectory) = StartFor(StartKind.Split, tab, origin, origin.Profile);
                SplitPane(tab, origin, invocation.Direction, origin.Profile, splitCommand, splitDirectory);
                return true;
            case TerminalAction.DuplicatePane:
                var where = PaneDirections.Auto(origin.Control.ActualWidth, origin.Control.ActualHeight);
                var (paneCommand, paneDirectory) = StartFor(StartKind.Duplicate, tab, origin, origin.Profile, origin.Command);
                SplitPane(tab, origin, where, origin.Profile, paneCommand, paneDirectory);
                return true;
            case TerminalAction.MoveFocus:
                if (tab.Workspace.GroupOf(origin) is { } from && tab.Workspace.Neighbor(from, invocation.Direction) is { } to)
                {
                    tab.Workspace.Activate(to.Active);
                    UpdateFocusBorders(tab); // a pane hidden by a maximized one is shown first (i.e. a collapsed one can't take focus)
                    FocusActive(tab);
                }

                return true;
            case TerminalAction.OpenSettings:
                App.Instance.ShowSettings();
                return true;
            case TerminalAction.ReloadConfig:
                App.Instance.ReloadConfig();
                return true;
            case TerminalAction.ToggleSidebar or TerminalAction.ToggleTitleBar or TerminalAction.FocusMode:
                return HandleChromeAction(invocation);
            case TerminalAction.Quit:
                App.Instance.AskQuit();
                return true;
            case TerminalAction.QuitFresh:
                App.Instance.AskQuit(fresh: true);
                return true;
            case TerminalAction.MaximizePane:
                if (tab.Workspace.GroupOf(origin) is { } maximize)
                {
                    tab.Workspace.Activate(maximize.Active);
                    tab.Workspace.ToggleMaximize();
                    UpdateFocusBorders(tab); // (NoteMaximizeChange animates it)
                    FocusActive(tab);
                }

                return true;
            case TerminalAction.ResizePane:
                if (tab.Workspace.Maximized != null)
                {
                    return true; // its dividers are hidden, so moving one would show the others at the new ratio
                }

                SettleTween(tab, run: true); // (a close finishing rebuilds, so find the Grid after)
                if (tab.Workspace.GroupOf(origin) is { } group &&
                    tab.Workspace.Resize(group, invocation.Direction, _config.Global.PaneResizeStep) is { } split &&
                    GridFor(tab, split) is { } grid && !ResizeAnimated(tab, grid, split))
                {
                    PaneDivider.ApplyRatio(grid, split);
                }

                return true;
            default:
                return false;
        }
    }
}

/// <summary>Adapts an <see cref="IconSource"/> for places that take an <see cref="IconElement"/>.</summary>
internal sealed partial class ImageIconElement : IconSourceElement
{
    public ImageIconElement(IconSource source) => IconSource = source;
}
