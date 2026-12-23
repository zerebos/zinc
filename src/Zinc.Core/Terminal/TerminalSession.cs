using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Zinc.Ghostty;
using Zinc.Input;
using Zinc.Pty;

namespace Zinc.Terminal;

/// <summary>
/// Binds a libghostty-vt terminal to a ConPTY child process.
///
/// Threading: PTY output is parsed on the ConPTY reader thread while the UI
/// thread renders and encodes input. libghostty-vt handles are not thread
/// safe, so every call touching <see cref="Handle"/> must hold <see cref="Lock"/>.
/// </summary>
public sealed unsafe partial class TerminalSession : IDisposable
{
    public readonly object Lock = new();

    private readonly nint _terminal;
    private readonly nint _keyEncoder;
    private readonly nint _keyEvent;
    private readonly nint _mouseEncoder;
    private readonly nint _mouseEvent;
    private byte[]? _lastMotionReport; // the last motion report sent, or null after any other mouse event
    private GCHandle _self;
    private ConPty? _pty;
    private GhosttySizeReportSize _size;
    private bool _titleDirty;
    private bool _pwdDirty;
    private bool _bell;
    private bool _disposed;

    /// <summary>New output was parsed, so the view should redraw. Raised on the reader thread.</summary>
    public event Action? OutputProcessed;

    /// <summary>The OSC 0/2 title changed. Raised on the reader thread.</summary>
    public event Action? TitleChanged;

    /// <summary>
    /// The shell reported a different working directory (<see cref="ReportedDirectory"/>), or reports started or
    /// stopped coming from another machine (<see cref="RemoteHost"/>). Raised after the write.
    /// </summary>
    public event Action? DirectoryChanged;

    /// <summary>BEL received. Raised on the reader thread.</summary>
    public event Action? Bell;

    /// <summary>The child process exited. Raised on a background thread.</summary>
    public event Action<uint>? ProcessExited;

    /// <summary>
    /// Receives text a program copies with OSC 52. Called on the reader thread while the
    /// terminal is locked, so hand the text off rather than touch the terminal. Null denies.
    /// </summary>
    public Action<string>? ClipboardWriter { get; set; }

    /// <summary>
    /// Answers OSC 52 clipboard reads with the clipboard's text (null when it can't be read).
    /// With a prompt, capture the text before asking, outside the terminal lock. Null denies.
    /// </summary>
    public Func<string?>? ClipboardReader { get; set; }

    /// <summary>
    /// With <c>clipboard-read = ask</c>, this is asked before each clipboard read a program sends, and it
    /// may block for the answer (the program's output waits, but the terminal isn't locked). It's called
    /// on the thread feeding output. When it's null, <see cref="ClipboardReader"/> alone decides.
    /// </summary>
    public Func<string, ClipboardReadAnswer>? ClipboardConsent { get; set; }

    private volatile bool _clipboardReadsAllowed;

    // No decision means no prompt applied to these bytes. A decision with no text means access was denied.
    private readonly record struct ClipboardDecision(string? Text);
    private ClipboardDecision? _clipboardDecision;

    /// <param name="generation">Whether colors 16-255 are made from the scheme's 16 (<c>palette-generate</c>).</param>
    public TerminalSession(ushort cols, ushort rows, TerminalTheme theme, PaletteGeneration generation = default)
    {
        _generation = generation;
        LibraryVersion.EnsureCompatible();
        Check(Native.TerminalNew(0, out _terminal, cols, rows));
        _self = GCHandle.Alloc(this);

        Native.TerminalSet(_terminal, TerminalOption.Userdata, (void*)GCHandle.ToIntPtr(_self));
        Native.TerminalSet(_terminal, TerminalOption.WritePty,
            (delegate* unmanaged[Cdecl]<nint, nint, byte*, nuint, void>)&OnWritePty);
        Native.TerminalSet(_terminal, TerminalOption.TitleChanged,
            (delegate* unmanaged[Cdecl]<nint, nint, void>)&OnTitleChanged);
        // OSC 7 / OSC 9;9 / OSC 1337 CurrentDir: where the shell says it is (see ReportedDirectory).
        Native.TerminalSet(_terminal, TerminalOption.PwdChanged,
            (delegate* unmanaged[Cdecl]<nint, nint, void>)&OnPwdChanged);
        Native.TerminalSet(_terminal, TerminalOption.Bell,
            (delegate* unmanaged[Cdecl]<nint, nint, void>)&OnBell);
        // Without this, libghostty suppresses XTWINOPS size replies (CSI 14/16/18 t)
        // and the report sent when an app enables in-band resize (mode 2048).
        Native.TerminalSet(_terminal, TerminalOption.Size,
            (delegate* unmanaged[Cdecl]<nint, nint, GhosttySizeReportSize*, byte>)&OnSize);
        _size = new GhosttySizeReportSize { Columns = cols, Rows = rows };
        // OSC 52 (and OSC 1337 Copy / OSC 5522) clipboard access; see ClipboardWriter/Reader.
        Native.TerminalSet(_terminal, TerminalOption.ClipboardWrite,
            (delegate* unmanaged[Cdecl]<nint, nint, GhosttyClipboardWrite*, void>)&OnClipboardWrite);
        Native.TerminalSet(_terminal, TerminalOption.ClipboardRead,
            (delegate* unmanaged[Cdecl]<nint, nint, GhosttyClipboardRead*, void>)&OnClipboardRead);
        InstallNotificationCallbacks(); // OSC 9 / 777 notifications, OSC 9;4 progress

        // libghostty's own palette, read before a theme changes it, because reading its "default" palette
        // later returns whatever was last set, so a theme change couldn't restore entries.
        fixed (GhosttyColorRgb* p = _builtinPalette)
        {
            Native.TerminalGet(_terminal, TerminalData.ColorPaletteDefault, p);
        }

        ApplyTheme(theme);

        if (ConPty.UsesBundledConpty)
        {
            // The bundled ConPTY measures widths by grapheme cluster, so we do the same
            // and emoji sequences (ZWJ, flags, skin tones) occupy matching cells.
            var grapheme = new GhosttyTerminalModeConfig { Mode = GhosttyMode.GraphemeCluster, Value = 1 };
            Native.TerminalSet(_terminal, TerminalOption.ModeDefault, &grapheme);
        }

        nuint scrollback = Config.DefaultScrollbackLines;
        Native.TerminalSet(_terminal, TerminalOption.ScrollbackMaxLines, &scrollback);
        // libghostty prunes at whichever limit comes first, and its default byte limit keeps about one page of history,
        // so the byte limit is turned off. Lines are the limit users think in. SIZE_MAX means no limit, while NULL would
        // restore the default.
        var noByteLimit = nuint.MaxValue;
        Native.TerminalSet(_terminal, TerminalOption.ScrollbackMaxBytes, &noByteLimit);

        // Kitty graphics are on once storage is allowed. Besides inline data (t=d), programs may
        // name a file to load (t=f, as fastfetch's kitty-direct does) or a temp file we delete after
        // (t=t, only inside %TEMP%). A program can read those files itself anyway. Paths from
        // WSL or a remote host simply fail to load. Shared memory stays off.
        KittyImages.InstallPngDecoder();
        var storageLimit = KittyImages.StorageLimit;
        Native.TerminalSet(_terminal, TerminalOption.KittyImageStorageLimit, &storageLimit);
        byte fileMedium = 1;
        Native.TerminalSet(_terminal, TerminalOption.KittyImageMediumFile, &fileMedium);
        var temp = Encoding.UTF8.GetBytes(Path.GetTempPath());
        fixed (byte* p = temp)
        {
            var tempDir = new GhosttyString { Ptr = (nint)p, Len = (nuint)temp.Length };
            Native.TerminalSet(_terminal, TerminalOption.KittyImageMediumTempFile, &tempDir);
        }

        // ConPTY keeps its own screen without scrollback, so a resize must not pull rows back out of
        // our scrollback, or the two disagree about what's on screen (libghostty names ConPTY as
        // the reason for this option).
        byte pullScrollback = 0;
        Native.TerminalSet(_terminal, TerminalOption.ResizePullScrollback, &pullScrollback);

        // Who we are, for programs that ask (XTVERSION, CSI > q): "zinc <version>", lowercase
        // like TERM_PROGRAM (and Ghostty's own "ghostty 1.x"). libghostty's default is "libghostty".
        Native.TerminalSet(_terminal, TerminalOption.Xtversion, (delegate* unmanaged[Cdecl]<nint, nint, GhosttyString>)&OnXtversion);

        // Light or dark, for programs that ask (CSI ? 996 n). See `SetColorScheme`.
        Native.TerminalSet(_terminal, TerminalOption.ColorScheme, (delegate* unmanaged[Cdecl]<nint, nint, ColorScheme*, byte>)&OnColorScheme);

        // Synchronized output (mode 2026). See `RenderHeld`.
        Native.TerminalSet(_terminal, TerminalOption.RenderHold, (delegate* unmanaged[Cdecl]<nint, nint, byte, void>)&OnRenderHold);

        Check(Native.KeyEncoderNew(0, out _keyEncoder));
        Check(Native.KeyEventNew(0, out _keyEvent));
        Check(Native.MouseEncoderNew(0, out _mouseEncoder));
        Check(Native.MouseEventNew(0, out _mouseEvent));
    }

    /// <summary>
    /// The raw GhosttyTerminal handle. Only use while holding <see cref="Lock"/>. Internal, so the app reaches the
    /// terminal through this class's methods, which check that the session is still open.
    /// </summary>
    internal nint Handle => _terminal;

    /// <summary>
    /// True once <see cref="Dispose"/> has freed the terminal. Read it under <see cref="Lock"/>, in the same lock as
    /// the work it guards.
    /// </summary>
    public bool IsDisposed => _disposed;

    public bool HasExited { get; private set; }

    /// <summary>The child's process id, or 0 before <see cref="Start"/>.</summary>
    public int ProcessId => _pty?.ProcessId ?? 0;

    /// <summary>Test hook: observes every reply libghostty writes back to the PTY.</summary>
    internal Action<byte[]>? PtyReplyObserver;

    /// <param name="environment">
    /// Variables to set (or remove, when the value is null) for this child only, over
    /// <see cref="ChildEnvironment.Terminal"/>.
    /// </param>
    public void Start(string commandLine, string? workingDirectory, ushort cols, ushort rows,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        // The child gets the terminal's variables through its own environment block. Zinc's process keeps the
        // environment it was started with, so the other programs Zinc starts (an editor, Explorer) don't get them.
        var child = new Dictionary<string, string?>(ChildEnvironment.Terminal, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in environment ?? new Dictionary<string, string?>())
        {
            child[name] = value;
        }

        Attach(new ConPty(commandLine, workingDirectory, (short)cols, (short)rows, child));
        _ptySentSize = ((short)cols, (short)rows); // (a handed-over console's size is unknown, so Attach leaves it unset)
    }

    /// <summary>
    /// Takes a console Zinc didn't start (one handed over as the default terminal) and starts
    /// reading it. Resize the session after, so its program learns the pane's size.
    /// </summary>
    public void Attach(ConPty pty)
    {
        _pty = pty;
        _pty.OutputReceived += OnPtyOutput;
        _pty.Exited += code =>
        {
            HasExited = true;
            ProcessExited?.Invoke(code);
        };
        _pty.Begin();
    }

    private readonly FileStream? _trace = OpenTrace();

    private static int _traces;

    /// <summary>
    /// Set ZINC_TRACE=&lt;file&gt; to record raw PTY output for debugging. Terminals can't share a file, so each one after
    /// the first records to a numbered file next to it (trace-2.bin, trace-3.bin).
    /// </summary>
    private static FileStream? OpenTrace()
    {
        if (Environment.GetEnvironmentVariable("ZINC_TRACE") is not { Length: > 0 } path)
        {
            return null;
        }

        if (Interlocked.Increment(ref _traces) is var n and > 1)
        {
            path = Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetFileNameWithoutExtension(path)}-{n}{Path.GetExtension(path)}");
        }

        return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
    }

    private void OnPtyOutput(ReadOnlySpan<byte> data)
    {
        if (_trace != null)
        {
            _trace.Write(data);
            _trace.Flush();
        }

        Feed(data);
    }

    /// <summary>
    /// Programs' screen flashes (reverse video on and straight off) ring the bell instead of
    /// inverting the screen (<see cref="ScreenFlashFilter"/>). Config: <c>screen-flash-bell</c>.
    /// </summary>
    public bool CatchScreenFlash { get; set; }

    private readonly ScreenFlashFilter _flash = new();

    /// <summary>Guards <see cref="_flash"/> and keeps output in order between reads and its expiry timer.</summary>
    private readonly object _flashLock = new();

    private Timer? _flashTimer;

    /// <summary>
    /// Feeds output from the program (or ours). With <see cref="ClipboardConsent"/> set, each clipboard read
    /// waits for its answer and is then fed on its own with the approved snapshot.
    /// </summary>
    private void Feed(ReadOnlySpan<byte> data)
    {
        while (ClipboardConsent is { } consent && ClipboardReadRequest.TryFind(data, out var start, out var end))
        {
            FeedFiltered(data[..start]);
            string? approved = null;
            try
            {
                if (ClipboardReader?.Invoke() is { } snapshot)
                {
                    var answer = _clipboardReadsAllowed ? ClipboardReadAnswer.Once : consent(snapshot);
                    if (answer == ClipboardReadAnswer.InThisTab)
                    {
                        _clipboardReadsAllowed = true;
                    }

                    if (answer is ClipboardReadAnswer.Once or ClipboardReadAnswer.InThisTab)
                    {
                        approved = snapshot;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write($"clipboard read: asking failed: {ex.Message}");
            }

            Log.Write($"clipboard read: {(approved != null ? "allowed" : "denied")}");
            FeedFiltered(data[start..end], new ClipboardDecision(approved));
            data = data[end..];
        }

        FeedFiltered(data);
    }

    private void FeedFiltered(ReadOnlySpan<byte> data, ClipboardDecision? decision = null)
    {
        lock (_flashLock)
        {
            // With nothing held and no flash sequence in sight (nearly every read), the data goes straight through
            // without copies.
            if (!_flash.Waiting && (!CatchScreenFlash || !ScreenFlashFilter.Concerns(data)))
            {
                Process(data, flashBell: false, decision);
                return;
            }

            var now = Environment.TickCount64;
            var flashes = 0;
            // (When the filter is turned off while something is held, the held bytes go first, then the data as usual.)
            var filtered = CatchScreenFlash ? _flash.Filter(data, now, out flashes) : [.. _flash.TakeExpired(long.MaxValue), .. data];
            Process(filtered, flashBell: flashes > 0, decision);
            if (_flash.Waiting)
            {
                _flashTimer ??= new Timer(_ => ExpireFlash());
                _flashTimer.Change(ScreenFlashFilter.FlashMs + 10, Timeout.Infinite);
            }
        }
    }

    /// <summary>
    /// Runs when the flash filter's wait is over, and applies what it held (reverse video after all, or a partial
    /// sequence).
    /// </summary>
    private void ExpireFlash()
    {
        try
        {
            lock (_flashLock)
            {
                var due = _flash.TakeExpired(Environment.TickCount64);
                if (due.Length > 0 && !_disposed)
                {
                    Process(due, flashBell: false);
                }

                if (_flash.Waiting)
                {
                    _flashTimer?.Change(ScreenFlashFilter.FlashMs, Timeout.Infinite);
                }
            }
        }
        catch (Exception ex)
        {
            // This is a thread-pool callback, where an escaped exception would end the process.
            Log.Write($"screen flash: {ex.Message}");
        }
    }

    /// <summary>Parses output, then acts on what it changed (title, directory, bell).</summary>
    private void Process(ReadOnlySpan<byte> data, bool flashBell, ClipboardDecision? decision = null)
    {
        var titleChanged = false;
        var directoryChanged = false;
        bool bell, commandsChanged;
        bool? hold;
        lock (Lock)
        {
            if (_disposed)
            {
                return;
            }

            _pty?.UpdateInputMode(data);
            if (decision == null)
            {
                WriteWithMarks(data);
            }
            else
            {
                _clipboardDecision = decision;
                try
                {
                    WriteWithMarks(data);
                }
                finally
                {
                    _clipboardDecision = null;
                }
            }

            commandsChanged = _commandsChanged;
            _commandsChanged = false;

            // Callbacks fire mid-parse, so read derived state only once the
            // write has finished.
            // The title change is only noted here. The view reads the title when it gets to it (`TakeTitle`), once
            // per notice.
            if (_titleDirty)
            {
                _titleDirty = false;
                titleChanged = Interlocked.Exchange(ref _titleNoticePending, 1) == 0;
            }

            if (_pwdDirty)
            {
                _pwdDirty = false;
                directoryChanged = TakeReportedDirectory(ReadString(TerminalData.Pwd));
            }

            directoryChanged |= _leftRemote;
            _leftRemote = false;

            bell = _bell || flashBell;
            _bell = false;
            hold = _holdChanged;
            _holdChanged = null;
        }

        if (hold is { } held)
        {
            RenderHoldChanged?.Invoke(held);
        }

        if (titleChanged)
        {
            TitleChanged?.Invoke();
        }

        if (directoryChanged)
        {
            DirectoryChanged?.Invoke();
        }

        AnnounceCommands(commandsChanged);
        AnnounceNotifications();

        if (bell)
        {
            Bell?.Invoke();
        }

        OutputProcessed?.Invoke();
    }

    /// <summary>Whether programs are told the colors are dark (<see cref="SetColorScheme"/>).</summary>
    private bool _dark = true;

    /// <summary>How many lines are kept above the screen (fewer prunes the oldest at the next write).</summary>
    public void SetScrollback(int lines)
    {
        lock (Lock)
        {
            if (!_disposed)
            {
                nuint value = (nuint)Math.Max(0, lines);
                Native.TerminalSet(_terminal, TerminalOption.ScrollbackMaxLines, &value);
            }
        }
    }

    /// <summary>
    /// The cursor programs get until they choose one (DECSCUSR) and after they reset it. It applies
    /// at once while the cursor is still the default.
    /// </summary>
    /// <param name="atPrompt">
    /// The shape while the shell waits at its prompt (shell integration's marks say when), or null for the same shape.
    /// </param>
    public void SetCursorDefaults(CursorStyle style, bool blink, CursorStyle? atPrompt = null)
    {
        lock (Lock)
        {
            _cursorDefaults = (style, blink, atPrompt);
            ApplyCursorDefaults();
        }
    }

    private (CursorStyle Style, bool Blink, CursorStyle? AtPrompt) _cursorDefaults = (CursorStyle.Block, false, null);

    /// <summary>
    /// Applies the default cursor for now, which is the prompt's while the shell waits at one, or else the usual. A
    /// program's own choice (DECSCUSR: vim, a shell's vi mode) wins over either. Hold the lock.
    /// </summary>
    private void ApplyCursorDefaults()
    {
        if (_disposed)
        {
            return;
        }

        var (usual, blinking, atPrompt) = _cursorDefaults;
        var style = _promptState is PromptState.Prompt or PromptState.Input && atPrompt is { } prompt ? prompt : usual;
        var b = (byte)(blinking ? 1 : 0);
        Native.TerminalSet(_terminal, TerminalOption.DefaultCursorStyle, &style);
        Native.TerminalSet(_terminal, TerminalOption.DefaultCursorBlink, &b);
    }

    /// <summary>
    /// Whether this pane's colors are dark, as programs are told. Programs ask (CSI ? 996 n), or
    /// subscribe to changes (mode 2031), which this method then reports (CSI ? 997 ; 1|2 n).
    /// </summary>
    public void SetColorScheme(bool dark)
    {
        byte[]? report = null;
        lock (Lock)
        {
            if (_disposed || dark == _dark)
            {
                return;
            }

            _dark = dark;
            if (GetMode(GhosttyMode.ColorSchemeReport))
            {
                var buffer = stackalloc byte[32];
                if (Native.ColorSchemeReportEncode(dark ? ColorScheme.Dark : ColorScheme.Light, buffer, 32, out var written) == GhosttyResult.Success)
                {
                    report = new ReadOnlySpan<byte>(buffer, (int)written).ToArray();
                }
            }
        }

        if (report != null)
        {
            PtyReplyObserver?.Invoke(report);
            _pty?.WriteReply(report);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnColorScheme(nint terminal, nint userdata, ColorScheme* scheme)
    {
        *scheme = FromUserdata(userdata)._dark ? ColorScheme.Dark : ColorScheme.Light;
        return 1;
    }

    /// <summary>
    /// Changes the terminal's colors while it runs (a config reload): the default foreground,
    /// background, cursor and palette. Colors a program set itself (OSC 4/10/11) stay.
    /// </summary>
    public void SetTheme(TerminalTheme theme, PaletteGeneration generation = default)
    {
        lock (Lock)
        {
            if (!_disposed)
            {
                _generation = generation;
                ApplyTheme(theme);
            }
        }

        OutputProcessed?.Invoke(); // redraw
    }

    private readonly GhosttyColorRgb[] _builtinPalette = new GhosttyColorRgb[256];
    private PaletteGeneration _generation;

    private static readonly Lazy<GhosttyColorRgb[]> BuiltinBase = new(() =>
    {
        // libghostty's own palette, read from a throwaway terminal before any theme changes it.
        var palette = new GhosttyColorRgb[256];
        if (Native.TerminalNew(0, out var terminal, 1, 1) == GhosttyResult.Success)
        {
            try
            {
                fixed (GhosttyColorRgb* p = palette)
                {
                    Native.TerminalGet(terminal, TerminalData.ColorPaletteDefault, p);
                }
            }
            finally
            {
                Native.TerminalFree(terminal);
            }
        }

        return palette[..16];
    });

    /// <summary>libghostty's built-in 16 base colors (what a scheme that doesn't set them shows).</summary>
    public static IReadOnlyList<GhosttyColorRgb> BuiltinBaseColors => BuiltinBase.Value;

    private void ApplyTheme(TerminalTheme theme)
    {
        var fg = theme.Foreground;
        var bg = theme.Background;
        var cursor = theme.Cursor;
        Native.TerminalSet(_terminal, TerminalOption.ColorForeground, &fg);
        Native.TerminalSet(_terminal, TerminalOption.ColorBackground, &bg);
        Native.TerminalSet(_terminal, TerminalOption.ColorCursor, &cursor);

        // libghostty takes the whole 256-color table: its built-in one, then the theme's entries.
        // Always set, so entries a new theme doesn't define go back to the built-in colors.
        var palette = (GhosttyColorRgb[])_builtinPalette.Clone();
        fixed (GhosttyColorRgb* p = palette)
        {
            foreach (var (index, color) in theme.Palette)
            {
                p[index] = color;
            }

            if (_generation.Generate)
            {
                // Colors 16-255 are made from the scheme's 16 and its background and foreground (Ghostty's
                // palette-generate), except entries the scheme or the config set themselves.
                var skip = stackalloc ulong[4];
                foreach (var index in theme.Palette.Keys.Where(i => i is >= 16 and < 256))
                {
                    skip[index / 64] |= 1UL << (index % 64);
                }

                Native.ColorPaletteGenerate(p, skip, &bg, &fg, _generation.Harmonious ? (byte)1 : (byte)0, p);
            }

            Native.TerminalSet(_terminal, TerminalOption.ColorPalette, p);
        }
    }

    /// <summary>
    /// The working directory the shell last reported on this PC (OSC 7's file:// URI, or OSC 9;9 / 1337's
    /// bare path), as sent, or null until the shell reports one or after it clears it. Decode it with
    /// <see cref="Zinc.Terminal.ShellDirectory.Parse"/>. A report from another machine (ssh) leaves it as it
    /// was, so new tabs still start where you ran ssh from. That machine is <see cref="RemoteHost"/>.
    /// </summary>
    public string? ReportedDirectory { get; private set; }

    /// <summary>The machine the last folder report came from when it wasn't this PC (a shell over ssh), or null.</summary>
    public string? RemoteHost { get; private set; }

    /// <summary>
    /// That remote report, as sent. <see cref="RecheckReportedDirectory"/> takes it once its host is known to be local.
    /// </summary>
    private string? _remoteReport;

    /// <summary>
    /// Notes a folder report (under the lock). True when <see cref="ReportedDirectory"/> or <see cref="RemoteHost"/>
    /// changed, because going into ssh changes no local folder but does change what the tab shows.
    /// </summary>
    private bool TakeReportedDirectory(string? reported)
    {
        if (ShellDirectory.RemoteHost(reported) is { } host)
        {
            var arrived = host != RemoteHost;
            if (arrived)
            {
                Log.Write($"folder: reports from {host} ignored (not this PC)");
            }

            RemoteHost = host;
            _remoteReport = reported;
            return arrived;
        }

        var left = RemoteHost != null;
        RemoteHost = null;
        _remoteReport = null;
        var changed = reported != ReportedDirectory;
        ReportedDirectory = reported;
        return changed || left;
    }

    /// <summary>
    /// The prompt-mark options of the shell last prompting while folder reports were local (see
    /// <see cref="NoteLocalPrompt"/>), or null until one has.
    /// </summary>
    private string? _localPromptSignature;

    /// <summary>
    /// Set when a prompt ended the ssh session (<see cref="NoteLocalPrompt"/>), so <see cref="DirectoryChanged"/> is
    /// raised after the write.
    /// </summary>
    private bool _leftRemote;

    /// <summary>
    /// Notes a prompt (under the lock), where <paramref name="entered"/> means it's the prompt of a shell just started
    /// from a command. Back at the prompt of the shell that prompted while folder reports were local, the ssh session
    /// has ended. This catches that, because a shell that reports its folder only when it changes (zsh does) wouldn't
    /// say so. Two shells with the same mark options (no <c>aid</c>) look alike here, as they do to command tracking,
    /// so the remote shell's prompt then ends the ssh session early.
    /// </summary>
    private void NoteLocalPrompt(string signature, bool entered)
    {
        if (RemoteHost == null)
        {
            if (!entered)
            {
                _localPromptSignature = signature;
            }
        }
        else if (signature == _localPromptSignature)
        {
            Log.Write($"folder: back from {RemoteHost} (a local prompt)");
            RemoteHost = null;
            _remoteReport = null;
            _leftRemote = true;
        }
    }

    /// <summary>
    /// Takes the last folder report ignored as remote if its host now counts as this PC (a WSL distro's own host
    /// name, learned from its wsl.conf after the shell's first prompt). Raises <see cref="DirectoryChanged"/> then.
    /// </summary>
    public void RecheckReportedDirectory()
    {
        bool changed;
        lock (Lock)
        {
            if (_remoteReport is not { } reported || ShellDirectory.RemoteHost(reported) != null)
            {
                return;
            }

            Log.Write($"folder: reports from {RemoteHost} are local after all");
            changed = TakeReportedDirectory(reported);
        }

        if (changed)
        {
            DirectoryChanged?.Invoke();
        }
    }

    /// <summary>The title's bytes and text as last taken (<see cref="TakeTitle"/>).</summary>
    private byte[] _titleBytes = [];
    private string _title = "";

    /// <summary>1 while a <see cref="TitleChanged"/> notice waits for <see cref="TakeTitle"/>.</summary>
    private int _titleNoticePending;

    /// <summary>
    /// Takes the title after <see cref="TitleChanged"/>, or null once the session is closed. Programs can retitle
    /// themselves thousands of times a second (cmd running a loop under ConPTY puts the command line with its counter
    /// in the title), and reading each title on the reader thread would cost a string and a UI update apiece. So
    /// there's one notice until the view takes the title, and the title is read at most once per UI tick. Safe on any
    /// thread.
    /// </summary>
    /// <remarks>
    /// A title that's the same as last time still comes back, because a program that sets it again makes it that
    /// program's own. So when a second command sets the title the first one set, the tab shows that title instead of
    /// the command's text.
    /// </remarks>
    public string? TakeTitle()
    {
        lock (Lock)
        {
            Volatile.Write(ref _titleNoticePending, 0); // a change after this read sends a new notice
            return _disposed ? null : ReadTitle();
        }
    }

    private string ReadTitle()
    {
        GhosttyString s;
        var bytes = Native.TerminalGet(_terminal, TerminalData.Title, &s) == GhosttyResult.Success && s.Len > 0
            ? new ReadOnlySpan<byte>((byte*)s.Ptr, (int)s.Len)
            : [];
        if (!bytes.SequenceEqual(_titleBytes))
        {
            _titleBytes = bytes.ToArray();
            _title = Encoding.UTF8.GetString(bytes);
        }

        return _title;
    }

    private string ReadString(TerminalData what)
    {
        GhosttyString s;
        if (Native.TerminalGet(_terminal, what, &s) != GhosttyResult.Success || s.Len == 0)
        {
            return "";
        }

        return Encoding.UTF8.GetString((byte*)s.Ptr, (int)s.Len);
    }

    /// <summary>Writes VT data straight to the screen, as if the child had printed it.</summary>
    public void WriteToScreen(string text) => Feed(Encoding.UTF8.GetBytes(text));

    /// <summary>Shows <paramref name="output"/> as if the program had written it (the drawing benchmark feeds its workloads this way).</summary>
    public void WriteToScreen(ReadOnlySpan<byte> output) => Feed(output);

    /// <summary>Sends user input to the child, snapping the viewport back to the live screen.</summary>
    public void SendInput(ReadOnlySpan<byte> data, bool scrollToBottom = true)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (scrollToBottom)
        {
            ScrollViewport(new GhosttyTerminalScrollViewport { Tag = ScrollViewportTag.Bottom });
        }

        NoteEnter(data);
        _pty?.WriteInput(data);
    }

    public void SendInput(string text) => SendInput(Encoding.UTF8.GetBytes(text));

    /// <param name="atOnce">Tell the shell now instead of once the size settles, for a resize known to be the only one
    /// (a pane held at its size through a layout animation).</param>
    public void Resize(ushort cols, ushort rows, uint cellWidthPx, uint cellHeightPx, bool atOnce = false)
    {
        lock (Lock)
        {
            // Returning here also keeps a closed session from starting a new PTY resize timer.
            if (_disposed)
            {
                return;
            }

            _size = new GhosttySizeReportSize { Columns = cols, Rows = rows, CellWidth = cellWidthPx, CellHeight = cellHeightPx };
            Native.TerminalResize(_terminal, cols, rows, cellWidthPx, cellHeightPx);
            _commandSnapshot = null; // reflow moves rows
        }

        if (_pty == null)
        {
            return;
        }

        // The shell hears of the size once a resize settles, because dragging a window's edge goes through
        // dozens of sizes, and a prompt redrawn for each while the lines reflow piles up stale
        // copies (powerlevel10k's frame, in Windows Terminal as well). The view reflows live.
        lock (_ptyResizeGate)
        {
            _ptyPendingSize = ((short)cols, (short)rows);
            _ptyResizeTimer ??= new Timer(_ => SendPtySize());
            _ptyResizeTimer.Change(atOnce ? TimeSpan.Zero : PtyResizeSettle, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>How long a resize must stay put before the shell is told (zero in tests).</summary>
    internal static TimeSpan PtyResizeSettle { get; set; } = TimeSpan.FromMilliseconds(100);

    private readonly object _ptyResizeGate = new();
    private Timer? _ptyResizeTimer;
    private (short Cols, short Rows)? _ptyPendingSize;
    private (short Cols, short Rows)? _ptySentSize;

    private void SendPtySize()
    {
        (short Cols, short Rows)? size;
        lock (_ptyResizeGate)
        {
            // The same size again (a layout rebuilt around an unchanged terminal) isn't news to the shell.
            size = _ptyPendingSize == _ptySentSize ? null : _ptyPendingSize;
            _ptySentSize = size ?? _ptySentSize;
            _ptyPendingSize = null;
        }

        try
        {
            if (size is var (cols, rows))
            {
                Log.Write($"pty: resize {cols}x{rows}");
                _pty?.Resize(cols, rows);
            }
        }
        catch (Exception ex)
        {
            Log.Crash("pty resize", ex); // a timer thread, with nothing above to catch it
        }
    }

    public void ScrollViewport(GhosttyTerminalScrollViewport behavior)
    {
        lock (Lock)
        {
            if (!_disposed)
            {
                Native.TerminalScrollViewport(_terminal, behavior);
            }
        }
    }

    public void ScrollLines(int delta) =>
        ScrollViewport(new GhosttyTerminalScrollViewport { Tag = ScrollViewportTag.Delta, Value = delta });

    /// <summary>Scrolls the viewport so <paramref name="row"/> (the scrollbar's offset units) is on top.</summary>
    public void ScrollToRow(ulong row) =>
        ScrollViewport(new GhosttyTerminalScrollViewport { Tag = ScrollViewportTag.Row, Value = (nint)row });

    /// <summary>
    /// Rows written so far, which are those scrolled into the scrollback plus the screen's rows down to the cursor's.
    /// </summary>
    public int RowsUsed()
    {
        GhosttyTerminalScrollbar sb;
        ushort y = 0;
        lock (Lock)
        {
            if (_disposed)
            {
                return 0;
            }

            Native.TerminalGet(_terminal, TerminalData.Scrollbar, &sb);
            Native.TerminalGet(_terminal, TerminalData.CursorY, &y);
        }

        return (int)(sb.Total - sb.Len) + y + 1;
    }

    /// <summary>
    /// Refreshes <paramref name="renderState"/> (a libghostty render state the caller owns) from the terminal. The
    /// caller holds <see cref="Lock"/>, so that what it reads next comes from the same terminal state. False when the
    /// update fails or the session is closed.
    /// </summary>
    public bool UpdateRenderState(nint renderState) =>
        !_disposed && Native.RenderStateUpdate(renderState, _terminal) == GhosttyResult.Success;

    /// <summary>Whether a full-screen program's alternate screen is showing. False once the session is closed.</summary>
    public bool OnAlternateScreen()
    {
        lock (Lock)
        {
            return !_disposed && !OnPrimaryScreen();
        }
    }

    /// <summary>The scrollbar's position, or all zeros once the session is closed.</summary>
    public GhosttyTerminalScrollbar GetScrollbar()
    {
        GhosttyTerminalScrollbar sb = default;
        lock (Lock)
        {
            if (!_disposed)
            {
                Native.TerminalGet(_terminal, TerminalData.Scrollbar, &sb);
            }
        }

        return sb;
    }

    public bool GetMode(ushort mode)
    {
        var cfg = new GhosttyTerminalModeConfig { Mode = mode };
        lock (Lock)
        {
            if (!_disposed)
            {
                Native.TerminalGet(_terminal, TerminalData.Mode, &cfg);
            }
        }

        return cfg.Value != 0;
    }

    public bool IsMouseTracking
    {
        get
        {
            byte tracking = 0;
            lock (Lock)
            {
                if (!_disposed)
                {
                    Native.TerminalGet(_terminal, TerminalData.MouseTracking, &tracking);
                }
            }

            return tracking != 0;
        }
    }

    public byte KittyKeyboardFlags
    {
        get
        {
            byte flags = 0;
            lock (Lock)
            {
                if (!_disposed)
                {
                    Native.TerminalGet(_terminal, TerminalData.KittyKeyboardFlags, &flags);
                }
            }

            return flags;
        }
    }

    /// <summary>Returns false when the character path should handle the key or the encoder produced no input.</summary>
    public bool SendKeyPress(in KeyPress press, GhosttyKeyEventWin32 win32) =>
        SendEncodedKey(EncodeKeyPress(press, win32));

    public bool SendKeyRelease(GhosttyKey key, GhosttyMods mods) => SendEncodedKey(EncodeKeyRelease(key, mods));

    private bool SendEncodedKey(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return false;
        }

        // The bytes already account for ConPTY's input mode. Write them outside the terminal lock.
        _pty?.Write(bytes);
        return true;
    }

    internal byte[] EncodeKeyPress(in KeyPress press, GhosttyKeyEventWin32 win32)
    {
        // Only keys that would need the encoder with Kitty off can need console records. Ask conhost outside the
        // lock so the reader can drain its output. Mode 9001 can change either way before we take the lock.
        var readsRecords = KeyDecision.Route(press, kittyKeyboard: false, out _) == KeyRoute.Encode &&
            _pty?.ReadsConsoleRecords() == true;
        lock (Lock)
        {
            ForgetKeyPress(press.Key);
            if (_disposed)
            {
                return [];
            }

            var kitty = KittyKeyboardFlags != 0;
            if (KeyDecision.Route(press, kitty, out var request) == KeyRoute.Character)
            {
                return [];
            }

            var record = !kitty && readsRecords && _pty?.Win32Input == true;
            var bytes = EncodeKey(request.Action, request.Key, request.Mods, request.ConsumedMods, request.Text,
                request.UnshiftedCodepoint, record ? win32 : null);
            if ((record || kitty) && bytes.Length > 0)
            {
                _presses[request.Key] = (record ? win32 : null, request.UnshiftedCodepoint);
                if (record && win32.HasUnicodeChar != 0 && win32.UnicodeChar == '\r')
                {
                    NoteEnter(); // a record has no CR in its bytes
                }
            }

            return PrepareKey(bytes);
        }
    }

    internal byte[] EncodeKeyRelease(GhosttyKey key, GhosttyMods mods)
    {
        lock (Lock)
        {
            if (!_presses.Remove(key, out var press) || _disposed)
            {
                return [];
            }

            const byte reportEvents = 1 << 1;
            var flags = KittyKeyboardFlags;
            if (press.Win32 is { } record)
            {
                return flags == 0 && _pty?.Win32Input == true
                    ? PrepareKey(EncodeKey(KeyAction.Release, key, mods, GhosttyMods.None, null, 0, record))
                    : [];
            }

            return (flags & reportEvents) != 0
                ? PrepareKey(EncodeKey(KeyAction.Release, key, mods, GhosttyMods.None, null, press.Unshifted))
                : [];
        }
    }

    private byte[] PrepareKey(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return [];
        }

        ScrollViewport(new GhosttyTerminalScrollViewport { Tag = ScrollViewportTag.Bottom });
        NoteEnter(bytes);
        return _pty?.InputRecords(bytes) ?? bytes;
    }

    /// <summary>
    /// Drops a press whose release went to another window before a new press can go to a key binding.
    /// </summary>
    public void ForgetKeyPress(GhosttyKey key) => _presses.Remove(key);

    // A console release needs the original record. A Kitty release needs the layout's unshifted code point.
    private readonly Dictionary<GhosttyKey, (GhosttyKeyEventWin32? Win32, uint Unshifted)> _presses = [];

    /// <summary>
    /// Encodes a key event using the terminal's current keyboard modes
    /// (cursor key mode, kitty flags and the rest). Returns an empty array when the
    /// key produces no input.
    /// </summary>
    /// <param name="win32">The key as Windows reported it, to encode the key as a win32 input record, or null for VT
    /// input.</param>
    public byte[] EncodeKey(KeyAction action, GhosttyKey key, GhosttyMods mods, GhosttyMods consumedMods,
        string? text, uint unshiftedCodepoint, GhosttyKeyEventWin32? win32 = null)
    {
        Span<byte> utf8 = stackalloc byte[32];
        var utf8Len = 0;
        if (!string.IsNullOrEmpty(text))
        {
            utf8Len = Encoding.UTF8.GetBytes(text, utf8);
        }

        Span<byte> output = stackalloc byte[128];
        nuint written;
        GhosttyResult result;
        lock (Lock)
        {
            if (_disposed)
            {
                return [];
            }

            Native.KeyEncoderSetFromTerminal(_keyEncoder, _terminal); // which turns win32 input records off
            if (win32 is { } record)
            {
                var on = (byte)1;
                Native.KeyEncoderSet(_keyEncoder, KeyEncoderOption.Win32Input, &on);
                Native.KeyEventSetWin32(_keyEvent, record);
            }

            Native.KeyEventSetAction(_keyEvent, action);
            Native.KeyEventSetKey(_keyEvent, key);
            Native.KeyEventSetMods(_keyEvent, mods);
            Native.KeyEventSetConsumedMods(_keyEvent, consumedMods);
            Native.KeyEventSetUnshiftedCodepoint(_keyEvent, unshiftedCodepoint);

            fixed (byte* pText = utf8)
            fixed (byte* pOut = output)
            {
                // The event borrows the text pointer, so encode inside the same fixed scope.
                Native.KeyEventSetUtf8(_keyEvent, new GhosttyString { Ptr = (nint)pText, Len = (nuint)utf8Len });
                result = Native.KeyEncoderEncode(_keyEncoder, _keyEvent, pOut, (nuint)output.Length, out written);
                Native.KeyEventSetUtf8(_keyEvent, default);
            }

            if (win32 != null)
            {
                Native.KeyEventSetWin32(_keyEvent, default);
            }
        }

        return result == GhosttyResult.Success ? output[..(int)written].ToArray() : [];
    }

    /// <summary>
    /// Encodes a mouse event for the application's active mouse reporting mode. Motion that would repeat the last
    /// motion report, because the pointer stayed in the same cell, encodes nothing.
    /// </summary>
    public byte[] EncodeMouse(MouseAction action, MouseButton? button, GhosttyMods mods, float xPx, float yPx,
        GhosttyMouseEncoderSize size, bool anyButtonPressed)
    {
        Span<byte> output = stackalloc byte[64];
        lock (Lock)
        {
            if (_disposed)
            {
                return [];
            }

            // Syncing from the terminal and setting the size both make libghostty forget the last cell, so its
            // `TrackLastCell` option can't work here. The sync can't be skipped when the mouse mode looks unchanged,
            // because the terminal's mode depends on the order the program set and reset the mouse modes in.
            // So repeated motion reports are dropped below instead.
            Native.MouseEncoderSetFromTerminal(_mouseEncoder, _terminal);
            size.Size = (nuint)sizeof(GhosttyMouseEncoderSize);
            Native.MouseEncoderSet(_mouseEncoder, MouseEncoderOption.Size, &size);
            var pressed = (byte)(anyButtonPressed ? 1 : 0);
            Native.MouseEncoderSet(_mouseEncoder, MouseEncoderOption.AnyButtonPressed, &pressed);

            Native.MouseEventSetAction(_mouseEvent, action);
            if (button is { } b)
            {
                Native.MouseEventSetButton(_mouseEvent, b);
            }
            else
            {
                Native.MouseEventClearButton(_mouseEvent);
            }

            Native.MouseEventSetMods(_mouseEvent, mods);
            Native.MouseEventSetPosition(_mouseEvent, new GhosttyMousePosition { X = xPx, Y = yPx });

            nuint written;
            GhosttyResult result;
            fixed (byte* pOut = output)
            {
                result = Native.MouseEncoderEncode(_mouseEncoder, _mouseEvent, pOut, (nuint)output.Length, out written);
            }

            if (result != GhosttyResult.Success)
            {
                return [];
            }

            var report = output[..(int)written];
            if (action != MouseAction.Motion)
            {
                _lastMotionReport = null;
                return report.ToArray();
            }

            // A motion report names the cell, the buttons, and the modifiers, so the same bytes again mean the pointer
            // moved within its cell. SGR-pixels reports carry the pixel, so every move still gets one.
            if (report.SequenceEqual(_lastMotionReport))
            {
                return [];
            }

            _lastMotionReport = report.ToArray();
            return _lastMotionReport;
        }
    }

    /// <summary>Pastes text, honoring bracketed paste mode and stripping unsafe control bytes.</summary>
    public void Paste(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var encoded = EncodePaste(text, GetMode(GhosttyMode.BracketedPaste));
        if (encoded.Length > 0)
        {
            SendInput(encoded);
        }
    }

    /// <summary>The bytes a paste of <paramref name="text"/> sends to the program, or none if encoding fails.</summary>
    internal static byte[] EncodePaste(string text, bool bracketed)
    {
        // The Windows clipboard ends lines with CRLF. libghostty turns each LF into CR when bracketed paste is off,
        // which would end every line with two Enters. When it's on, libghostty passes CRLF through, and shells read
        // both bytes as line ends. So a line ends with one LF, as on the other platforms Ghostty runs on.
        var data = Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"));
        // Bracketing adds 12 bytes and newline conversion never grows the
        // data, but retry with the reported size rather than rely on that.
        var output = new byte[data.Length + 16];
        while (true)
        {
            nuint written;
            GhosttyResult result;
            fixed (byte* pData = data)
            fixed (byte* pOut = output)
            {
                result = Native.PasteEncode(pData, (nuint)data.Length, (byte)(bracketed ? 1 : 0), pOut, (nuint)output.Length, out written);
            }

            if (result == GhosttyResult.OutOfSpace)
            {
                output = new byte[(int)written];
                continue;
            }

            return result == GhosttyResult.Success ? output[..(int)written] : [];
        }
    }

    /// <summary>Test hook: the cursor's row in the active screen.</summary>
    internal int CursorRow
    {
        get
        {
            lock (Lock)
            {
                ushort y = 0;
                if (!_disposed)
                {
                    Native.TerminalGet(_terminal, TerminalData.CursorY, &y);
                }

                return y;
            }
        }
    }

    /// <summary>Formats the whole screen (including scrollback) as plain text.</summary>
    public string ReadScreenText()
    {
        lock (Lock)
        {
            return Format(FormatterFormat.Plain, unwrap: false, trim: false);
        }
    }

    /// <summary>
    /// What <c>zn terminal read</c> prints: the live screen (not the scrollback), or with <paramref name="lines"/> the
    /// last that many lines, scrollback included. Blank rows at the bottom don't count. With <paramref name="styled"/>,
    /// the text keeps its colors and styles as VT sequences.
    /// </summary>
    public string ReadText(int? lines = null, bool styled = false)
    {
        lock (Lock)
        {
            if (_disposed)
            {
                return "";
            }

            // One line per row, scrollback first. The formatter leaves out the blank rows at the bottom.
            var all = Format(styled ? FormatterFormat.Vt : FormatterFormat.Plain, unwrap: false, trim: true).Replace("\r\n", "\n").Split('\n');
            GhosttyTerminalScrollbar sb;
            Native.TerminalGet(_terminal, TerminalData.Scrollbar, &sb);
            var first = lines is { } n ? Math.Max(0, all.Length - n) : (int)Math.Min((ulong)all.Length, sb.Total - sb.Len);
            return string.Join('\n', all[first..]);
        }
    }

    /// <summary>
    /// Finds <paramref name="pattern"/> in the active screen and its scrollback, oldest first.
    /// Matches may span soft wraps but not real line breaks. Rows are screen rows, where 0 is the
    /// oldest scrollback row, in the scrollbar's units.
    /// </summary>
    public void Search(Regex pattern, List<SearchMatch> into, int limit = 10_000)
    {
        lock (Lock)
        {
            if (_disposed)
            {
                return;
            }

            // Find candidate lines fast in the formatted text (soft wraps joined, so one line per
            // logical line), then map matches to cells on those lines only. Lines are matched
            // without their trailing blanks, so "$" means the end of the text.
            var lines = Format(FormatterFormat.Plain, unwrap: true, trim: true).Split('\n');
            ushort cols;
            Native.TerminalGet(_terminal, TerminalData.Cols, &cols);
            GhosttyTerminalScrollbar sb;
            Native.TerminalGet(_terminal, TerminalData.Scrollbar, &sb);

            // Logical line k covers screen rows [start, start + count), because rows continue while wrapped.
            var row = 0ul;
            for (var k = 0; k < lines.Length && row < sb.Total && into.Count < limit; k++)
            {
                var start = row;
                while (row + 1 < sb.Total && IsWrapped(row))
                {
                    row++;
                }

                row++;
                if (pattern.IsMatch(lines[k]))
                {
                    MatchLine(pattern, start, (int)(row - start), cols, into, limit);
                }
            }
        }
    }

    private bool IsWrapped(ulong row)
    {
        var gridRef = default(GhosttyGridRef);
        var point = new GhosttyPoint { Tag = PointTag.Screen, X = 0, Y = (uint)row };
        byte wrap = 0;
        return Native.TerminalGridRef(_terminal, point, &gridRef) == GhosttyResult.Success &&
               Native.GridRefRow(&gridRef, out var raw) == GhosttyResult.Success &&
               Native.ScreenRowGet(raw, RowData.Wrap, &wrap) == GhosttyResult.Success && wrap != 0;
    }

    /// <summary>Matches one logical line (screen rows first..first+count-1) cell by cell.</summary>
    private void MatchLine(Regex pattern, ulong first, int count, ushort cols, List<SearchMatch> into, int limit)
    {
        var line = LogicalLine.Read(_terminal, first, count, cols);
        foreach (Match m in pattern.Matches(line.Text.TrimEnd(' ')))
        {
            if (m.Length == 0 || into.Count >= limit)
            {
                continue;
            }

            var (a, startCol, b, endCol) = line.Cells(m.Index, m.Length);
            into.Add(new SearchMatch(first + (ulong)a, startCol, first + (ulong)b, endCol));
        }
    }

    /// <summary>
    /// Screen rows joined across soft wraps into one string, with the way back from string
    /// indexes to (row, column). Hold the session lock.
    /// </summary>
    private sealed class LogicalLine
    {
        private readonly RowText[] _rows;
        private readonly int[] _offsets; // where each row's text starts, then the text's end

        private LogicalLine(RowText[] rows, int[] offsets, string text)
        {
            _rows = rows;
            _offsets = offsets;
            Text = text;
        }

        public string Text { get; }

        public static LogicalLine Read(nint terminal, ulong first, int count, ushort cols)
        {
            var rows = new RowText[count];
            var offsets = new int[count + 1];
            var text = new StringBuilder();
            for (var i = 0; i < count; i++)
            {
                rows[i] = RowText.Read(terminal, PointTag.Screen, (uint)(first + (ulong)i), cols);
                offsets[i] = text.Length;
                text.Append(rows[i].Text);
            }

            offsets[count] = text.Length;
            return new LogicalLine(rows, offsets, text.ToString());
        }

        /// <summary>The string index of column <paramref name="col"/> on the line's row <paramref name="row"/> (0 = first).</summary>
        public int IndexOf(int row, int col) => _offsets[row] + _rows[row].IndexOf(col);

        /// <summary>The line's rows and columns holding text [<paramref name="start"/>, start + length).</summary>
        public (int FirstRow, ushort FirstCol, int LastRow, ushort LastCol) Cells(int start, int length)
        {
            var count = _rows.Length;
            var a = Array.FindLastIndex(_offsets, count - 1, count, o => o <= start);
            var b = Array.FindLastIndex(_offsets, count - 1, count, o => o <= start + length - 1);
            return (a, _rows[a].Columns(start - _offsets[a], 1).First, b, _rows[b].Columns(start + length - 1 - _offsets[b], 1).Last);
        }
    }

    /// <summary>
    /// Formats the screen and its scrollback, or only <paramref name="selection"/> when it's given. Returns "" when the
    /// session is closed or the formatter fails. Hold the lock, because the selection's grid refs are only valid until
    /// the terminal changes.
    /// </summary>
    private string Format(FormatterFormat emit, bool unwrap, bool trim, GhosttySelection* selection = null)
    {
        if (_disposed ||
            Native.FormatterTerminalNew(0, out var formatter, _terminal) != GhosttyResult.Success)
        {
            return "";
        }

        try
        {
            byte unwrapValue = unwrap ? (byte)1 : (byte)0, trimValue = trim ? (byte)1 : (byte)0;
            // HTML needs the palette extra, which writes the palette as the `<style>` block that `ClipboardHtml` resolves
            // the `var(--vt-palette-N)` colors from. `formatter.h` says HTML ignores extras, but `formatter.zig` uses this
            // one. VT output gets no extras, so it carries the text's own styles and not the terminal's state.
            uint extras = emit == FormatterFormat.Html ? 1u : 0; // GHOSTTY_FORMATTER_EXTRA_PALETTE
            if (Native.FormatterSet(formatter, FormatterOption.Emit, &emit) != GhosttyResult.Success ||
                Native.FormatterSet(formatter, FormatterOption.Unwrap, &unwrapValue) != GhosttyResult.Success ||
                Native.FormatterSet(formatter, FormatterOption.Trim, &trimValue) != GhosttyResult.Success ||
                Native.FormatterSet(formatter, FormatterOption.Extras, &extras) != GhosttyResult.Success ||
                (selection != null && Native.FormatterSet(formatter, FormatterOption.Selection, selection) != GhosttyResult.Success) ||
                Native.FormatterFormatAlloc(formatter, 0, out var ptr, out var len) != GhosttyResult.Success)
            {
                return "";
            }

            // An empty screen comes back as (NULL, 0).
            if (ptr == null || len == 0)
            {
                return "";
            }

            try
            {
                return Encoding.UTF8.GetString(ptr, (int)len);
            }
            finally
            {
                Native.Free(0, ptr, len);
            }
        }
        finally
        {
            Native.FormatterFree(formatter);
        }
    }

    /// <summary>Returns the selected text, or null when nothing is selected.</summary>
    public string? GetSelectionText() => FormatSelection(FormatterFormat.Plain);

    /// <summary>
    /// The selection as HTML for the clipboard (copy with formatting), with its colors and styles, in the terminal's
    /// background, text color and font (see <see cref="ClipboardHtml"/>). Null when nothing is selected.
    /// </summary>
    public string? GetSelectionHtml(string fontFamily, double fontPoints)
    {
        if (FormatSelection(FormatterFormat.Html) is not { } html)
        {
            return null;
        }

        GhosttyColorRgb fg = TerminalTheme.Default.Foreground, bg = TerminalTheme.Default.Background;
        lock (Lock)
        {
            if (!_disposed)
            {
                // The effective colors, including a program's OSC 10/11 change. (The defaults stay when it has none.)
                Native.TerminalGet(_terminal, TerminalData.ColorForeground, &fg);
                Native.TerminalGet(_terminal, TerminalData.ColorBackground, &bg);
            }
        }

        return ClipboardHtml.Make(html, fg, bg, fontFamily, fontPoints);
    }

    /// <summary>Formats the active selection, unwrapped and trimmed as Ghostty copies it. Returns null when nothing is selected.</summary>
    private string? FormatSelection(FormatterFormat emit)
    {
        lock (Lock)
        {
            GhosttySelection selection;
            if (_disposed || Native.TerminalGet(_terminal, TerminalData.Selection, &selection) != GhosttyResult.Success)
            {
                return null;
            }

            var text = Format(emit, unwrap: selection.Rectangle == 0, trim: true, &selection);
            return text.Length == 0 ? null : text;
        }
    }

    /// <summary>How far a link may run across soft-wrapped rows (bounds the work per hover).</summary>
    private const int MaxLinkRows = 32;

    /// <summary>
    /// The link at viewport cell (<paramref name="col"/>, <paramref name="row"/>), which is an OSC 8
    /// hyperlink, or else a URL in the text. Both may continue across soft wraps, including up into
    /// the scrollback.
    /// </summary>
    public LinkMatch? LinkAt(ushort col, uint row)
    {
        lock (Lock)
        {
            if (_disposed)
            {
                return null;
            }

            ushort cols;
            Native.TerminalGet(_terminal, TerminalData.Cols, &cols);
            if (col >= cols)
            {
                return null;
            }

            // Screen rows (scrollback included) from here on, where the viewport starts at `Offset`.
            GhosttyTerminalScrollbar sb;
            Native.TerminalGet(_terminal, TerminalData.Scrollbar, &sb);
            var top = (long)sb.Offset;
            var at = (ulong)(top + row);
            int Viewport(ulong screenRow) => (int)((long)screenRow - top);

            if (HyperlinkAt(col, at) is { Length: > 0 } uri)
            {
                // The link's extent is the neighboring cells carrying the same URI, across wraps.
                var (sr, sc) = (at, col);
                for (var i = 0; i < cols * MaxLinkRows && PreviousCell(sr, sc, cols) is { } p && HyperlinkAt(p.Col, p.Row) == uri; i++)
                {
                    (sr, sc) = p;
                }

                var (er, ec) = (at, col);
                for (var i = 0; i < cols * MaxLinkRows && NextCell(er, ec, cols, sb.Total) is { } n && HyperlinkAt(n.Col, n.Row) == uri; i++)
                {
                    (er, ec) = n;
                }

                return new LinkMatch(uri, Viewport(sr), sc, Viewport(er), ec, Explicit: true);
            }

            // In plain text, the link is the URL covering this cell in its logical line (soft-wrapped rows joined).
            var first = at;
            while (first > 0 && at - first < MaxLinkRows && IsWrapped(first - 1))
            {
                first--;
            }

            var last = at;
            while (last + 1 < sb.Total && last - at < MaxLinkRows && IsWrapped(last))
            {
                last++;
            }

            var line = LogicalLine.Read(_terminal, first, (int)(last - first + 1), cols);
            if (UrlDetector.Find(line.Text, line.IndexOf((int)(at - first), col)) is not { } found)
            {
                return null;
            }

            var (s, l) = found;
            var (r1, c1, r2, c2) = line.Cells(s, l);
            return new LinkMatch(line.Text.Substring(s, l), Viewport(first + (ulong)r1), c1, Viewport(first + (ulong)r2), c2,
                Explicit: false);
        }
    }

    /// <summary>The cell before (row, col) in reading order, continuing onto the previous row if this one is its wrap.</summary>
    private (ulong Row, ushort Col)? PreviousCell(ulong row, ushort col, ushort cols) =>
        col > 0 ? (row, (ushort)(col - 1)) : row > 0 && IsWrapped(row - 1) ? (row - 1, (ushort)(cols - 1)) : null;

    /// <summary>The cell after (row, col) in reading order, continuing onto the next row if this one wraps.</summary>
    private (ulong Row, ushort Col)? NextCell(ulong row, ushort col, ushort cols, ulong total) =>
        col + 1 < cols ? (row, (ushort)(col + 1)) : row + 1 < total && IsWrapped(row) ? (row + 1, (ushort)0) : null;

    private string? HyperlinkAt(ushort col, ulong row)
    {
        var gridRef = default(GhosttyGridRef);
        var point = new GhosttyPoint { Tag = PointTag.Screen, X = col, Y = (uint)row };
        if (Native.TerminalGridRef(_terminal, point, &gridRef) != GhosttyResult.Success)
        {
            return null;
        }

        Span<byte> buf = stackalloc byte[512];
        fixed (byte* p = buf)
        {
            var result = Native.GridRefHyperlinkUri(&gridRef, p, (nuint)buf.Length, out var len);
            if (result == GhosttyResult.Success)
            {
                return len == 0 ? null : Encoding.UTF8.GetString(p, (int)len);
            }

            if (result != GhosttyResult.OutOfSpace)
            {
                return null;
            }

            var big = new byte[(int)len];
            fixed (byte* pb = big)
            {
                return Native.GridRefHyperlinkUri(&gridRef, pb, (nuint)big.Length, out len) == GhosttyResult.Success
                    ? Encoding.UTF8.GetString(pb, (int)len)
                    : null;
            }
        }
    }

    /// <summary>
    /// Copies image <paramref name="imageId"/>'s pixels from the active screen as premultiplied RGBA, or returns null
    /// when there's no such image or its data hasn't all arrived. Call it under <see cref="Lock"/> right after
    /// updating a render state, so the pixels are the ones its image list names.
    /// </summary>
    public ImagePixels? CopyImagePixels(uint imageId)
    {
        lock (Lock)
        {
            if (_disposed)
            {
                return null;
            }

            nint graphics;
            if (Native.TerminalGet(_terminal, TerminalData.KittyGraphics, &graphics) != GhosttyResult.Success)
            {
                return null;
            }

            var image = Native.KittyGraphicsImage(graphics, imageId);
            uint width, height;
            ulong generation;
            KittyImageFormat format;
            GhosttyString data;
            if (image == 0 ||
                Native.KittyImageGet(image, KittyGraphicsImageData.Width, &width) != GhosttyResult.Success ||
                Native.KittyImageGet(image, KittyGraphicsImageData.Height, &height) != GhosttyResult.Success ||
                Native.KittyImageGet(image, KittyGraphicsImageData.Generation, &generation) != GhosttyResult.Success ||
                Native.KittyImageGet(image, KittyGraphicsImageData.Format, &format) != GhosttyResult.Success ||
                Native.KittyImageGet(image, KittyGraphicsImageData.Pixels, &data) != GhosttyResult.Success)
            {
                return null;
            }

            var count = (long)width * height;
            if (count * KittyImages.BytesPerPixel(format) > (long)data.Len)
            {
                return null;
            }

            var rgba = KittyImages.ToPremultipliedRgba(format, new ReadOnlySpan<byte>((byte*)data.Ptr, (int)data.Len), (int)count);
            return new ImagePixels(generation, (int)width, (int)height, rgba);
        }
    }

    /// <summary>
    /// Moves playing Kitty animations to the frame due at <paramref name="nowMs"/>, and returns when the next frame is
    /// due, or null when nothing is playing. The time is in milliseconds on a clock that only moves forward, the same
    /// one for every call. Call it once per frame, before updating the render state, so the update sees the new frame.
    /// </summary>
    public ulong? TickAnimations(ulong nowMs)
    {
        lock (Lock)
        {
            if (_disposed)
            {
                return null;
            }

            nint graphics;
            ulong storageGeneration = 0;
            if (Native.TerminalGet(_terminal, TerminalData.KittyGraphics, &graphics) != GhosttyResult.Success ||
                Native.KittyGraphicsGet(graphics, KittyGraphicsData.Generation, &storageGeneration) != GhosttyResult.Success ||
                storageGeneration == 0)
            {
                return null; // nothing was ever stored on this screen
            }

            ulong next;
            return Native.KittyAnimationTick(graphics, nowMs, &next) == GhosttyResult.Success ? next : null;
        }
    }

    // Access under Lock. Selecting command output replaces the selection without moving the mouse anchor.
    internal bool SelectionHasMouseAnchor { get; set; }

    public void ClearSelection()
    {
        lock (Lock)
        {
            if (!_disposed)
            {
                Native.TerminalSet(_terminal, TerminalOption.Selection, null);
                SelectionHasMouseAnchor = false;
            }
        }
    }

    // ---- libghostty callbacks (invoked on whichever thread is calling into the terminal) ----

    private static TerminalSession FromUserdata(nint userdata) =>
        (TerminalSession)GCHandle.FromIntPtr(userdata).Target!;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWritePty(nint terminal, nint userdata, byte* data, nuint len)
    {
        // Replies to queries (DSR, DA, DECRQM and others), from the program or from ConPTY itself, which asks for the
        // device attributes when it starts and for the cursor position when it loses track of it.
        var session = FromUserdata(userdata);
        var bytes = new ReadOnlySpan<byte>(data, (int)len);
        session.PtyReplyObserver?.Invoke(bytes.ToArray());
        session._pty?.WriteReply(bytes);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTitleChanged(nint terminal, nint userdata) => FromUserdata(userdata)._titleDirty = true;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnPwdChanged(nint terminal, nint userdata) => FromUserdata(userdata)._pwdDirty = true;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnSize(nint terminal, nint userdata, GhosttySizeReportSize* size)
    {
        // Called under Lock (from vt_write or resize), so _size is consistent.
        var s = FromUserdata(userdata)._size;
        if (s.CellWidth == 0)
        {
            return 0;
        }

        *size = s;
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnBell(nint terminal, nint userdata) => FromUserdata(userdata)._bell = true;

    /// <summary>The app's version, with a short commit hash if it has one, such as "zinc 1.0.0+abc1234".</summary>
    public static string Version { get; } = ComputeVersion();

    private static string ComputeVersion()
    {
        var info = typeof(TerminalSession).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0";
        var plus = info.IndexOf('+');
        return "zinc " + (plus >= 0 && info.Length > plus + 8 ? info[..(plus + 8)] : info);
    }

    // XTVERSION's answer, in memory that stays put (libghostty reads it after we return).
    private static readonly nint XtversionText = Marshal.StringToCoTaskMemUTF8(Version);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static GhosttyString OnXtversion(nint terminal, nint userdata) =>
        new() { Ptr = XtversionText, Len = (nuint)Encoding.UTF8.GetByteCount(Version) };

    /// <summary>
    /// A program holds the screen while it draws a frame (synchronized output, mode 2026), so
    /// the renderer should keep showing what was on screen when the hold began. Set on the
    /// reader thread, under <see cref="Lock"/>. See <see cref="RenderHoldBegan"/>.
    /// </summary>
    public bool RenderHeld { get; private set; }

    /// <summary>When the current hold began (Environment.TickCount64).</summary>
    public long RenderHeldSince { get; private set; }

    /// <summary>
    /// Called when a hold begins, so the handler captures the screen now. It runs synchronously on the reader thread,
    /// under <see cref="Lock"/>, and the renderer updates its snapshot there with <see cref="UpdateRenderState"/>.
    /// </summary>
    public Action? RenderHoldBegan { get; set; }

    /// <summary>A hold began or ended (after the write that did it, on the reader thread).</summary>
    public event Action<bool>? RenderHoldChanged;

    private bool? _holdChanged;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnRenderHold(nint terminal, nint userdata, byte held)
    {
        var session = FromUserdata(userdata);
        session.RenderHeld = held != 0;
        if (held != 0)
        {
            session.RenderHeldSince = Environment.TickCount64;
            try
            {
                session.RenderHoldBegan?.Invoke();
            }
            catch (Exception ex)
            {
                Log.Crash("render hold", ex);
            }
        }

        session._holdChanged = held != 0;
    }

    /// <summary>
    /// Gives up on a hold the program never released (it crashed mid-frame, say) by turning
    /// synchronized output off, as libghostty's docs advise. Call under <see cref="Lock"/>.
    /// </summary>
    public void EndRenderHold()
    {
        if (!_disposed)
        {
            var mode = new GhosttyTerminalModeConfig { Mode = GhosttyMode.SyncOutput, Value = 0 };
            Native.TerminalSet(_terminal, TerminalOption.Mode, &mode);
        }

        RenderHeld = false;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnClipboardWrite(nint terminal, nint userdata, GhosttyClipboardWrite* write)
    {
        var result = ClipboardWriteResult.Denied;
        try
        {
            result = FromUserdata(userdata).WriteClipboard(write);
        }
        catch (Exception ex)
        {
            Log.Write($"clipboard write failed: {ex.Message}");
        }

        var reply = new GhosttyClipboardWriteReply { Size = (nuint)sizeof(GhosttyClipboardWriteReply), Result = result };
        ((delegate* unmanaged[Cdecl]<GhosttyClipboardWrite*, GhosttyClipboardWriteReply*, void>)write->Reply)(write, &reply);
    }

    private ClipboardWriteResult WriteClipboard(GhosttyClipboardWrite* write)
    {
        if (ClipboardWriter is not { } writer)
        {
            return ClipboardWriteResult.Denied;
        }

        // Windows has one clipboard, so X11's selection and primary have no counterpart.
        if (write->Location != ClipboardLocation.Standard)
        {
            return ClipboardWriteResult.Unsupported;
        }

        var contents = (GhosttyClipboardContent*)write->Contents;
        for (nuint i = 0; i < write->ContentsLen; i++)
        {
            if (Utf8(contents[i].Mime).StartsWith("text/plain", StringComparison.Ordinal))
            {
                writer(Utf8(contents[i].Data));
                return ClipboardWriteResult.Success;
            }
        }

        // With no text representation, or a request to clear, leave the clipboard alone.
        return write->ContentsLen == 0 ? ClipboardWriteResult.Success : ClipboardWriteResult.Unsupported;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnClipboardRead(nint terminal, nint userdata, GhosttyClipboardRead* read)
    {
        string? text = null;
        var result = ClipboardReadResult.Denied;
        try
        {
            var session = FromUserdata(userdata);
            // When asking first, only a read the user just allowed goes through. Anything else (one split
            // across reads, for example, or OSC 5522) is denied.
            var decision = session._clipboardDecision;
            if (session.ClipboardReader is { } reader &&
                (decision.HasValue ? decision.Value.Text != null : session.ClipboardConsent == null))
            {
                if (read->Location == ClipboardLocation.Standard)
                {
                    text = decision.HasValue ? decision.Value.Text : reader();
                }

                result = read->Location != ClipboardLocation.Standard ? ClipboardReadResult.Unsupported
                    : text == null ? ClipboardReadResult.Busy
                    : ClipboardReadResult.Success;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"clipboard read failed: {ex.Message}");
            result = ClipboardReadResult.IoError;
        }

        var data = Encoding.UTF8.GetBytes(text ?? "");
        var mime = "text/plain"u8;
        fixed (byte* pData = data)
        fixed (byte* pMime = mime)
        {
            var content = new GhosttyClipboardContent
            {
                Mime = new GhosttyString { Ptr = (nint)pMime, Len = (nuint)mime.Length },
                Data = new GhosttyString { Ptr = (nint)pData, Len = (nuint)data.Length },
            };
            var reply = new GhosttyClipboardReadReply
            {
                Size = (nuint)sizeof(GhosttyClipboardReadReply),
                Result = result,
                Contents = (nint)(&content),
                ContentsLen = result == ClipboardReadResult.Success ? 1u : 0u,
            };
            ((delegate* unmanaged[Cdecl]<GhosttyClipboardRead*, GhosttyClipboardReadReply*, void>)read->Reply)(read, &reply);
        }
    }

    private static string Utf8(GhosttyString s) =>
        s.Len == 0 ? "" : Encoding.UTF8.GetString((byte*)s.Ptr, (int)s.Len);

    private static void Check(GhosttyResult result)
    {
        if (result != GhosttyResult.Success)
        {
            throw new InvalidOperationException($"libghostty-vt call failed: {result}");
        }
    }

    public void Dispose()
    {
        lock (_ptyResizeGate)
        {
            _ptyResizeTimer?.Dispose();
            _ptyResizeTimer = null;
        }

        _pty?.Dispose();
        _flashTimer?.Dispose();
        lock (Lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Native.KeyEventFree(_keyEvent);
            Native.KeyEncoderFree(_keyEncoder);
            Native.MouseEventFree(_mouseEvent);
            Native.MouseEncoderFree(_mouseEncoder);
            FreeCommands();
            Native.TerminalFree(_terminal);
            _self.Free();
        }
    }
}
