using System.ComponentModel;

namespace Zinc.Terminal;

/// <summary>Messages Zinc writes into a tab when its program can't start or has exited.</summary>
public static class ProgramMessages
{
    private const int FileNotFound = 2;
    private const int InvalidDirectory = 267;
    private const string Close = "Press any key to close this tab.";

    public static string StartFailed(string commandLine, string? directory, Exception error)
    {
        var detail = PlainText(error.Message);
        if (error is Win32Exception { NativeErrorCode: InvalidDirectory } && !string.IsNullOrWhiteSpace(directory))
        {
            detail = $"The starting directory is invalid.\r\n\r\n{PlainText(directory)}";
        }
        else if (error is Win32Exception { NativeErrorCode: FileNotFound } &&
            ShellIntegration.Split(commandLine).FirstOrDefault() is { } command &&
            command.ToLowerInvariant() is "dir" or "cd" or "echo" or "set" or "cls" or "copy" or "del" or "type" or "mkdir" or "rmdir")
        {
            detail = $"\"{command}\" is a shell command. Open Command Prompt and run it there.";
        }

        return $"\e[0;31mCouldn't start {PlainText(commandLine)}\e[0m\r\n{detail}\r\n\r\n\e[0;2m{Close}\e[0m";
    }

    public static string Exited(uint code)
    {
        var status = code == 0 ? "Program exited." : $"Program exited with code {ExitCodes.Format(code)}.";
        return $"\r\n\e[0;2m[{status} {Close}]\e[0m";
    }

    // The terminal parses these strings as output. Only Zinc's own formatting should reach it as control codes.
    private static string PlainText(string text) =>
        text.Any(char.IsControl) ? new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()) : text;
}
