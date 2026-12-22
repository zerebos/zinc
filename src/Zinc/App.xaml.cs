using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Zinc.Input;
using Zinc.Session;
using Zinc.Terminal;

namespace Zinc;

public partial class App : Application
{
    private readonly List<MainWindow> _windows = []; // normal windows, most recently active last

    // Zinc's private memory just before the open Settings window was built, and null while Settings is closed. The
    // memory text is read in Settings, so its reading includes that window. This figure shows how much the window adds.
    private long? _memoryBeforeSettings;

    /// <summary>
    /// Measures where memory goes now (Settings > Advanced's memory row), with what only the app can read: every window's
    /// size and scale (the quick terminal included once it exists), the display adapter, and the memory from before
    /// Settings opened.
    /// </summary>
    internal Zinc.Pty.MemoryReport MeasureMemory() =>
        Zinc.Pty.MemoryReport.Measure(WindowReadings(), GraphicsAdapterReader.Read(), _memoryBeforeSettings);

    /// <summary>Every open window's size, scale, and panes: the main windows, then the quick terminal, then Settings.</summary>
    private List<Zinc.Pty.WindowReading> WindowReadings()
    {
        var windows = _windows.Select(w => w.MemoryReading(Zinc.Pty.WindowKind.Main)).ToList();
        if (_quick != null)
        {
            windows.Add(_quick.MemoryReading(Zinc.Pty.WindowKind.Quick));
        }

        if (_settings is { AppWindow: { } settings })
        {
            windows.Add(new Zinc.Pty.WindowReading(Zinc.Pty.WindowKind.Settings, settings.Size.Width, settings.Size.Height,
                _settings.Content?.XamlRoot?.RasterizationScale ?? 1, Panes: 0, settings.IsVisible));
        }

        return windows;
    }

    private MemoryLog? _memoryLog;

    /// <summary>
    /// Something that changes memory happened, like ("pane", "opened"). With the debug log on, a memory line follows
    /// a few seconds later.
    /// </summary>
    internal void NoteMemory(string thing, string happened) => _memoryLog?.Note(thing, happened);

    /// <summary>Writes a memory line to the debug log now.</summary>
    internal void LogMemoryNow(string thing, string happened) => _memoryLog?.ReadNow(thing, happened);

    /// <summary>Turns the debug log on or off, and tells the memory log, which writes only while the log is on.</summary>
    private void SetLogging(bool isOn)
    {
        var wasEnabled = Log.Enabled;
        Log.SetEnabled(isOn);
        _memoryLog?.LoggingChanged(wasEnabled);
    }

    private ConfigFile _config = null!;

    // One instance shared by every window and pane, and a reload copies the new bindings into it.
    private Keybindings _keybindings = null!;
    private MessageWindow? _messageWindow;
    private HotkeyListener? _hotkey;
    private GlobalHotkey? _hotkeyChord;
    private TrayIcon? _tray;
    private MainWindow? _quick;
    private bool _quitting;

    /// <summary>
    /// Zinc is quitting, so windows close for real (the quick terminal too, which otherwise hides when closed).
    /// </summary>
    internal bool Quitting => _quitting;

    public App()
    {
        InitializeComponent();

        // The config is read here, not in OnLaunched, because an app's light or dark theme can only be set in its
        // constructor (WinUI throws later), and every window, menu, dialog and code-fetched brush follows it.
        WatchSystemScheme(); // before the first read, because a light/dark theme pair picks its side from it
        _config = ConfigFile.Load();
        SystemFonts.WarmUp();
        // ZINC_TEST_APPEARANCE=light|dark forces either look for captures, whatever Windows and the config say.
        var appearance = Config.TryMode<ChromeAppearance>(Environment.GetEnvironmentVariable("ZINC_TEST_APPEARANCE") ?? "", out var forced)
            ? forced : _config.Global.Appearance;
        RequestedTheme = appearance switch
        {
            ChromeAppearance.Light => ApplicationTheme.Light,
            ChromeAppearance.Dark => ApplicationTheme.Dark,
            _ => ConfigFile.SystemScheme == Ghostty.ColorScheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark,
        };

        // Every exception that escapes leaves a record (crash.log, even without ZINC_LOG).
        // One on the UI thread is survived, because a crash would take every terminal with it, and
        // most such failures belong to one action (a menu item, a palette command). Background
        // threads and XAML's own fail-fasts can't be survived, but they're at least recorded.
        // A layout cycle stops part of a window repainting for good, and the exception alone doesn't say which elements
        // kept resizing. XAML describes the cycle in the debug output, which `DebugOutput` keeps for the report.
        DebugOutput.Start();
        DebugSettings.LayoutCycleTracingLevel = LayoutCycleTracingLevel.High;
        UnhandledException += (_, e) =>
        {
            Log.Crash("UI thread", e.Exception, e.Exception is LayoutCycleException ? DebugOutput.Take() : null);
            e.Handled = true;
            ShowSurvivedError(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                Log.Crash("background thread", ex);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Crash("async task", e.Exception);
            e.SetObserved();
        };
    }

    internal static App Instance => (App)Current;

    /// <summary>Tells the front window's user that something failed and Zinc carried on.</summary>
    internal void ShowSurvivedError(Exception exception)
    {
        try
        {
            _windows.LastOrDefault()?.ShowError(exception);
        }
        catch (Exception ex)
        {
            Log.Crash("showing an error", ex); // never let the report become the next failure
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Zinc decides when to exit (see OnWindowClosed), because closing the last window may
        // leave it running in the tray for the quick terminal.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        Log.SetEnabled(_config.Global.Logging);
        _memoryLog = new MemoryLog(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(), WindowReadings);
        _memoryLog.Note("Zinc", "started");
        AttentionDot.SetColors(_config.Global);
        if (_config.Global.ZincAccent)
        {
            Brand.ApplyAccent(Resources); // before any window, because controls resolve the accent when they're made
        }

        CanvasLifetime.SoftwareRendering = _config.Global.SoftwareRendering;
        SwapChainSurface.Enabled = _config.Global.LowLatencyDrawing;
        SwapChainSurface.FreeHiddenAfter = _config.Global.FreeHiddenMemory ? _config.Global.FreeHiddenAfter : null;
        LoadRecentCommands();
        _keybindings = _config.Keybindings;
        foreach (var warning in _config.Warnings)
        {
            Log.Write($"config: {warning}"); // shown in the window once settings reload on save
        }
        _messageWindow = new MessageWindow();
        _messageWindow.Message += (msg, _, _) =>
        {
            if (msg == 0x001D /* WM_FONTCHANGE */)
            {
                SystemFonts.Forget();
            }

            return false;
        };
        StartCliServer(); // before any terminal starts, because each gets the pipe's name
        var profile = _config.DefaultProfile;
        // A command given on our command line (or ZINC_SHELL) is asked for explicitly, so open
        // it rather than the saved session. Otherwise reopen what was open last time.
        var explicitCommand = ShellResolver.OwnArguments().Length > 0 ||
                              Environment.GetEnvironmentVariable("ZINC_SHELL") is { Length: > 0 };
        // With Zinc's own flags (a jump list item while Zinc wasn't running), Zinc starts as usual and then does what
        // the flags ask.
        var launch = LaunchRequest.Parse(ShellResolver.LaunchArguments());
        LoginStartup.Apply(_config.Global.LaunchAtLogin);
        ExplorerIntegration.Apply(_config.Global.ExplorerMenu);
        ApplyZnPath(_config.Global.ZnOnPath);
        Updater.Schedule(_config.Global.UpdateCheck);
        ListenForConsoles();
        if (ShellResolver.LaunchedForHandoff && !explicitCommand)
        {
            // Started by Windows to receive a console (as the default terminal). Its window opens when the console
            // arrives, and with none after a while, there's nothing to stay for.
            Log.Write("default terminal: started to receive a console");
            _handoffStartTimer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
            _handoffStartTimer.Interval = TimeSpan.FromSeconds(20);
            _handoffStartTimer.IsRepeating = false;
            _handoffStartTimer.OnTick(_ =>
            {
                if (_windows.Count == 0 && _quick?.IsQuickShown != true)
                {
                    Log.Write("default terminal: no console arrived; quitting");
                    AskQuit();
                }
            });
            _handoffStartTimer.Start();
        }
        else if (ShellResolver.LaunchedAtLogin && !explicitCommand && _config.Global.LaunchAtLogin == LaunchAtLogin.Tray)
        {
            // Signed in with "start in the tray", so there's no window. The tray icon brings back the saved ones.
            Log.Write("login: started in the tray");
        }
        else if (!explicitCommand && !File.Exists(_config.Path))
        {
            // On first launch, show the welcome page, then the first window, built the way the page asks for.
            ShowWelcome(firstRun: true);
        }
        else if ((explicitCommand || !RestoreSession()) &&
                 launch.Action is not (LaunchAction.Profile or LaunchAction.Folder or LaunchAction.NewWindow or
                     LaunchAction.ReopenWindow or LaunchAction.QuickTerminal))
        {
            // Our own arguments or ZINC_SHELL override only the first tab's command. When there's nothing saved to
            // reopen and a flag opens a window or the quick terminal, that's what opens, without a default window too.
            OpenWindow(profile, ShellResolver.Resolve(profile.Config));
        }

        StartSavingSession();
        AcceptRedirectedLaunches();
        WatchConfig();
        try
        {
            SetUpQuickTerminal();
            SetUpTray();
        }
        catch (Exception ex)
        {
            // Background features failing must not take the open window down with them.
            Log.Write($"background setup failed: {ex}");
        }

        if (launch.Action != LaunchAction.None && File.Exists(_config.Path))
        {
            HandleLaunch(launch);
        }

        UpdateJumpList();
    }

    private WelcomeWindow? _welcome;

    private SettingsWindow? _settings;

    /// <summary>Logs what sets the pointer's shape, in every window, for 15 seconds (PointerTrace).</summary>
    internal void TracePointer()
    {
        var roots = _windows.Select(w => w.Content).Append(_settings?.Content).Append(_quick?.Content).OfType<UIElement>();
        PointerTrace.Start(roots.ToList(), TimeSpan.FromSeconds(15));
    }

    /// <summary>Opens (or brings back) the settings window, on <paramref name="section"/> if given.</summary>
    internal void ShowSettings(string? section = null)
    {
        if (_settings != null)
        {
            if (section != null)
            {
                _settings.ShowSection(section);
            }

            _settings.Activate();
            return;
        }

        _memoryBeforeSettings = Zinc.Pty.MemoryReport.PrivateBytesNow();
        // It comes back where it was (saved with the session), or else over the window you're in.
        // During a run, it opens on the section it was left on.
        var settings = _settings = new SettingsWindow(_config, section ?? _settingsSection) { PreviewHidden = _settingsPreviewHidden };
        settings.PreviewHiddenChanged += hidden => _settingsPreviewHidden = hidden;
        MemoryLog.AllWindows.Add(settings);
        NoteMemory("Settings window", "opened");
        if (!WindowPlacement.Restore(settings, _settingsBounds))
        {
            if (_windows.LastOrDefault(w => w.AppWindow is { IsVisible: true }) is { } owner)
            {
                WindowPlacement.CenterOver(settings, owner, 1040, 780);
            }
            else
            {
                WindowPlacement.Resize(settings, 1040, 780);
            }
        }

        settings.AppWindow.Changed += (window, e) =>
        {
            if ((e.DidPositionChange || e.DidSizeChange) && WindowPlacement.Bounds(window) is { } bounds)
            {
                _settingsBounds = bounds;
            }
        };
        settings.OnClosed(() =>
        {
            _settingsSection = settings.Section;
            _settings = null;
            _memoryBeforeSettings = null;
            MemoryLog.AllWindows.MarkClosed(settings);
            NoteMemory("Settings window", "closed");
        });
        // Its writes reach the windows through the config watcher (started if the folder is new).
        settings.Wrote += WatchConfig;
        settings.Activate();
    }

    /// <summary>
    /// The welcome page (on first launch, and from the palette) writes its answers into
    /// config.toml, in place. On first launch it then opens the first window. Later, the reload
    /// that follows the save applies colors, font and shell (the layout applies to new windows).
    /// </summary>
    internal void ShowWelcome(bool firstRun)
    {
        if (_welcome != null)
        {
            _welcome.Activate();
            return;
        }

        _welcome = new WelcomeWindow(_config, firstRun);
        // Centered on the main screen on first run, or else on the screen your window is on.
        WindowPlacement.CenterOnScreen(_welcome, 940, 720, _windows.LastOrDefault(w => w.AppWindow is { IsVisible: true }));
        _welcome.Finished += choices =>
        {
            _welcome = null;
            var path = _config.Path;
            try
            {
                var existing = File.Exists(path) ? File.ReadAllText(path) : null;
                // Skipped on first launch, so this writes an almost empty config and the page doesn't come back.
                var text = choices == null ? existing ?? FirstRun.Template : FirstRun.Apply(existing, choices, existing != null ? _config : null);
                if (text != existing)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, text);
                    Log.Write($"welcome: wrote {path}");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Crash("saving the welcome page's choices", ex);
            }

            if (firstRun)
            {
                _config = ConfigFile.Load(path);
                SetLogging(_config.Global.Logging);
                CanvasLifetime.SoftwareRendering = _config.Global.SoftwareRendering;
                SwapChainSurface.Enabled = _config.Global.LowLatencyDrawing;
                SwapChainSurface.FreeHiddenAfter = _config.Global.FreeHiddenMemory ? _config.Global.FreeHiddenAfter : null;
                _keybindings.CopyFrom(_config.Keybindings);
                OpenWindow(_config.DefaultProfile);
                WatchConfig(); // the folder exists now
            }
            else
            {
                ReloadConfig();
            }
        };
        _welcome.Activate();
    }

    internal void OpenWindow(Profile profile, string? command = null) =>
        Track(new MainWindow(_config, _keybindings, profile, command ?? ShellResolver.ForProfile(profile.Config)));

    /// <summary>
    /// A new window, as you ask for one (New window), which opens on the new-workspace page when that page is on.
    /// </summary>
    internal void OpenNewWindow() => Track(new MainWindow(_config, _keybindings));

    /// <summary>Opens a window for a workspace moved out of another one.</summary>
    internal MainWindow OpenWindow(MainWindow.WorkspaceTransfer transfer) =>
        Track(new MainWindow(_config, _keybindings, transfer));

    /// <summary>The tab being dragged, if any (windows hand it over directly).</summary>
    internal MainWindow.TabDrag? Drag
    {
        get => _drag;
        set
        {
            if (value != null && _drag == null)
            {
                DragOverQuick = false; // a new drag
            }

            _drag = value;
            // While a pane or its tab is dragged, workspace tabs must stay put, because TabView's reordering
            // slides them apart under any drag (moving the one being rested on to switch to it)
            // and overrides the drop's caption with its own "Move".
            var reorder = value?.Tab is not (MainWindow.TerminalTab or Panes.TabGroup<MainWindow.TerminalTab>);
            foreach (var window in _quick != null ? _windows.Append(_quick) : _windows)
            {
                window.SetTabReordering(reorder);
            }
        }
    }

    private MainWindow.TabDrag? _drag;

    /// <summary>The current (or last) drag is over the quick terminal, which may hide before the drag's end is handled.</summary>
    internal bool DragOverQuick { get; set; }

    /// <summary>Whether a screen point is inside one of Zinc's visible windows (or a drag was released over the quick terminal).</summary>
    internal bool IsOverWindow(Windows.Graphics.PointInt32 point)
    {
        if (DragOverQuick)
        {
            return true;
        }

        foreach (var window in _quick is { IsQuickShown: true } ? _windows.Append(_quick) : _windows)
        {
            var (pos, size) = (window.AppWindow.Position, window.AppWindow.Size);
            if (window.AppWindow.IsVisible && point.X >= pos.X && point.X < pos.X + size.Width &&
                point.Y >= pos.Y && point.Y < pos.Y + size.Height)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A normal window other than <paramref name="window"/> (for test keys that drop a pane into another window).</summary>
    internal MainWindow? OtherWindow(MainWindow window) => _windows.FirstOrDefault(w => w != window);

    private MainWindow Track(MainWindow window)
    {
        _windows.Add(window);
        window.OnClosed(() =>
        {
            _windows.Remove(window);
            OnWindowClosed();
        });
        window.Activate();
        return window;
    }

    /// <summary>A normal window was activated, so it's the one the tray icon brings back first.</summary>
    internal void NoteActivated(MainWindow window)
    {
        if (_windows.Remove(window))
        {
            _windows.Add(window);
        }
    }

    /// <summary>
    /// After a window closes with no normal windows left, quits, unless the quick terminal
    /// can still be summoned or is showing. <c>quit-after-last-window-closed</c> overrides this.
    /// </summary>
    private void OnWindowClosed()
    {
        if (_quitting || _windows.Count > 0)
        {
            return;
        }

        var stay = _config.Global.QuitAfterLastWindowClosed is { } quit
            ? !quit
            : _hotkey?.IsRegistered == true || _quick?.IsQuickShown == true;
        Log.Write($"last window closed: {(stay ? "staying in the tray" : "quitting")}");
        if (!stay)
        {
            AskQuit();
        }
    }

    /// <summary>Quits when you ask to, first asking in the front window if commands are running.</summary>
    internal void AskQuit() => AskQuit(fresh: false);

    /// <summary>
    /// Quits, asking first if commands are running. With <paramref name="fresh"/>, it quits without saving the
    /// windows, so the next start opens a new one. With <paramref name="restartForUpdate"/>, the ready update
    /// installs and Zinc starts again (Updater.RestartNow).
    /// </summary>
    internal async void AskQuit(bool fresh, bool restartForUpdate = false)
    {
        if (_config.Global.ConfirmQuit)
        {
            // The quick terminal owns a separate window, even when hidden in the tray.
            var quick = _quick;
            var prompt = ClosePrompt.ForQuit(_windows.SelectMany(w => w.RunningCommands()).Select(c => c.Text),
                quick?.RunningCommands().Select(c => c.Text) ?? [], fresh, restartForUpdate);
            if (prompt != null)
            {
                var front = quick is { IsQuickShown: true } ? quick : _windows.LastOrDefault() ?? quick;
                if (front == null)
                {
                    return;
                }

                if (!front.IsQuickShown && front == quick)
                {
                    front.ShowQuick();
                }
                else
                {
                    front.Activate();
                }

                if (!await front.ShowClosePrompt(prompt))
                {
                    return;
                }
            }
        }

        Ui.Guard("quitting", () => Quit(fresh, restartForUpdate));
    }

    /// <summary>Closes every window (ending their shells) and exits.</summary>
    internal void Quit() => Quit(fresh: false);

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _handoffStartTimer;

    /// <summary>
    /// Receives consoles Windows hands over while Zinc is the default terminal (registered with
    /// COM whenever Zinc runs, which is harmless otherwise because only that setting points Windows here), and
    /// keeps the registration pointing at this exe (installs are versioned folders). Test runs
    /// (ZINC_CONFIG) don't, unless ZINC_DEFTERM_TEST=1, so they never take a real console.
    /// </summary>
    private void ListenForConsoles()
    {
        var test = Environment.GetEnvironmentVariable("ZINC_DEFTERM_TEST") == "1";
        if (Environment.GetEnvironmentVariable("ZINC_CONFIG") is { Length: > 0 } && !test)
        {
            return;
        }

        try
        {
            var dt = Zinc.Pty.DefaultTerminal.ForUser();
            if (dt.Current() == Zinc.Pty.DefaultTerminal.State.Zinc && Environment.ProcessPath is { } exe)
            {
                dt.Register(exe);
            }
        }
        catch (Exception ex)
        {
            Log.Write($"default terminal: couldn't check the registration: {ex.Message}");
        }

        var dq = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        TerminalHandoff.Received = (pty, title) => dq.SafeEnqueue(() => OpenHandedOver(pty, title));
        TerminalHandoff.StartListening(test ? Zinc.Pty.DefaultTerminal.TestClsid : Zinc.Pty.DefaultTerminal.Clsid);
    }

    /// <summary>Opens a console handed over, as a tab in the window used last or in a window of its own.</summary>
    private void OpenHandedOver(Zinc.Pty.ConPty pty, string title)
    {
        _handoffStartTimer?.Stop();
        if (_quitting)
        {
            pty.Dispose();
            return;
        }

        if (_windows.LastOrDefault() is { } window)
        {
            window.OpenHandedOver(pty, title);
        }
        else
        {
            Track(new MainWindow(_config, _keybindings, pty, title));
        }
    }

    private void Quit(bool fresh, bool restartForUpdate = false)
    {
        if (_quitting)
        {
            return;
        }

        if (fresh)
        {
            ForgetWindows();
        }
        else
        {
            SaveSession(); // before the windows start closing (each close would drop one)
        }

        _quitting = true;
        TerminalHandoff.StopListening();
        CliServer.Stop();
        foreach (var window in _windows.ToList())
        {
            window.CloseWithoutAsking();
        }

        _quick?.Close();
        _tray?.Dispose();
        _hotkey?.Dispose();
        _messageWindow?.Dispose();
        Updater.ApplyOnExit(restartForUpdate); // a downloaded update installs once this process ends
        Exit();
    }

    // ------------------------------------------------------- single instance

    private static readonly List<string[]> PendingLaunches = [];
    private static Microsoft.UI.Dispatching.DispatcherQueue? _launchQueue;

    /// <summary>
    /// Another launch of Zinc was handed to this process (Program), so this opens what it asked
    /// for. Called on a background thread, possibly before startup has finished.
    /// </summary>
    internal static void OnRedirectedLaunch(Microsoft.Windows.AppLifecycle.AppActivationArguments args)
    {
        var commandLine = (args.Data as Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs)?.Arguments ?? "";
        Log.Write($"single instance: {args.Kind} redirected here: [{commandLine}]");
        var argv = LaunchArguments(commandLine);
        lock (PendingLaunches)
        {
            if (_launchQueue == null)
            {
                PendingLaunches.Add(argv);
                return;
            }
        }

        _launchQueue.SafeEnqueue(() => Instance.OpenForLaunch(argv));
    }

    /// <summary>Starts handling redirected launches on the UI thread, including any that came during startup.</summary>
    private void AcceptRedirectedLaunches()
    {
        lock (PendingLaunches)
        {
            _launchQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            foreach (var argv in PendingLaunches)
            {
                _launchQueue.SafeEnqueue(() => OpenForLaunch(argv));
            }

            PendingLaunches.Clear();
        }
    }

    /// <summary>
    /// Opens what a later launch asks for. That's its command, if it gave one. Otherwise it's the saved windows
    /// when none is open (Zinc was in the tray), or else a new window.
    /// </summary>
    private void OpenForLaunch(string[] argv)
    {
        if (_quitting)
        {
            return;
        }

        if (argv.Contains(Zinc.Pty.DefaultTerminal.EmbeddingFlag))
        {
            // Started by COM for a console while this process runs, and the console comes here through COM.
            return;
        }

        var request = LaunchRequest.Parse(argv);
        if (request.Action != LaunchAction.None)
        {
            HandleLaunch(request);
            return;
        }

        argv = [.. request.Command]; // without a leading "--"
        var profile = _config.DefaultProfile;
        if (argv.Length > 0)
        {
            // Its ZINC_SHELL stayed with the other process, and only its arguments came over.
            OpenWindow(profile, ShellResolver.Resolve(profile.Config, argv,
                name => name == "ZINC_SHELL" ? null : Environment.GetEnvironmentVariable(name)));
        }
        else if (_windows.Count > 0 || !RestoreSession())
        {
            OpenWindow(profile);
        }
    }

    /// <summary>A launch's arguments, without the executable (which unpackaged activations may include).</summary>
    private static string[] LaunchArguments(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return [];
        }

        var argv = SplitCommandLine(commandLine);
        var self = Path.GetFileName(Environment.ProcessPath ?? "zinc.exe");
        return argv.Length > 0 && Path.GetFileName(argv[0]).Equals(self, StringComparison.OrdinalIgnoreCase) ? argv[1..] : argv;
    }

    private static string[] SplitCommandLine(string commandLine)
    {
        var ptr = CommandLineToArgvW(commandLine, out var count);
        if (ptr == IntPtr.Zero)
        {
            return [];
        }

        try
        {
            var result = new string[count];
            for (var i = 0; i < count; i++)
            {
                result[i] = System.Runtime.InteropServices.Marshal.PtrToStringUni(System.Runtime.InteropServices.Marshal.ReadIntPtr(ptr, i * IntPtr.Size))!;
            }

            return result;
        }
        finally
        {
            LocalFree(ptr);
        }
    }

    [System.Runtime.InteropServices.LibraryImport("shell32.dll", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    private static partial IntPtr CommandLineToArgvW(string commandLine, out int count);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr memory);

    // ---------------------------------------------------------------- config

    private FileSystemWatcher? _configWatcher;

    // In a field, because an unreferenced DispatcherQueueTimer is collected and stops firing.
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _reloadTimer;

    /// <summary>
    /// Reloads the config shortly after it (an included file in its folder, or a scheme in its
    /// themes folder) is saved. Editors often write a file several times per save, and the
    /// watcher reports each one, so changes settle for a moment first.
    /// </summary>
    private void WatchConfig()
    {
        if (_configWatcher != null)
        {
            return;
        }

        var folder = Path.GetDirectoryName(_config.Path);
        if (folder == null || !Directory.Exists(folder))
        {
            return; // no config folder yet, so nothing to watch until the welcome page or settings window creates it
        }

        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _reloadTimer = queue.CreateTimer();
        _reloadTimer.Interval = TimeSpan.FromMilliseconds(300);
        _reloadTimer.IsRepeating = false;
        _reloadTimer.OnTick(_ => ReloadConfig());

        var themes = Path.Combine(folder, "themes") + Path.DirectorySeparatorChar;
        void OnChange(object sender, FileSystemEventArgs e)
        {
            // The folder also holds session.json, which is rewritten as windows change, so only .toml files and
            // themes count.
            var path = e.FullPath;
            if (path.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) || path.StartsWith(themes, StringComparison.OrdinalIgnoreCase))
            {
                queue.SafeEnqueue(() =>
                {
                    _reloadTimer.Stop();
                    _reloadTimer.Start();
                });
            }
        }

        _configWatcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        _configWatcher.Changed += OnChange;
        _configWatcher.Created += OnChange;
        _configWatcher.Deleted += OnChange;
        _configWatcher.Renamed += (s, e) => OnChange(s, e);
        _configWatcher.EnableRaisingEvents = true;
    }

    // Held here, because it's what raises ColorValuesChanged.
    private Windows.UI.ViewManagement.UISettings? _uiSettings;

    /// <summary>
    /// Follows Windows' app light/dark mode (Settings > Personalization > Colors). A
    /// <c>light:…,dark:…</c> theme switches sides through a config reload when the mode flips.
    /// </summary>
    private void WatchSystemScheme()
    {
        _uiSettings = new Windows.UI.ViewManagement.UISettings();
        ConfigFile.SystemScheme = CurrentSystemScheme();
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _uiSettings.ColorValuesChanged += (_, _) => dispatcher.SafeEnqueue(() => SetSystemScheme(CurrentSystemScheme()));
    }

    /// <summary>Windows is light or dark now (or a test says so with test:appearance-light or -dark).</summary>
    internal void SetSystemScheme(Ghostty.ColorScheme scheme)
    {
        if (scheme == ConfigFile.SystemScheme)
        {
            return; // an accent color change, say
        }

        ConfigFile.SystemScheme = scheme;
        Log.Write($"appearance: Windows is now {scheme.ToString().ToLowerInvariant()}{(_config.FollowsAppearance ? "; reloading the config" : "")}");
        if (_config.FollowsAppearance)
        {
            ReloadConfig();
        }
    }

    /// <summary>Light or dark apps, by Windows' own app background.</summary>
    private Ghostty.ColorScheme CurrentSystemScheme()
    {
        var background = _uiSettings!.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
        return background.R + background.G + background.B > 3 * 128 ? Ghostty.ColorScheme.Light : Ghostty.ColorScheme.Dark;
    }

    /// <summary>
    /// Reads the config again and applies it to every window. A file that isn't valid TOML (a
    /// save mid-edit) is only reported, and the settings in force stay.
    /// </summary>
    internal void ReloadConfig()
    {
        if (_quitting)
        {
            return;
        }

        _jumpIcons.Clear(); // a profile's icon or command may have changed

        var fresh = ConfigFile.Load(_config.Path);
        if (!fresh.HasErrors)
        {
            SetLogging(fresh.Global.Logging); // first, so this reload is in a log just turned on
        }

        Log.Write($"config: reloaded ({fresh.Warnings.Count} warning(s){(fresh.HasErrors ? ", not valid TOML: not applied" : "")})");
        foreach (var warning in fresh.Warnings)
        {
            Log.Write($"config: {warning}");
        }

        var windows = _quick != null ? _windows.Append(_quick).ToList() : _windows.ToList();
        _settings?.Refresh(fresh);
        if (fresh.HasErrors)
        {
            windows.ForEach(w => w.ShowConfigProblems(fresh, applied: false));
            return;
        }

        SystemFonts.Forget(); // a font named in the config may have been installed since

        var hotkeyChanged = fresh.Global.QuickTerminal.Hotkey != _config.Global.QuickTerminal.Hotkey;
        _config = fresh;
        AttentionDot.SetColors(fresh.Global);
        LoginStartup.Apply(fresh.Global.LaunchAtLogin);
        ExplorerIntegration.Apply(fresh.Global.ExplorerMenu);
        ApplyZnPath(fresh.Global.ZnOnPath);
        Updater.Schedule(fresh.Global.UpdateCheck);
        CanvasLifetime.SoftwareRendering = fresh.Global.SoftwareRendering; // terminals opened from now on
        SwapChainSurface.Enabled = fresh.Global.LowLatencyDrawing;
        SwapChainSurface.FreeHiddenAfter = fresh.Global.FreeHiddenMemory ? fresh.Global.FreeHiddenAfter : null;
        _keybindings.CopyFrom(fresh.Keybindings);
        windows.ForEach(w => w.ApplyConfig(fresh));
        if (hotkeyChanged)
        {
            _hotkey?.Dispose();
            _hotkey = null;
            SetUpQuickTerminal();
        }
    }

    // --------------------------------------------------------------- session

    private readonly string? _sessionPath = OwnSession(SessionStore.DefaultPath());

    /// <summary>
    /// The session file this run keeps, for settings backups. It's null for a test run, or when another process owns
    /// the file.
    /// </summary>
    internal string? SessionPath => _sessionPath;

    /// <summary>Writes the session now if it changed (a settings backup takes the file as it is).</summary>
    internal void SaveSessionNow() => SaveSession();

    // The settings window's place (saved with the session) and, for this run, its section.
    private WindowBounds? _settingsBounds;

    /// <summary>The settings window's preview is hidden (saved with the session).</summary>
    private bool _settingsPreviewHidden;
    private string? _settingsSection;
    private string? _savedSession;

    /// <summary>The command palette's recently run commands, shared by every window (saved with the session).</summary>
    internal Zinc.Commands.RecentCommands RecentCommands { get; private set; } = new();

    /// <summary>Folders shells reported lately, for the new-workspace page (saved with the session).</summary>
    internal RecentFolders RecentFolders { get; private set; } = new();

    private int _nextWorkspaceColor;

    /// <summary>The next color's turn for <c>workspace-colors = cycle</c> (shared by every window).</summary>
    internal int NextWorkspaceColor() => _nextWorkspaceColor++;

    /// <summary>Workspaces closed lately, for reopening (saved with the session).</summary>
    internal ClosedWorkspaces ClosedWorkspaces { get; private set; } = new();

    /// <summary>Windows closed lately, for reopening (saved with the session).</summary>
    internal ClosedWindows ClosedWindows { get; private set; } = new();

    /// <summary>The sizes the quick terminal's edges were dragged to, per monitor (saved with the session).</summary>
    internal QuickTerminalSizes QuickTerminalSizes { get; private set; } = new();

    /// <summary>
    /// Notes a window that's closing (before its terminals end), so it can be reopened. It doesn't when quitting
    /// (the session keeps every window) or when the window's last workspace left (nothing to bring back).
    /// </summary>
    internal void NoteClosedWindow(MainWindow window)
    {
        if (_quitting || window.CaptureState() is not { } state)
        {
            return;
        }

        var last = _windows.Count == 1 && ReferenceEquals(_windows[0], window) && _sessionPath != null && _config.Global.SaveState;
        var closed = new ClosedWindow(ClosedWindow.NameFor(window.WorkspaceTitles), state, DateTimeOffset.UtcNow) { WasLast = last };
        ClosedWindows.Note(closed);
        Log.Write($"closed window: {closed.Name} ({closed.Summary}){(last ? ", the last one" : "")}");
    }

    /// <summary>Opens the window closed last again, where it was, with its workspaces.</summary>
    internal void ReopenWindow()
    {
        if (ClosedWindows.All.FirstOrDefault() is not { } closed || !ClosedWindows.Take(closed))
        {
            return;
        }

        var window = new MainWindow(_config, _keybindings, closed.State);
        if (window.HasWorkspaces)
        {
            Track(window);
            Log.Write($"reopen window: {closed.Name} ({closed.Summary})");
        }
        else
        {
            window.Close();
            Log.Write($"reopen window: nothing of {closed.Name} could start");
        }
    }

    /// <summary>Recent commands come back even when the windows don't (a launch with a command).</summary>
    private void LoadRecentCommands()
    {
        var saved = _sessionPath != null && _config.Global.SaveState ? SessionStore.Load(_sessionPath) : null;
        if (saved?.RecentCommandIds is { } ids)
        {
            RecentCommands = new Zinc.Commands.RecentCommands(ids);
        }

        _settingsBounds = saved?.Settings;
        RecentFolders = new RecentFolders(saved?.RecentFolders);
        RecentProfiles = new RecentProfiles(saved?.RecentProfiles);
        ClosedWorkspaces = new ClosedWorkspaces(saved?.ClosedWorkspaces);
        ClosedWindows = new ClosedWindows(saved?.ClosedWindows);
        QuickTerminalSizes = new QuickTerminalSizes(saved?.QuickTerminalSizes);
        _settingsPreviewHidden = saved?.SettingsPreviewHidden ?? false;
    }

    // Held here, because a DispatcherQueueTimer nothing references is garbage-collected and stops firing.
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _sessionTimer;
    private static Mutex? _sessionOwner;

    /// <summary>
    /// The session file this process may restore and save. Only the first Zinc process running
    /// gets it. Normally a second launch never gets this far, because Program redirects it to the running
    /// one. This is the backstop if that fails, so two processes can't both reopen every window
    /// and overwrite each other's saves.
    /// </summary>
    private static string? OwnSession(string? path)
    {
        if (path == null)
        {
            return null;
        }

        _sessionOwner = new Mutex(initiallyOwned: true, @"Local\" + SessionStore.InstanceKey(path) + ".Session", out var first);
        if (!first)
        {
            Log.Write("session: another Zinc process owns it; not restoring or saving here");
            _sessionOwner.Dispose();
            _sessionOwner = null;
            return null;
        }

        SessionStore.TakeImported(path); // a settings backup's session, imported last run
        return path;
    }

    /// <summary>Reopens the windows saved last time, or returns false if there were none (or none reopened).</summary>
    private bool RestoreSession()
    {
        if (_sessionPath == null || !_config.Global.SaveState || SessionStore.Load(_sessionPath) is not { } session)
        {
            return false;
        }

        var opened = 0;
        foreach (var saved in session.Windows)
        {
            try
            {
                var window = new MainWindow(_config, _keybindings, saved);
                if (window.HasWorkspaces)
                {
                    Track(window);
                    opened++;
                }
                else
                {
                    window.Close();
                }
            }
            catch (Exception ex)
            {
                Log.Write($"session: couldn't reopen a window: {ex}");
            }
        }

        Log.Write($"session: reopened {opened} of {session.Windows.Count} window(s)");
        if (opened > 0)
        {
            // The last window closed came back with the session, so it can't be reopened again.
            foreach (var back in ClosedWindows.All.Where(c => c.WasLast).ToList())
            {
                ClosedWindows.Take(back);
            }
        }

        return opened > 0;
    }

    /// <summary>
    /// Saves the open windows every couple of seconds when they changed (cheap, since it's a few dozen
    /// tabs), so a crash or power loss keeps the layout too. Quit saves once more first.
    /// </summary>
    private void StartSavingSession()
    {
        if (_sessionPath == null || !_config.Global.SaveState)
        {
            return;
        }

        _sessionTimer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _sessionTimer.Interval = TimeSpan.FromSeconds(2);
        _sessionTimer.OnTick(_ =>
        {
            SaveSession();
            UpdateJumpList();
        });
        _sessionTimer.Start();
    }

    /// <summary>
    /// Forgets the saved windows (recent commands and the settings window's place stay), so the next start opens a
    /// new window.
    /// </summary>
    private void ForgetWindows()
    {
        if (_sessionPath == null)
        {
            return;
        }

        try
        {
            SessionStore.Save(_sessionPath, SessionStore.Serialize(
                new SessionState(SessionState.CurrentVersion, [], [.. RecentCommands.Ids], _settingsBounds, _settingsPreviewHidden,
                    [.. RecentFolders.All], [.. ClosedWorkspaces.All], [.. ClosedWindows.All], [.. QuickTerminalSizes.All],
                    [.. RecentProfiles.All])));
            Log.Write("session: windows forgotten; the next start opens a new one");
        }
        catch (Exception ex)
        {
            Log.Write($"session: forgetting failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes the open windows to session.json if they changed. With no windows open (the last
    /// one was closed, the app stays in the tray) the previous save stands, so that window comes back.
    /// </summary>
    private void SaveSession()
    {
        if (_sessionPath == null || _quitting || !_config.Global.SaveState)
        {
            return;
        }

        try
        {
            var windows = _windows.Select(w => w.CaptureState()).OfType<WindowState>().ToList();
            if (windows.Count == 0)
            {
                return;
            }

            var json = SessionStore.Serialize(new SessionState(SessionState.CurrentVersion, windows, [.. RecentCommands.Ids], _settingsBounds,
                _settingsPreviewHidden, [.. RecentFolders.All], [.. ClosedWorkspaces.All], [.. ClosedWindows.All], [.. QuickTerminalSizes.All],
                [.. RecentProfiles.All]));
            if (json != _savedSession)
            {
                SessionStore.Save(_sessionPath, json);
                _savedSession = json;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"session: save failed: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ tray

    private void SetUpTray()
    {
        _tray = new TrayIcon(_messageWindow!, Path.Combine(AppContext.BaseDirectory, "Assets", "Zinc.ico"));
        _tray.Activated += ShowWindows;
        _tray.NotificationClicked += () => _notificationClicked?.Invoke();
        _tray.BuildMenu = () =>
        {
            var quickLabel = _quick?.IsQuickShown == true ? "Hide quick terminal" : "Show quick terminal";
            if (_hotkeyChord is { } chord)
            {
                quickLabel += "\t" + HotkeyName(chord);
            }

            return
            [
                new TrayIcon.MenuItem("New window", OpenNewWindow),
                new TrayIcon.MenuItem("Reopen closed window", ReopenWindow, ClosedWindows.All.Count > 0),
                new TrayIcon.MenuItem(quickLabel, ToggleQuickTerminalFromTray),
                new TrayIcon.MenuItem("Settings", () => ShowSettings()),
                null,
                new TrayIcon.MenuItem("Quit Zinc", AskQuit),
            ];
        };
    }

    private Action? _notificationClicked;

    /// <summary>
    /// A Windows notification (through the tray icon); clicking it runs <paramref name="clicked"/>
    /// (the newest notification's, as Windows shows one at a time).
    /// </summary>
    internal void Notify(string title, string body, Action clicked)
    {
        if (_tray == null)
        {
            return;
        }

        _notificationClicked = clicked;
        _tray.ShowNotification(title, body);
        Log.Write($"notify: {title} / {body}");
    }

    /// <summary>
    /// On a tray click, brings back the most recently used window, or else the saved ones, or else opens one.
    /// </summary>
    private void ShowWindows()
    {
        if (_windows.Count == 0)
        {
            if (!RestoreSession())
            {
                OpenWindow(_config.DefaultProfile);
            }

            return;
        }

        var window = _windows[^1];
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        window.Activate();
    }

    private void ToggleQuickTerminalFromTray()
    {
        // The menu has focus, so the quick window is never "active" here, so this goes by visibility.
        if (_quick?.IsQuickShown == true)
        {
            _quick.HideQuick();
        }
        else
        {
            ToggleQuickTerminal();
        }
    }

    // ------------------------------------------------------- quick terminal

    private void SetUpQuickTerminal()
    {
        try
        {
            _hotkeyChord = GlobalHotkey.Parse(_config.Global.QuickTerminal.Hotkey);
        }
        catch (FormatException ex)
        {
            Log.Write($"quick terminal: bad hotkey: {ex.Message}");
            return;
        }

        _hotkey = new HotkeyListener(_messageWindow!, _hotkeyChord.Value);
        _hotkey.Pressed += ToggleQuickTerminal;
        _hotkey.TryRegister();
    }

    /// <summary>
    /// Null when the quick terminal hotkey is registered (or disabled); otherwise its
    /// display name, e.g. "Win+`", so windows can say it's taken. Retries registration
    /// first, because another app may have released it since.
    /// </summary>
    internal string? UnavailableQuickTerminalHotkey()
    {
        if (_hotkey == null || _hotkey.TryRegister())
        {
            return null;
        }

        return HotkeyName(_hotkeyChord!.Value);
    }

    internal void ToggleQuickTerminal()
    {
        if (_quick == null)
        {
            var profile = _config.DefaultProfile;
            _quick = new MainWindow(_config, _keybindings, profile, ShellResolver.ForProfile(profile.Config), quick: true);
            var quick = _quick;
            _quick.OnClosed(() =>
            {
                if (_quick == quick)
                {
                    _quick = null;
                }

                OnWindowClosed();
            });
            _quick.ShowQuick();
        }
        else if (_quick.IsQuickShownAndActive)
        {
            _quick.HideQuick();
        }
        else
        {
            _quick.ShowQuick();
        }
    }

    private static string HotkeyName(GlobalHotkey hotkey)
    {
        var name = new KeyChord(hotkey.Key,
            (hotkey.Modifiers & GlobalHotkey.Control) != 0,
            (hotkey.Modifiers & GlobalHotkey.Alt) != 0,
            (hotkey.Modifiers & GlobalHotkey.Shift) != 0).ToString();
        return (hotkey.Modifiers & GlobalHotkey.Win) != 0 ? "Win+" + name : name;
    }
}
