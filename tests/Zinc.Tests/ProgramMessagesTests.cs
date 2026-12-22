using System.ComponentModel;
using Zinc.Terminal;

namespace Zinc.Tests;

public class ProgramMessagesTests
{
    [Theory]
    [InlineData("dir /b", "dir")]
    [InlineData("  \"CD\" folder", "CD")]
    public void MissingBuiltInSuggestsAShell(string line, string command)
    {
        var message = ProgramMessages.StartFailed(line, null, new Win32Exception(2, "File not found"));
        Assert.Contains($"\"{command}\" is a shell command.", message);
        Assert.DoesNotContain("File not found", message);
    }

    [Theory]
    [InlineData("missing", 2)]
    [InlineData("dir", 5)]
    [InlineData(@"C:\bin\dir", 2)]
    [InlineData("dir.exe", 2)]
    [InlineData("pwsh -Command dir", 2)]
    [InlineData("dir", 3)]
    [InlineData("pwsh", 267)]
    public void AmbiguousFailureKeepsTheSystemMessage(string line, int code)
    {
        var message = ProgramMessages.StartFailed(line, null, new Win32Exception(code, "System diagnostic"));
        Assert.Contains($"Couldn't start {line}", message);
        Assert.Contains("System diagnostic", message);
        Assert.DoesNotContain("shell command", message);
    }

    [Fact]
    public void InvalidStartingDirectoryIncludesThePath()
    {
        var message = ProgramMessages.StartFailed("pwsh", @"D:\my projects", new Win32Exception(267));
        Assert.Contains("The starting directory is invalid.\r\n\r\nD:\\my projects", message);
    }

    [Fact]
    public void StartupDetailsRenderAsTextInTheTerminal()
    {
        using var session = new TerminalSession(100, 24, TerminalTheme.Default);
        session.WriteToScreen(ProgramMessages.StartFailed("missing\e[2J", null, new IOException("Read failed\e[2J")));
        var screen = session.ReadScreenText();
        Assert.Contains("Couldn't start missing", screen);
        Assert.Contains("Read failed", screen);
        Assert.Contains("Press any key to close this tab.", screen);
    }

    [Theory]
    [InlineData(0u, "Program exited.")]
    [InlineData(1u, "Program exited with code 1.")]
    [InlineData(0xC000013Au, "Program exited with code 0xC000013A.")]
    public void ExitStatusUsesTheUsualCodeFormat(uint code, string status)
    {
        Assert.Contains($"[{status} Press any key to close this tab.]", ProgramMessages.Exited(code));
    }
}
