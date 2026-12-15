using System.Runtime.InteropServices;

namespace Zinc.Pty;

/// <summary>
/// Reads whether the program on a console reads VT input (<c>ENABLE_VIRTUAL_TERMINAL_INPUT</c>, like WSL and ssh) or
/// console records (like PowerShell and cmd). conhost doesn't tell the terminal when a program changes its input mode,
/// so the mode is read from the console's input buffer itself, which is what conhost goes by too.
/// </summary>
/// <remarks>
/// A process has at most one console, so a read attaches Zinc to the console, opens its input buffer, reads the mode,
/// and frees the console again, all under <see cref="Gate"/>. It takes under half a millisecond, even while the program
/// floods its output. While attached, Zinc gets the console's control events, so a handler that ignores them is
/// installed first. A close event would still end Zinc, because Windows ends a process once its handler for that event
/// returns. So <see cref="ConPty"/> takes <see cref="Gate"/> before it closes a console, and never reads the mode of a
/// console that's closing.
/// </remarks>
public static unsafe partial class ConsoleInputMode
{
    private const uint EnableVirtualTerminalInput = 0x200;
    private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, FileShareRead = 1, FileShareWrite = 2, OpenExisting = 3;
    private const int StdInput = -10, StdOutput = -11, StdError = -12;

    /// <summary>Held while Zinc is attached to a console, and taken by <see cref="ConPty"/> before it closes one.</summary>
    public static readonly object Gate = new();

    private static bool _handlerInstalled, _failureLogged;

    /// <summary>
    /// True when the program on <paramref name="processId"/>'s console reads VT input, false when it reads console
    /// records, or null when the console can't be read (the process is gone, or Zinc already has a console). The caller
    /// holds <see cref="Gate"/>.
    /// </summary>
    public static bool? ReadsVtInput(int processId)
    {
        if (!_handlerInstalled)
        {
            // Without the handler, a Ctrl+C the console raises while Zinc is attached would end Zinc.
            _handlerInstalled = SetConsoleCtrlHandler(&IgnoreControlEvent, 1) != 0;
            if (!_handlerInstalled)
            {
                LogFailure("SetConsoleCtrlHandler");
                return null;
            }
        }

        // Attaching can point the standard handles at the console, and freeing it doesn't point them back.
        var (stdIn, stdOut, stdErr) = (GetStdHandle(StdInput), GetStdHandle(StdOutput), GetStdHandle(StdError));
        if (AttachConsole((uint)processId) == 0)
        {
            LogFailure("AttachConsole");
            return null;
        }

        try
        {
            var input = CreateFileW("CONIN$", GenericRead | GenericWrite, FileShareRead | FileShareWrite, 0, OpenExisting, 0, 0);
            if (input == -1)
            {
                LogFailure("opening CONIN$");
                return null;
            }

            try
            {
                if (GetConsoleMode(input, out var mode) == 0)
                {
                    LogFailure("GetConsoleMode");
                    return null;
                }

                return (mode & EnableVirtualTerminalInput) != 0;
            }
            finally
            {
                CloseHandle(input);
            }
        }
        finally
        {
            FreeConsole();
            SetStdHandle(StdInput, stdIn);
            SetStdHandle(StdOutput, stdOut);
            SetStdHandle(StdError, stdErr);
        }
    }

    private static void LogFailure(string what)
    {
        if (!_failureLogged)
        {
            _failureLogged = true; // once, because every key press would log it again
            Log.Write($"console input mode: {what} failed ({Marshal.GetLastPInvokeError()}), so keys go as VT input");
        }
    }

    [UnmanagedCallersOnly]
    private static int IgnoreControlEvent(uint controlType) => 1;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int AttachConsole(uint processId);

    [LibraryImport("kernel32.dll")]
    private static partial int FreeConsole();

    [LibraryImport("kernel32.dll")]
    private static partial int SetConsoleCtrlHandler(delegate* unmanaged<uint, int> handler, int add);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GetConsoleMode(nint handle, out uint mode);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int which);

    [LibraryImport("kernel32.dll")]
    private static partial int SetStdHandle(int which, nint handle);
}
