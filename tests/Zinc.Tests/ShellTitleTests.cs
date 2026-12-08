using Zinc.Terminal;

namespace Zinc.Tests;

public class ShellTitleTests
{
    private const string Home = @"C:\Users\JDoe";

    private static string Title(bool? atPrompt, string? folder = null, string? command = null, string program = "",
        bool programSinceCommand = false, bool shellTitles = true, bool programTitles = true, double ranSeconds = 5) =>
        ShellTitle.Choose(shellTitles, programTitles, atPrompt, folder, command, atPrompt == false ? Now.AddSeconds(-ranSeconds) : null,
            Now, program, programSinceCommand ? program : null, Home);

    private static readonly double Leads = ShellTitle.CommandLeadsAfter.TotalSeconds;

    [Fact]
    public void ANewTerminalKeepsItsProfilesNameUntilTheFirstPrompt()
    {
        const string path = "C:\\Program Files\\PowerShell\\7\\pwsh.exe"; // what pwsh sets as it starts
        var started = Now.AddSeconds(-0.5);
        string Program(bool marksExpected, bool? atPrompt, DateTime? since) => ShellTitle.ProgramTitleAt(path, marksExpected, atPrompt, since, Now);

        // A shell Zinc set up hasn't shown a prompt yet, so the title is empty and the tab shows the profile's name.
        Assert.Equal("", Title(null, program: Program(true, null, started)));
        Assert.Equal(ShellTitle.FirstPromptWait - TimeSpan.FromSeconds(0.5), ShellTitle.UntilFirstPromptWaitEnds(true, null, started, Now));

        // The first prompt ends the wait, and so does reaching `FirstPromptWait`. After either one, the program's title shows.
        Assert.Equal(path, Program(true, true, started));
        Assert.Equal(path, Title(null, program: Program(true, null, Now - ShellTitle.FirstPromptWait)));
        Assert.Null(ShellTitle.UntilFirstPromptWaitEnds(true, null, Now - ShellTitle.FirstPromptWait, Now));

        // A program Zinc didn't set up has only its own title, so it never waits.
        Assert.Equal(path, Title(null, program: Program(false, null, started)));
        Assert.Null(ShellTitle.UntilFirstPromptWaitEnds(false, null, started, Now));
    }

    [Fact]
    public void AQuickCommandNeverNamesTheTab()
    {
        // For a quick command like ls or git status, the folder stays, as in a pane header, until the command has run
        // long enough to lead.
        Assert.Equal(@"~\dev\zinc", Title(false, @"C:\Users\JDoe\dev\zinc", "git status", ranSeconds: Leads - 0.05));
        Assert.True(ShellTitle.ChoosesFolder(true, true, false, @"C:\Users\JDoe\dev\zinc", "git status", Now.AddSeconds(-(Leads - 0.05)),
            Now, "", null));
        Assert.Equal("npm test", Title(false, @"C:\Users\JDoe\dev\zinc", "npm test", ranSeconds: Leads + 0.01));
        Assert.False(ShellTitle.ChoosesFolder(true, true, false, @"C:\Users\JDoe\dev\zinc", "npm test", Now.AddSeconds(-(Leads + 0.01)),
            Now, "", null));

        // A title the program set names the tab once that title has lasted long enough (RunningProgramTitle), however new the command.
        Assert.Equal("vim: notes.md", Title(false, @"C:\Users\JDoe", "vim notes.md", "vim: notes.md", programSinceCommand: true, ranSeconds: 0.01));
        Assert.False(ShellTitle.ChoosesFolder(true, true, false, @"C:\Users\JDoe", "vim notes.md", Now.AddSeconds(-0.01), Now,
            "vim: notes.md", "vim: notes.md"));
    }

    [Fact]
    public void FolderAtThePromptCommandWhileItRuns()
    {
        Assert.Equal(@"~\dev\zinc", Title(true, @"C:\Users\JDoe\dev\zinc", program: "zn.exe"));
        Assert.Equal("git log --oneline", Title(false, @"C:\Users\JDoe", "git log --oneline", "old title"));
    }

    [Fact]
    public void AProgramsOwnTitleWinsWhileItRuns()
    {
        Assert.Equal("vim: notes.md", Title(false, command: "vim notes.md", program: "vim: notes.md", programSinceCommand: true));
        // Set before the command (by the shell's prompt): the command's text instead.
        Assert.Equal("vim notes.md", Title(false, command: "vim notes.md", program: "jdoe@fedora:~"));
        Assert.Equal("vim notes.md", Title(false, command: "vim notes.md", program: "vim: x", programSinceCommand: true, programTitles: false));
    }

    [Fact]
    public void WhatsMissingFallsBack()
    {
        Assert.Equal("pwsh", Title(null, @"C:\x", "ls", "pwsh")); // no marks: the program's, as before
        Assert.Equal("pwsh", Title(true, null, null, "pwsh"));    // no folder reported yet
        Assert.Equal("pwsh", Title(false, null, null, "pwsh"));   // command text unknown
        Assert.Equal("", Title(null, program: "pwsh", programTitles: false));
        Assert.Equal("pwsh", Title(true, @"C:\x", program: "pwsh", shellTitles: false));
    }

    [Theory]
    [InlineData(@"C:\Users\JDoe", "~")]
    [InlineData(@"c:\users\jdoe\src\", @"~\src")]
    [InlineData(@"C:\Users\JDoe2", @"C:\Users\JDoe2")]      // a sibling isn't home
    [InlineData("/c/Users/JDoe/src", "~/src")]              // Git Bash, MSYS2
    [InlineData("/home/jdoe", "~")]                         // WSL
    [InlineData("/home/jdoe/dev/zinc", "~/dev/zinc")]
    [InlineData("/root/x", "~/x")]
    [InlineData("/homeless", "/homeless")]
    [InlineData("/etc/nginx", "/etc/nginx")]
    [InlineData(@"D:\work", @"D:\work")]
    public void HomeIsATilde(string path, string shown)
    {
        Assert.Equal(shown, ShellTitle.Folder(path, Home));
    }

    [Theory]
    [InlineData(@"~\dev\zinc", null)] // a shell's title, which is the folder itself
    [InlineData(@"C:\Users\JDoe\dev\zinc - vim", null)] // a program's title that names the folder in full
    [InlineData("npm test", @"~\dev\zinc")]
    public void TheFolderAfterATitleIsShortAndNotSaidTwice(string title, string? after) =>
        Assert.Equal(after, ShellTitle.FolderAfter(title, @"C:\Users\JDoe\dev\zinc", @"C:\Users\JDoe"));

    [Fact]
    public void LongOrSeveralLineCommandsAreCut()
    {
        Assert.Equal("for x in 1 2 3; do", Title(false, command: "for x in 1 2 3; do\n  echo $x\ndone"));
        var long_ = new string('a', 120);
        Assert.Equal(80, Title(false, command: long_).Length);
        Assert.EndsWith("…", Title(false, command: long_));
    }

    private static readonly DateTime Now = new(2026, 10, 11, 12, 0, 0, DateTimeKind.Utc);

    private static HeaderTitle Header(bool? atPrompt, string? folder = null, string? command = null, double ranSeconds = 5,
        string program = "", bool programSinceCommand = false, bool programTitles = true) =>
        ShellTitle.Header(programTitles, atPrompt, folder, command, atPrompt == false ? Now.AddSeconds(-ranSeconds) : null, Now,
            program, programSinceCommand ? program : null, Home, "PowerShell");

    [Fact]
    public void HeaderLeadsWithTheFolderAtThePromptAndTheCommandWhileItRuns()
    {
        Assert.Equal(new HeaderTitle(@"~\dev\zinc", "PowerShell", LeadIsFolder: true), Header(true, @"C:\Users\JDoe\dev\zinc"));
        Assert.Equal(new HeaderTitle("npm test", @"~\dev\zinc", DetailIsFolder: true), Header(false, @"C:\Users\JDoe\dev\zinc", "npm test"));
    }

    [Fact]
    public void HeaderKeepsTheFolderUntilACommandHasRunLongEnough()
    {
        // git status, ls: never in the header.
        Assert.Equal(new HeaderTitle(@"~\dev\zinc", "PowerShell", LeadIsFolder: true),
            Header(false, @"C:\Users\JDoe\dev\zinc", "git status", ranSeconds: Leads - 0.01));
        Assert.Equal(new HeaderTitle("npm test", @"~\dev\zinc", DetailIsFolder: true),
            Header(false, @"C:\Users\JDoe\dev\zinc", "npm test", ranSeconds: Leads + 0.01));
        Assert.Equal(ShellTitle.CommandLeadsAfter - TimeSpan.FromMilliseconds(50), ShellTitle.UntilLeads(Now.AddMilliseconds(-50), Now));
        Assert.Equal(TimeSpan.Zero, ShellTitle.UntilLeads(Now.AddSeconds(-3), Now));
        Assert.Null(ShellTitle.UntilLeads(null, Now));
    }

    [Fact]
    public void HeaderLetsAProgramsOwnTitleLead()
    {
        Assert.Equal(new HeaderTitle("vim: notes.md", @"~\dev", DetailIsFolder: true),
            Header(false, @"C:\Users\JDoe\dev", "vim notes.md", ranSeconds: 0.01, program: "vim: notes.md", programSinceCommand: true));
        // A title the shell set before the command doesn't count. With program-titles off, no program names it.
        Assert.Equal(new HeaderTitle("vim notes.md", null), Header(false, null, "vim notes.md", program: "jdoe@fedora:~"));
        Assert.Equal(new HeaderTitle("vim notes.md", null),
            Header(false, null, "vim notes.md", program: "vim: x", programSinceCommand: true, programTitles: false));
    }

    [Fact]
    public void HeaderFallsBackToTheProgramsTitleAndTheProfile()
    {
        // No marks (cmd without Clink): the program's title, then the profile.
        Assert.Equal(new HeaderTitle(@"C:\WINDOWS\SYSTEM32\cmd.exe", "PowerShell"), Header(null, @"C:\x", program: @"C:\WINDOWS\SYSTEM32\cmd.exe"));
        Assert.Equal(new HeaderTitle("PowerShell", null), Header(null)); // nothing at all: the profile once
        Assert.Equal(new HeaderTitle("pwsh", "PowerShell"), Header(true, program: "pwsh")); // no folder reported yet
        Assert.Equal(new HeaderTitle("PowerShell", null), Header(false, command: null)); // a command with no text
    }

    [Fact]
    public void HeaderSaysTheFolderOnce()
    {
        // A program's title that names the folder already, as written or in full: no quieter folder after it.
        Assert.Equal(new HeaderTitle(@"config.toml ~\dev\ExampleLongName\examplelongname.org flow", null),
            Header(false, @"C:\Users\JDoe\dev\ExampleLongName\examplelongname.org", "flow config.toml",
                program: @"config.toml ~\dev\ExampleLongName\examplelongname.org flow", programSinceCommand: true));
        Assert.Equal(new HeaderTitle(@"vim C:\Users\JDoe\dev\zinc\notes.md", null),
            Header(false, @"C:\Users\JDoe\dev\zinc", "vim notes.md", program: @"vim C:\Users\JDoe\dev\zinc\notes.md", programSinceCommand: true));
        // Only the whole folder counts: its last name alone isn't enough.
        Assert.Equal(new HeaderTitle("zinc: build", @"~\dev\zinc", DetailIsFolder: true),
            Header(false, @"C:\Users\JDoe\dev\zinc", "make", program: "zinc: build", programSinceCommand: true));
        // The profile likewise.
        Assert.Equal(new HeaderTitle("Windows PowerShell", null), Header(null, program: "Windows PowerShell"));
    }

    [Theory]
    [InlineData(true, true, true)] // at the prompt, a folder reported: the label is the folder
    [InlineData(true, false, false)] // a command runs (for longer than CommandLeadsAfter)
    [InlineData(true, null, false)] // no marks: the program's title
    [InlineData(false, true, false)] // shell-titles off
    public void TabLabelsKnowWhenTheyAreAFolder(bool shellTitles, bool? atPrompt, bool folder)
    {
        var started = atPrompt == false ? Now.AddSeconds(-5) : (DateTime?)null;
        Assert.Equal(folder, ShellTitle.ChoosesFolder(shellTitles, true, atPrompt, @"C:\Users\JDoe\dev", "make", started, Now, "pwsh", null));
        Assert.False(ShellTitle.ChoosesFolder(shellTitles, true, atPrompt, null, "make", started, Now, "pwsh", null));
        if (folder)
        {
            Assert.Equal(@"~\dev", Title(atPrompt, @"C:\Users\JDoe\dev", shellTitles: shellTitles));
        }
    }

    [Fact]
    public void FoldersShortenFromTheirStart()
    {
        Assert.Equal([@"…\ExampleLongName\examplelongname.org", @"…\examplelongname.org"],
            ShellTitle.FolderShortenings(@"~\dev\ExampleLongName\examplelongname.org"));
        Assert.Equal(["…/x"], ShellTitle.FolderShortenings("/home/x"));
        Assert.Equal([@"…\share\x", @"…\x"], ShellTitle.FolderShortenings(@"\\server\share\x"));
        Assert.Equal([@"…\x"], ShellTitle.FolderShortenings(@"C:\x\"));
        foreach (var root in new[] { "~", @"C:\", "/" })
        {
            Assert.Empty(ShellTitle.FolderShortenings(root));
        }
    }

    [Fact]
    public void AFolderDropsOnlyWhatDoesntFit()
    {
        static double Chars(string text) => text.Length; // a character a pixel
        const string folder = @"~\dev\ExampleLongName\examplelongname.org";
        const string lastTwo = @"…\ExampleLongName\examplelongname.org", lastOne = @"…\examplelongname.org";
        Assert.Equal(folder, ShellTitle.FitFolder(folder, folder.Length, Chars));
        Assert.Equal(lastTwo, ShellTitle.FitFolder(folder, lastTwo.Length, Chars));
        Assert.Equal(lastOne, ShellTitle.FitFolder(folder, lastTwo.Length - 1, Chars));
        Assert.Equal(lastOne, ShellTitle.FitFolder(folder, 5, Chars)); // then trimmed at its end
        Assert.Equal("~", ShellTitle.FitFolder("~", 0, Chars));
    }

    [Fact]
    public void ATitleSetAgainIsTakenAgain()
    {
        // The pane counts a title as the running command's own only when it takes one during that command, so the
        // second command that sets the same title has to get it back too.
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        session.WriteToScreen("\e]0;Typography Ågj\a");
        Assert.Equal("Typography Ågj", session.TakeTitle());
        session.WriteToScreen("\e]0;Typography Ågj\a");
        Assert.Equal("Typography Ågj", session.TakeTitle());
        session.WriteToScreen("\e]2;other\a");
        Assert.Equal("other", session.TakeTitle());
    }
}
