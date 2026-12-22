using Zinc.Terminal;

namespace Zinc.Tests;

public class RunningProgramTitleTests
{
    private static readonly DateTime Start = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Wait = ShellTitle.CommandLeadsAfter;

    [Fact]
    public void ATitleLeadsOnceItHasLasted()
    {
        var titles = new RunningProgramTitle();
        Assert.Null(titles.Leading(Start));
        Assert.Null(titles.UntilNewestLeads(Start));

        titles.Set("vim: notes.md", Start);
        Assert.Null(titles.Leading(Start + Wait - TimeSpan.FromMilliseconds(1)));
        Assert.Equal(Wait - TimeSpan.FromMilliseconds(100), titles.UntilNewestLeads(Start + TimeSpan.FromMilliseconds(100)));
        Assert.Equal("vim: notes.md", titles.Leading(Start + Wait));
        Assert.Null(titles.UntilNewestLeads(Start + Wait));
    }

    [Fact]
    public void ATitleSetJustBeforeThePromptNeverLeads()
    {
        // pwsh sets the console's title again when a native program exits, about 60 ms before its prompt mark, which
        // clears the titles.
        var titles = new RunningProgramTitle();
        var exited = Start + TimeSpan.FromSeconds(2);
        titles.Set(@"C:\Program Files\PowerShell\7\pwsh.exe", exited);
        Assert.Null(titles.Leading(exited + TimeSpan.FromMilliseconds(60)));
        titles.Clear();
        Assert.Null(titles.Leading(exited + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void TheTitleThatLedStaysWhileANewerOneWaits()
    {
        // When vim sets a new title for another file, its old title stays until the new one has lasted long enough, so
        // the command's text doesn't show in between.
        var titles = new RunningProgramTitle();
        titles.Set("vim: a.md", Start);
        var switched = Start + TimeSpan.FromSeconds(5);
        titles.Set("vim: b.md", switched);
        Assert.Equal("vim: a.md", titles.Leading(switched + TimeSpan.FromMilliseconds(10)));
        Assert.Equal("vim: b.md", titles.Leading(switched + Wait));

        // When pwsh sets its title after a program that set its own, the program's title stays until the prompt clears both.
        var exited = Start + TimeSpan.FromSeconds(9);
        titles.Set(@"C:\Program Files\PowerShell\7\pwsh.exe", exited);
        Assert.Equal("vim: b.md", titles.Leading(exited + TimeSpan.FromMilliseconds(60)));
    }

    [Fact]
    public void TitlesThatNeverLastLeaveNothing()
    {
        // A title that changes faster than the wait (a counter) never leads, so the command's text shows instead.
        var titles = new RunningProgramTitle();
        for (var i = 0; i < 10; i++)
        {
            titles.Set($"step {i}", Start + TimeSpan.FromMilliseconds(100 * i));
        }

        Assert.Null(titles.Leading(Start + TimeSpan.FromMilliseconds(950)));
    }

    [Fact]
    public void SettingTheSameTitleAgainKeepsItsWait()
    {
        var titles = new RunningProgramTitle();
        titles.Set("htop", Start);
        titles.Set("htop", Start + Wait - TimeSpan.FromMilliseconds(10));
        Assert.Equal("htop", titles.Leading(Start + Wait));
    }
}
