namespace Zinc.Tests;

public sealed class ClosePromptTests
{
    [Fact]
    public void IdleTabsOnlyAskForBulkInteractiveCloses()
    {
        Assert.Null(ClosePrompt.ForTabs("tab", 1, []));
        Assert.Null(ClosePrompt.ForTabs("pane", 2, [], severalTabs: false));
        Assert.Equal("Close this pane and its 2 tabs?", ClosePrompt.ForTabs("pane", 2, [])?.Title);
        Assert.Equal("Close 2 workspaces and their 5 tabs?", ClosePrompt.ForTabs("workspaces", 5, [], workspaces: 2)?.Title);
    }

    [Fact]
    public void UnnamedCommandStillTriggersScriptedCloseWarning()
    {
        var prompt = ClosePrompt.ForTabs("window", 3, [null], severalTabs: false);
        Assert.NotNull(prompt);
        Assert.Equal("Close this window and its 3 tabs?", prompt.Title);
        Assert.Equal("Closing the window will stop this command.", prompt.Message);
    }

    [Fact]
    public void QuitIncludesQuickTerminalEvenWithoutOrdinaryWindows()
    {
        Assert.Null(ClosePrompt.ForQuit([], [], false, false));
        var prompt = ClosePrompt.ForQuit([], ["build"], false, false);
        Assert.NotNull(prompt);
        Assert.Equal(1, prompt.QuickCount);
        Assert.Equal("build", Assert.Single(prompt.Commands));
        Assert.Equal("Quit Zinc?", prompt.Title);
    }

    [Fact]
    public void RestartGroupsQuickCommandsLastAndCountsBothGroups()
    {
        var prompt = ClosePrompt.ForQuit(["watch"], ["build", null], false, true);
        Assert.NotNull(prompt);
        Assert.Equal("Restart Zinc", prompt.Button);
        Assert.Equal("Restarting will stop these 3 commands.", prompt.Message);
        Assert.Equal(2, prompt.QuickCount);
        Assert.Equal(["watch", "build", null], prompt.Commands);
    }

    [Fact]
    public void FreshQuitExplainsNextStart()
    {
        var prompt = ClosePrompt.ForQuit(["watch"], [], true, false);
        Assert.NotNull(prompt);
        Assert.Equal("Quit without saving", prompt.Button);
        Assert.Contains("new window", prompt.Message);
    }
}
