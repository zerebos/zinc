using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Windows.System;
using Zinc.Ghostty;
using Zinc.Input;
using Zinc.Terminal;

namespace Zinc.Tests;

/// <summary>
/// Zinc reads a console's input mode by attaching to the console, which a process can do only while it has no console
/// of its own. Zinc is a windowed app and has none, but the test runner is a console program. So the tests that read a
/// console's input mode free the runner's console while they run, one at a time, and attach to the parent's console
/// again afterwards.
/// </summary>
public sealed partial class WithoutAConsole : IDisposable
{
    private const int StdInput = -10, StdOutput = -11, StdError = -12;
    private readonly (nint In, nint Out, nint Err) _std = (GetStdHandle(StdInput), GetStdHandle(StdOutput), GetStdHandle(StdError));

    public WithoutAConsole() => FreeConsole();

    public void Dispose()
    {
        AttachConsole(uint.MaxValue); // ATTACH_PARENT_PROCESS
        SetStdHandle(StdInput, _std.In);
        SetStdHandle(StdOutput, _std.Out);
        SetStdHandle(StdError, _std.Err);
    }

    [LibraryImport("kernel32.dll")]
    private static partial int FreeConsole();

    [LibraryImport("kernel32.dll")]
    private static partial int AttachConsole(uint processId);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int which);

    [LibraryImport("kernel32.dll")]
    private static partial int SetStdHandle(int which, nint handle);
}

[CollectionDefinition(nameof(WithoutAConsole), DisableParallelization = true)]
public sealed class WithoutAConsoleCollection : ICollectionFixture<WithoutAConsole>;

/// <summary>Keys go as win32 input records to programs that read console records, and as VT input to the rest.</summary>
[Collection(nameof(WithoutAConsole))]
public class KeyRecordTests
{
    /// <summary>
    /// Presses and releases a key the way TerminalControl does, given what a US layout types for it with every held
    /// modifier, with Ctrl and Alt released, and with Shift released too.
    /// </summary>
    private static void PressAndRelease(TerminalSession session, VirtualKey vk, uint scanCode, GhosttyKey key,
        string text, string noCtrlAlt, string unshifted, bool shift = false, bool ctrl = false)
    {
        var mods = (shift ? GhosttyMods.Shift : 0) | (ctrl ? GhosttyMods.Ctrl : 0);
        var press = new KeyPress(key, false, shift, ctrl, false, mods, text, noCtrlAlt, unshifted);
        Assert.True(session.SendKeyPress(press, KeyMap.Win32Key(vk, scanCode, false, text)));
        session.SendKeyRelease(key, mods);
    }

    /// <summary>The keys that VT input can't carry to a program that reads console records, like PSReadLine.</summary>
    private static void PressKeysVtInputLoses(TerminalSession session)
    {
        PressAndRelease(session, VirtualKey.Enter, 0x1C, GhosttyKey.Enter, "\r", "\r", "\r", shift: true);
        PressAndRelease(session, VirtualKey.Enter, 0x1C, GhosttyKey.Enter, "\n", "\r", "\r", ctrl: true);
        PressAndRelease(session, VirtualKey.Space, 0x39, GhosttyKey.Space, " ", " ", " ", ctrl: true);
        PressAndRelease(session, VirtualKey.A, 0x1E, GhosttyKey.A, "\x01", "A", "a", shift: true, ctrl: true);
    }

    [Fact]
    public void AConsoleProgramGetsKeysAsRecords()
    {
        // VT input has no way to tell PSReadLine about Shift+Enter, Ctrl+Space, or Ctrl+Shift+A, because ConPTY drops
        // their sequences or types them as text. As records, they arrive as the keys they are, and their releases add
        // nothing.
        using var s = SessionTests.ConsoleProgram("""
            [Console]::Write("ready`r`n")
            $keys = @()
            do { $k = [Console]::ReadKey($true); $keys += "$($k.Key)/$([int]$k.KeyChar)/$([int]$k.Modifiers)" } until ($k.KeyChar -eq 'q')
            [Console]::Write("keys " + ($keys -join ' ') + " end`r`n")
            """);
        s.WaitForScreen("ready");
        PressKeysVtInputLoses(s.Session);
        s.Session.SendInput("q");
        s.WaitForScreen(new Regex(@"keys .* end"));

        // In ConsoleModifiers, Shift is 2 and Control is 4.
        Assert.Matches(@"keys Enter/13/2 Enter/10/4 Spacebar/\d+/4 A/1/6 Q/113/0 end", s.Session.ReadScreenText());
    }

    [Fact]
    public void AReleaseGoesAsARecordOnlyAfterItsPressDid()
    {
        using var s = SessionTests.ConsoleProgram("[Console]::Write(\"ready`r`n\"); Start-Sleep 30");
        s.WaitForScreen("ready");
        var ctrlA = new KeyPress(GhosttyKey.A, false, false, true, false, GhosttyMods.Ctrl, "\x01", "a", "a");
        Assert.NotEmpty(s.Session.EncodeKeyPress(ctrlA, KeyMap.Win32Key(VirtualKey.A, 0x1E, false, "\x01")));
        Assert.StartsWith("\e[65;30;1;0;", Encoding.ASCII.GetString(s.Session.EncodeKeyRelease(GhosttyKey.A, GhosttyMods.Ctrl)));

        // The release of this press went to another window, and the key's next press took another path.
        s.Session.EncodeKeyPress(ctrlA, KeyMap.Win32Key(VirtualKey.A, 0x1E, false, "\x01"));
        s.Session.ForgetKeyPress(GhosttyKey.A);
        Assert.Empty(s.Session.EncodeKeyRelease(GhosttyKey.A, GhosttyMods.None));
    }

    [Fact]
    public void AReleaseOnlyGoesToTheProtocolThatGotThePress()
    {
        using var s = SessionTests.ConsoleProgram("[Console]::WriteLine('ready'); Start-Sleep 30");
        s.WaitForScreen("ready");
        var press = new KeyPress(GhosttyKey.A, false, false, true, false, GhosttyMods.Ctrl, "\x01", "a", "a");
        var win32 = KeyMap.Win32Key(VirtualKey.A, 0x1E, false, "\x01");
        string Down() => Encoding.ASCII.GetString(s.Session.EncodeKeyPress(press, win32));
        string Up() => Encoding.ASCII.GetString(s.Session.EncodeKeyRelease(press.Key, press.Mods));

        Assert.StartsWith("\e[65;30;1;1;", Down());
        s.Session.WriteToScreen("\e[?9001l");
        Assert.Empty(Up());
        Assert.Equal("\x01", Down());
        s.Session.WriteToScreen("\e[?9001h");
        Assert.Empty(Up());

        Assert.StartsWith("\e[65;30;1;1;", Down());
        s.Session.WriteToScreen("\e[>3u");
        Assert.Empty(Up());
        Assert.Equal("\e[97;5u", Down());
        Assert.Equal("\e[97;5:3u", Up());
        Assert.Equal("\e[97;5u", Down());
        s.Session.WriteToScreen("\e[<u");
        Assert.Empty(Up());
        Assert.StartsWith("\e[65;30;1;1;", Down());
        Assert.StartsWith("\e[65;30;1;0;", Up());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeyUsesTheModeInEffectWhenEncodingStarts(bool enable)
    {
        using var s = SessionTests.ConsoleProgram("[Console]::WriteLine('ready'); Start-Sleep 30");
        s.WaitForScreen("ready");
        var press = new KeyPress(GhosttyKey.A, false, false, true, false, GhosttyMods.Ctrl, "\x01", "a", "a");
        var win32 = KeyMap.Win32Key(VirtualKey.A, 0x1E, false, "\x01");
        var encoded = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var key = new Thread(() =>
        {
            try
            {
                encoded.SetResult(s.Session.EncodeKeyPress(press, win32));
            }
            catch (Exception ex)
            {
                encoded.SetException(ex);
            }
        }) { IsBackground = true };

        // Stand in for the reader. Change mode 9001 while the key is waiting for the terminal lock.
        lock (s.Session.Lock)
        {
            s.Session.WriteToScreen(enable ? "\e[?9001l" : "\e[?9001h");
            key.Start();
            Assert.True(SpinWait.SpinUntil(() => (key.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0,
                TimeSpan.FromSeconds(5)));
            s.Session.WriteToScreen(enable ? "\e[?9001h" : "\e[?9001l");
        }

        var bytes = await encoded.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(enable ? "\e[65;30;1;1;8;1_" : "\x01", Encoding.ASCII.GetString(bytes));
        Assert.Equal(enable, s.Session.SendKeyRelease(press.Key, press.Mods));
    }

    [Fact]
    public async Task AKeyPressedWhileAProgramFloodsItsOutputDoesNotWait()
    {
        // A deadlock also blocks session disposal, so run this test in its own process with a timeout.
        const string child = "ZINC_TEST_FLOOD_CHILD";
        if (Environment.GetEnvironmentVariable(child) != "1")
        {
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Zinc.Tests.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "-method", $"{typeof(KeyRecordTests).FullName}.{nameof(AKeyPressedWhileAProgramFloodsItsOutputDoesNotWait)}" },
                Environment = { [child] = "1" },
            };
            using var process = Process.Start(start)!;
            var cancel = TestContext.Current.CancellationToken;
            var output = process.StandardOutput.ReadToEndAsync(cancel);
            var errors = process.StandardError.ReadToEndAsync(cancel);
            try
            {
                await Task.WhenAll(process.WaitForExitAsync(cancel), output, errors).WaitAsync(TimeSpan.FromSeconds(20), cancel);
                var report = await output + await errors;
                Assert.True(process.ExitCode == 0, report);
                Assert.Contains("Total: 1, Errors: 0, Failed: 0,", report); // a filter that matched no test also exits 0
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }

            return;
        }

        // conhost holds its console lock while it waits for room in the output pipe. Reading the console's mode
        // under the terminal lock would block the reader that drains that pipe.
        using var s = SessionTests.ConsoleProgram("""
            [Console]::Write("ready`r`n"); $b = (('x' * 150) + "`r`n") * 400
            while ($true) { [Console]::Write($b) }
            """);
        s.WaitForScreen("xxxx");
        var press = new KeyPress(GhosttyKey.ArrowUp, false, false, false, false, GhosttyMods.None, "", "", "");
        var win32 = KeyMap.Win32Key(VirtualKey.Up, 0x48, true, "");
        for (var i = 0; i < 50; i++)
        {
            Assert.True(s.Session.SendKeyPress(press, win32), $"press {i}");
            Assert.True(s.Session.SendKeyRelease(press.Key, press.Mods), $"release {i}");
        }
    }

    [Fact]
    public void EnterAsARecordStillStartsCmdsCommand()
    {
        // cmd can't mark where its command starts, so its prompt asks Zinc to note Enter, which a record carries
        // without the CR that SendInput looks for.
        using var s = new SessionTests.TestSession("cmd.exe /d /q",
            environment: new Dictionary<string, string?> { ["PROMPT"] = ShellIntegration.CmdPrompt(null) });
        s.WaitForScreen(">");
        s.Session.SendInput("echo hi");
        PressAndRelease(s.Session, VirtualKey.Enter, 0x1C, GhosttyKey.Enter, "\r", "\r", "\r");
        s.WaitForScreen(new Regex(@"hi\r?\n.*>", RegexOptions.Singleline));

        var command = Assert.Single(s.Session.Commands(), c => c.Text == "echo hi");
        Assert.False(command.Running);
    }

    [Fact]
    public void AProgramReadingVtInputStillGetsVtInput()
    {
        // WSL and ssh read VT input, where libghostty's encoding says more than a record would (Shift+Enter included).
        using var s = SessionTests.ConsoleProgram("""
            Add-Type -Name K -Namespace W -MemberDefinition '[DllImport("kernel32.dll")] public static extern IntPtr GetStdHandle(int n); [DllImport("kernel32.dll")] public static extern bool SetConsoleMode(IntPtr h, uint m); [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern bool ReadConsoleW(IntPtr h, char[] b, uint n, out uint r, IntPtr c);'
            $h = [W.K]::GetStdHandle(-10); [void][W.K]::SetConsoleMode($h, 0x200) # ENABLE_VIRTUAL_TERMINAL_INPUT only
            [Console]::Write("ready`r`n")
            $got = ''; $buf = New-Object char[] 64; $r = 0
            do { [void][W.K]::ReadConsoleW($h, $buf, 64, [ref]$r, [IntPtr]::Zero); $got += -join $buf[0..($r-1)] } until ($got.EndsWith('q'))
            [Console]::Write("got " + (Show $got) + " end`r`n")
            """);
        s.WaitForScreen("ready");
        PressKeysVtInputLoses(s.Session);
        s.Session.SendInput("q");
        s.WaitForScreen(new Regex(@"got .* end"));
        Assert.Contains("got <27>[27;2;13~<27>[27;5;13~<0><27>[97;6uq end", s.Session.ReadScreenText());
    }
}
