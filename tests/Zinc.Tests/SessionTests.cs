using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Zinc.Pty;
using Zinc.Terminal;

namespace Zinc.Tests;

/// <summary>
/// Headless end-to-end tests: a real child process on ConPTY feeding a real
/// libghostty terminal, read back through the formatter. No window involved.
/// </summary>
public class SessionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

#if WINDOWS
    [Fact]
    public void BundledConptyIsDeployed()
    {
        // Guards the packaging footgun: without x64\OpenConsole.exe next to the binary,
        // ConPty silently falls back to the much slower inbox ConPTY.
        Assert.True(ConPty.UsesBundledConpty);
    }
#endif

    [Fact]
    public void AProgramThatDoesNotExistFailsToStartAndLeavesTheSessionUsable()
    {
        // The pane catches this and shows it (a typo, or a shell builtin like `dir` run on its own).
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        Assert.Throws<System.ComponentModel.Win32Exception>(() =>
            session.Start("zinc-no-such-program-4af1", null, 80, 24));
        session.WriteToScreen("still here");
        Assert.Contains("still here", session.ReadScreenText());
    }

    [Fact]
    public async Task ChildOutputReachesScreen()
    {
        using var s = new TestSession("cmd.exe /d /c echo zinc-hello");
        Assert.Equal(0u, await s.ExitCode);
        Assert.Contains("zinc-hello", s.Session.ReadScreenText());
    }

    [Fact]
    public async Task TheChildGetsTheTerminalsVariablesAndOurProcessKeepsItsOwn()
    {
        // As if the tests ran inside Windows Terminal.
        var before = Environment.GetEnvironmentVariable("TERM_PROGRAM");
        Environment.SetEnvironmentVariable("WT_SESSION", "outer");
        try
        {
            // cmd leaves %NAME% as written when the variable isn't set.
            using var s = new TestSession("cmd.exe /d /c echo [%TERM_PROGRAM%][%COLORTERM%][%WT_SESSION%]");
            Assert.Equal(0u, await s.ExitCode);
            Assert.Contains("[zinc][truecolor][%WT_SESSION%]", s.Session.ReadScreenText());

            Assert.Equal(before, Environment.GetEnvironmentVariable("TERM_PROGRAM"));
            Assert.Equal("outer", Environment.GetEnvironmentVariable("WT_SESSION"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WT_SESSION", null);
        }
    }

    [Fact]
    public async Task NonZeroExitCodeIsReported()
    {
        using var s = new TestSession("cmd.exe /d /c exit 7");
        Assert.Equal(7u, await s.ExitCode);
    }

    [Fact]
    public async Task InputRoundTripsThroughChild()
    {
        using var s = new TestSession("cmd.exe /d /q /k prompt $G");
        s.Session.SendInput("echo round-%OS%-trip\r");

        // %OS% expanding proves cmd executed the line rather than us seeing an echo.
        s.WaitForScreen("round-Windows_NT-trip");

        s.Session.SendInput("exit 3\r");
        Assert.Equal(3u, await s.ExitCode);
    }

    [Fact]
    public void ResizeReachesChild()
    {
        using var s = new TestSession("cmd.exe /d /q /k prompt $G");
        s.WaitForScreen(">");
        s.Session.Resize(57, 21, 8, 16);

        // The shell hears of the new size once it settles, which a slow machine (CI's ARM64 runner) can take longer
        // than a fixed wait to get to. So this asks again until the shell reports it, up to the usual timeout.
        var columns = new Regex(@"Columns:\s+57");
        var sw = Stopwatch.StartNew();
        do
        {
            Thread.Sleep(TerminalSession.PtyResizeSettle * 3);
            s.Session.SendInput("mode con\r");
        }
        while (!s.ScreenShows(columns, TimeSpan.FromSeconds(1)) && sw.Elapsed < Timeout);

        s.WaitForScreen(columns);
        s.WaitForScreen(new Regex(@"Lines:\s+21"));
    }

    [Fact]
    public void DisposeKillsChild()
    {
        var s = new TestSession("cmd.exe /d /q /k");
        var pid = s.Session.ProcessId;
        Assert.NotEqual(0, pid);
        using var child = Process.GetProcessById(pid);

        s.Dispose();
        Assert.True(child.WaitForExit(Timeout), "child still running after Dispose");
    }

    [Fact]
    public void QueryRepliesAreWrittenToPty()
    {
        // No child needed: feed VT straight into the terminal and observe replies.
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        var replies = new List<byte[]>();
        session.PtyReplyObserver = replies.Add;

        session.WriteToScreen("\e[6n"); // DSR cursor position: ConPTY waits on this at startup
        Assert.Contains("\e[1;1R", Joined(replies));
    }

    /// <summary>
    /// A Windows PowerShell child that runs <paramref name="script"/> after defining <c>Show</c>, which writes text with
    /// each control character as <c>&lt;n&gt;</c>, so ESC shows on the screen instead of starting a sequence.
    /// </summary>
    internal static TestSession ConsoleProgram(string script) => new(
        "powershell.exe -NoLogo -NoProfile -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(
            "function Show($s) { ($s.ToCharArray() | ForEach-Object { if ([int]$_ -lt 32 -or [int]$_ -eq 127) { \"<$([int]$_)>\" } else { \"$_\" } }) -join '' }\n" + script)),
        cols: 200);

    [Fact]
    public void AConsoleProgramReadsTheRepliesToItsQueries()
    {
        // The queries fastfetch and other image tools send: cursor position, device attributes, XTVERSION, and a Kitty
        // graphics query. ConPTY reads a cursor position report as the F3 key, and drops the Kitty reply, unless
        // ConPty sends them in the form win32 input mode needs.
        using var s = ConsoleProgram("""
            $e = [char]27
            [Console]::Write("$e[6n$e[c$e[>q$e" + "_Gi=31,s=1,v=1,a=q,t=d,f=24;AAAA$e\")
            $got = ""; $quiet = [Diagnostics.Stopwatch]::StartNew()
            while ($quiet.ElapsedMilliseconds -lt 1500) {
                if ([Console]::KeyAvailable) { $got += [Console]::ReadKey($true).KeyChar; $quiet.Restart() } else { Start-Sleep -Milliseconds 10 }
            }
            [Console]::Write("`r`ngot " + (Show $got) + " end`r`n")
            """);
        s.WaitForScreen(new Regex(@"got .* end"));
        var got = Regex.Match(s.Session.ReadScreenText(), "got (.*) end").Groups[1].Value;
        Assert.Matches(@"<27>\[\d+;\d+R", got);
        Assert.Matches(@"<27>\[\?[\d;]+c", got);
        Assert.Contains("<27>P>|zinc", got);
        Assert.Contains("<27>_Gi=31;OK<27>\\", got);
    }

    [Fact]
    public void AConsoleProgramGetsEscapeAndAltKeysWhole()
    {
        // Once ConPTY has had a win32 input record, it holds back a lone ESC (or ESC [) as the start of a sequence, and
        // the next key would arrive merged with it as Alt+key. ConPty sends those keys as records instead.
        using var s = ConsoleProgram("""
            [Console]::Write("ready`r`n")
            $keys = @()
            do { $k = [Console]::ReadKey($true); $keys += "$([int]$k.KeyChar)/$([int]$k.Modifiers)" } until ($k.KeyChar -eq 'q')
            [Console]::Write("keys " + ($keys -join ' ') + " end`r`n")
            """);
        s.WaitForScreen("ready");
        s.Session.SendInput("\e");
        s.Session.SendInput("\e[");
        s.Session.SendInput("\e\x7f");
        s.Session.SendInput("\e\e");
        s.Session.SendInput("q");
        s.WaitForScreen(new Regex(@"keys .* end"));

        // Escape, Alt+[ (whatever else the layout needs for [), Alt+Backspace, Alt+Escape as two Escapes, and q, with
        // ConsoleModifiers' Alt = 1.
        Assert.Matches(@"keys 27/0 91/\d+ 8/1 27/0 27/0 113/0 end", s.Session.ReadScreenText());
    }

    [Fact]
    public void AProgramReadingVtInputGetsAltEscapeAsTwoEscapes()
    {
        // ESC ESC is Alt+Escape. If Zinc sent those two bytes as they are, ConPTY would hold back the second ESC until the next key.
        using var s = ConsoleProgram("""
            Add-Type -Name K -Namespace W -MemberDefinition '[DllImport("kernel32.dll")] public static extern IntPtr GetStdHandle(int n); [DllImport("kernel32.dll")] public static extern bool SetConsoleMode(IntPtr h, uint m); [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern bool ReadConsoleW(IntPtr h, char[] b, uint n, out uint r, IntPtr c);'
            $h = [W.K]::GetStdHandle(-10); [void][W.K]::SetConsoleMode($h, 0x200) # ENABLE_VIRTUAL_TERMINAL_INPUT only
            [Console]::Write("ready`r`n")
            $got = ''; $buf = New-Object char[] 64; $r = 0
            do { [void][W.K]::ReadConsoleW($h, $buf, 64, [ref]$r, [IntPtr]::Zero); $got += -join $buf[0..($r-1)] } until ($got.Length -ge 2)
            [Console]::Write("got " + (Show $got) + " end`r`n")
            """);
        s.WaitForScreen("ready");
        s.Session.SendInput("\e\e");
        s.WaitForScreen(new Regex(@"got .* end"));
        Assert.Contains("got <27><27> end", s.Session.ReadScreenText());
    }

    [Fact]
    public void SizeReportsAreAnswered()
    {
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        var replies = new List<byte[]>();
        session.PtyReplyObserver = replies.Add;
        session.Resize(100, 30, 9, 18);

        // XTWINOPS cell size / text area in chars, and the report sent on enabling
        // in-band resize. libghostty drops all of them unless the OPT_SIZE callback is installed.
        session.WriteToScreen("\e[16t\e[18t\e[?2048h");
        var all = Joined(replies);
        Assert.Contains("\e[6;18;9t", all);
        Assert.Contains("\e[8;30;100t", all);
        Assert.Contains("\e[48;30;100;540;900t", all);
    }

    [Fact]
    public void Osc52WritesReachTheClipboardWriter()
    {
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        var copied = new List<string>();
        session.ClipboardWriter = copied.Add;

        session.WriteToScreen("\e]52;c;aMOpbGxv\x07"); // "héllo"
        session.WriteToScreen("\e]52;p;aWdub3JlZA==\x07"); // primary selection: no Windows counterpart
        Assert.Equal(["héllo"], copied);

        session.ClipboardWriter = null; // denied: nothing arrives, nothing breaks
        session.WriteToScreen("\e]52;c;aGk=\x07");
        Assert.Single(copied);
    }

    [Fact]
    public void Osc52ReadsAreAnsweredOnlyWhenAllowed()
    {
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        var replies = new List<byte[]>();
        session.PtyReplyObserver = replies.Add;

        session.WriteToScreen("\e]52;c;?\x07");
        Assert.DoesNotContain("aGk=", Joined(replies)); // denied by default

        session.ClipboardReader = () => "hi";
        session.WriteToScreen("\e]52;c;?\x07");
        Assert.Contains("\e]52;c;aGk=", Joined(replies));
    }

    [Fact]
    public void FindsHyperlinksAndPlainUrls()
    {
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        session.WriteToScreen("ab \e]8;;https://example.com/x\e\\link text\e]8;;\e\\ cd\r\n");
        session.WriteToScreen("see (https://ghostty.org/docs) here");

        // "link text" occupies columns 3..11.
        Assert.Equal(new LinkMatch("https://example.com/x", 0, 3, 0, 11, Explicit: true), session.LinkAt(7, 0));
        Assert.Null(session.LinkAt(1, 0));
        Assert.Null(session.LinkAt(13, 0));

        // "https://ghostty.org/docs" occupies columns 5..28, and the parentheses stay out.
        Assert.Equal(new LinkMatch("https://ghostty.org/docs", 1, 5, 1, 28, Explicit: false), session.LinkAt(10, 1));
        Assert.Null(session.LinkAt(29, 1));
    }

    [Fact]
    public void UrlsSpanSoftWrappedRows()
    {
        // 20 columns: row 0 is "go https://example.c", row 1 "om/a/long/path ok".
        using var session = new TerminalSession(20, 5, TerminalTheme.Default);
        session.WriteToScreen("go https://example.com/a/long/path ok");

        var expected = new LinkMatch("https://example.com/a/long/path", 0, 3, 1, 13, Explicit: false);
        Assert.Equal(expected, session.LinkAt(5, 0));  // on the first part
        Assert.Equal(expected, session.LinkAt(2, 1));  // on the continuation
        Assert.Null(session.LinkAt(16, 1));             // "ok"
    }

    [Fact]
    public void WrappedUrlsReachIntoTheScrollback()
    {
        // 3 rows: the URL's first row scrolls off the top, its continuation is the top visible row.
        using var session = new TerminalSession(20, 3, TerminalTheme.Default);
        session.WriteToScreen("go https://example.com/a/long/path ok\r\nnext\r\nlast");

        var link = session.LinkAt(2, 0);
        Assert.Equal(new LinkMatch("https://example.com/a/long/path", -1, 3, 0, 13, Explicit: false), link);

        // Scrolled up a row, the whole link is visible: rows 0 and 1.
        session.ScrollLines(-1);
        Assert.Equal(new LinkMatch("https://example.com/a/long/path", 0, 3, 1, 13, Explicit: false), session.LinkAt(2, 1));
    }

    [Fact]
    public void HyperlinksSpanSoftWrappedRows()
    {
        using var session = new TerminalSession(10, 5, TerminalTheme.Default);
        // 10 columns: row 0 is "see click ", row 1 "here now e", so the link text "click here now"
        // runs from column 4 of row 0 to column 7 of row 1.
        session.WriteToScreen("see \e]8;;https://example.com/\e\\click here now\e]8;;\e\\ end");

        var expected = new LinkMatch("https://example.com/", 0, 4, 1, 7, Explicit: true);
        Assert.Equal(expected, session.LinkAt(5, 0));
        Assert.Equal(expected, session.LinkAt(1, 1));
        Assert.Null(session.LinkAt(9, 1)); // the "e" of "end"
    }

    [Fact]
    public void ScrollbackKeepsTenThousandLines()
    {
        // libghostty's default byte limit would prune this to about 700 rows at 120 columns.
        using var session = new TerminalSession(120, 30, TerminalTheme.Default);
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < 12_000; i++)
        {
            text.Append($"line {i} some typical build output text here\r\n");
        }

        session.WriteToScreen(text.ToString());
        var total = session.GetScrollbar().Total;
        Assert.InRange(total, 9_000ul, 11_000ul); // the line limit, give or take a page (pruned whole)
    }

    [Fact]
    public void ScrollbarReportsScrollbackAndScrollsToRow()
    {
        using var session = new TerminalSession(20, 10, TerminalTheme.Default);
        var sb = session.GetScrollbar();
        Assert.Equal(sb.Len, sb.Total); // nothing to scroll yet

        session.WriteToScreen(string.Concat(Enumerable.Range(1, 100).Select(i => $"line {i}\r\n")));
        sb = session.GetScrollbar();
        Assert.Equal(10u, sb.Len);
        Assert.True(sb.Total > sb.Len, $"total {sb.Total}");
        Assert.Equal(sb.Total - sb.Len, sb.Offset); // following the bottom

        session.ScrollToRow(5);
        Assert.Equal(5u, session.GetScrollbar().Offset);
        Assert.StartsWith("line 6", ViewportTopLine(session));

        session.ScrollToRow(0);
        Assert.Equal(0u, session.GetScrollbar().Offset);
        Assert.StartsWith("line 1", ViewportTopLine(session));
    }

    private static unsafe string ViewportTopLine(TerminalSession session)
    {
        // Read the first viewport row's text through a grid ref.
        var text = new System.Text.StringBuilder();
        var cps = stackalloc uint[4];
        lock (session.Lock)
        {
            for (ushort x = 0; x < 8; x++)
            {
                var gridRef = default(Zinc.Ghostty.GhosttyGridRef);
                var point = new Zinc.Ghostty.GhosttyPoint { Tag = Zinc.Ghostty.PointTag.Viewport, X = x, Y = 0 };
                Zinc.Ghostty.Native.TerminalGridRef(session.Handle, point, &gridRef);
                nuint n;
                if (GridRefGraphemes(&gridRef, cps, 4, &n) == 0 && n > 0)
                {
                    text.Append((char)cps[0]);
                }
            }
        }

        return text.ToString();
    }

    [System.Runtime.InteropServices.DllImport("ghostty-vt", EntryPoint = "ghostty_grid_ref_graphemes")]
    private static extern unsafe int GridRefGraphemes(Zinc.Ghostty.GhosttyGridRef* gridRef, uint* buf, nuint len, nuint* outLen);

    private static string Joined(List<byte[]> replies) => string.Concat(replies.Select(Encoding.UTF8.GetString));

    internal sealed class TestSession : IDisposable
    {
        private readonly TaskCompletionSource<uint> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TestSession(string commandLine, ushort cols = 80, ushort rows = 24,
            IReadOnlyDictionary<string, string?>? environment = null)
        {
            Session = new TerminalSession(cols, rows, TerminalTheme.Default);
            Session.Resize(cols, rows, 8, 16);
            Session.ProcessExited += code => _exit.TrySetResult(code);
            Session.Start(commandLine, Environment.CurrentDirectory, cols, rows, environment);
        }

        public TerminalSession Session { get; }

        public Task<uint> ExitCode => _exit.Task.WaitAsync(Timeout);

        public void WaitForScreen(string text) => WaitForScreen(new Regex(Regex.Escape(text)));

        public void WaitForScreen(Regex pattern)
        {
            if (!ScreenShows(pattern, Timeout))
            {
                Assert.Fail($"'{pattern}' never appeared. Screen:\n{Session.ReadScreenText()}");
            }
        }

        /// <summary>Whether <paramref name="pattern"/> appears on the screen within <paramref name="within"/>.</summary>
        public bool ScreenShows(Regex pattern, TimeSpan within)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < within)
            {
                if (pattern.IsMatch(Session.ReadScreenText()))
                {
                    return true;
                }

                Thread.Sleep(50);
            }

            return false;
        }

        public void Dispose() => Session.Dispose();
    }
}
