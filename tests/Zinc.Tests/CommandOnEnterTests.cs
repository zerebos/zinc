using Zinc.Terminal;

namespace Zinc.Tests;

/// <summary>
/// A shell whose prompt mark asks Zinc to mark each command's start on Enter (cmd, OSH), because it can't send C itself.
/// </summary>
public class CommandOnEnterTests
{
    // OSH's marks as Zinc's bash script sends them, which is A from PROMPT_COMMAND and then the prompt with B at the end of PS1.
    private const string PromptStart = "\e]133;A;aid=1;redraw=last;zinc_c=enter\a";
    private const string PromptEnd = "osh$ \e]133;B\a";

    private static string Summary(TerminalSession session) =>
        string.Join(" | ", session.Commands().Select(c => $"{c.Text ?? "-"}:{(c.Running ? "running" : c.ExitCode?.ToString() ?? "?")}"));

    [Fact]
    public void EnterAtThePromptStartsTheCommand()
    {
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        session.WriteToScreen(PromptStart + PromptEnd);
        session.SendInput("false\r");
        session.WriteToScreen("false\r\n\e]133;D;1\a" + PromptStart + PromptEnd);
        Assert.Equal("false:1 | -:?", Summary(session));
    }

    [Fact]
    public void EnterTypedAheadOfWhereTypingStartsStillStartsTheCommand()
    {
        // The Enter reaches Zinc after the prompt's start but before its B, so the command starts once the B arrives.
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        session.WriteToScreen(PromptStart);
        session.SendInput("false\r");
        session.WriteToScreen(PromptEnd + "false\r\n\e]133;D;1\a" + PromptStart + PromptEnd);
        Assert.Equal("false:1 | -:?", Summary(session));
    }

    [Fact]
    public void AnEnterBeforeAPromptThatNeverTookInputDoesNotCarryOver()
    {
        // A new prompt forgets an Enter that came before the earlier prompt's B, so the new prompt's line isn't taken as a command.
        using var session = new TerminalSession(80, 24, TerminalTheme.Default);
        session.WriteToScreen(PromptStart);
        session.SendInput("\r");
        session.WriteToScreen("\r\n" + PromptStart + PromptEnd + "\r\nmore output\r\n");
        Assert.Equal("-:? | -:?", Summary(session)); // two prompts, and no command
    }
}
