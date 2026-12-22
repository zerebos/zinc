using Zinc.Panes;
using Zinc.Session;
using Zinc.Terminal;

namespace Zinc.Tests;

public class SessionStateTests
{
    private sealed record T(string Name);

    private static TabState Saved(T t) => new("Default", t.Name, null, null);

    [Fact]
    public void RecentCommandIdsRoundTripAndOldTitlesDoNotReplaceThem()
    {
        var state = new SessionState(SessionState.CurrentVersion, [], ["split down", "new-tab wsl:Fedora", "welcome"]);
        var json = SessionStore.Serialize(state);
        Assert.Equal(state.RecentCommandIds, SessionStore.Deserialize(json)!.RecentCommandIds);

        var old = SessionStore.Deserialize("""
            {"version":1,"windows":[{"width":800,"height":600,"workspaces":[]}],"recentCommands":["Split down","Welcome"],"recentProfiles":["cmd"]}
            """);
        Assert.NotNull(old);
        Assert.Null(old.RecentCommandIds);
        Assert.Equal(800, Assert.Single(old.Windows).Width);
        Assert.Equal("cmd", Assert.Single(old.RecentProfiles!));
    }

    [Fact]
    public void LayoutRoundTripsWithRatiosTabsAndFocus()
    {
        // [a b*] | ([c] over [d]), b shown in the first pane, d's pane focused, dividers moved.
        T a = new("a"), b = new("b"), c = new("c"), d = new("d");
        var ws = new Workspace<T>(a);
        ws.ActiveGroup.Add(b);
        var right = ws.Split(ws.ActiveGroup, PaneDirection.Right, c);
        ws.Split(right, PaneDirection.Down, d);
        ws.Resize(ws.GroupOf(a)!, PaneDirection.Right, 0.1);

        var saved = SessionLayout.Capture(ws, Saved);
        var restored = SessionLayout.Restore(saved, s => new T(s.Command))!;

        Assert.Equal(["a", "b", "c", "d"], restored.Tabs.Select(t => t.Name));
        Assert.Equal("d", restored.Active.Name);
        Assert.Equal("b", restored.GroupOf(restored.Tabs.First())!.Active.Name);
        Assert.Equal(ws.Layout.Layout().Values.OrderBy(r => r.X).ThenBy(r => r.Y),
            restored.Layout.Layout().Values.OrderBy(r => r.X).ThenBy(r => r.Y));
    }

    [Fact]
    public void TabsThatCantOpenAreLeftOutAndEmptyPanesClose()
    {
        T a = new("a"), b = new("b"), c = new("c");
        var ws = new Workspace<T>(a);
        ws.Split(ws.ActiveGroup, PaneDirection.Right, b);
        ws.ActiveGroup.Add(c);
        var saved = SessionLayout.Capture(ws, Saved);

        // b and c's pane can't reopen at all, so a is all that's left, alone.
        var restored = SessionLayout.Restore(saved, s => s.Command == "a" ? new T("a") : null)!;
        Assert.Equal(["a"], restored.Tabs.Select(t => t.Name));
        Assert.Equal(1, restored.Layout.Count);

        Assert.Null(SessionLayout.Restore(saved, _ => (T?)null));
    }

    [Fact]
    public void ShownTabFallsBackWhenItCantOpen()
    {
        T a = new("a"), b = new("b");
        var ws = new Workspace<T>(a);
        ws.ActiveGroup.Add(b); // b shown
        var restored = SessionLayout.Restore(SessionLayout.Capture(ws, Saved), s => s.Command == "a" ? new T("a") : null)!;
        Assert.Equal("a", restored.Active.Name);
    }

    [Fact]
    public void JsonRoundTrips()
    {
        var ws = new Workspace<T>(new T("a"));
        ws.Split(ws.ActiveGroup, PaneDirection.Down, new T("b"));
        var state = new SessionState(SessionState.CurrentVersion,
        [
            new WindowState(10, 20, 1100, 700, Maximized: false, Selected: 0,
                [new WorkspaceState("Build", "#FF8800", SessionLayout.Capture(ws, t => new TabState("WSL", $"wsl.exe --cd \"/home/jdoe/café\" {t.Name}", @"C:\x", "/home/jdoe/café")))]),
        ]);

        var json = SessionStore.Serialize(state);
        Assert.Contains("\"orientation\": \"Vertical\"", json);
        Assert.Contains("--cd \\\"/home/jdoe/café\\\"", json); // readable: no " / é escapes
        var back = SessionStore.Deserialize(json)!;
        Assert.Equal(json, SessionStore.Serialize(back));
        Assert.Equal("/home/jdoe/café", back.Windows[0].Workspaces[0].Layout.First!.Pane!.Tabs[0].Directory);
    }

    [Fact]
    public void WindowModesRoundTripAndOlderSessionsStillLoad()
    {
        var chrome = new WindowChrome(SidebarMode.AutoHide, TitleBarMode.AutoHide, SidebarMode.Full, TitleBarMode.Show,
            FocusSidebar: SidebarMode.Rail, FocusTitleBar: TitleBarMode.Show);
        var state = new SessionState(SessionState.CurrentVersion,
            [new WindowState(0, 0, 800, 600, false, 0, [], chrome)]);
        var json = SessionStore.Serialize(state);
        Assert.Contains("\"sidebar\": \"AutoHide\"", json);
        Assert.Equal(chrome, SessionStore.Deserialize(json)!.Windows[0].Chrome);

        // A session saved before the modes existed has no chrome, so the config's modes apply.
        var old = SessionStore.Deserialize("""
            {"version": 1, "windows": [{"x": 0, "y": 0, "width": 800, "height": 600, "maximized": false, "selected": 0, "workspaces": []}]}
            """);
        Assert.NotNull(old);
        Assert.Null(old.Windows[0].Chrome);
    }

    [Fact]
    public void SavedModesGiveWayToAnEditedConfig()
    {
        var saved = new WindowChrome(SidebarMode.Rail, TitleBarMode.Show, SidebarMode.Full, TitleBarMode.Show);
        Assert.True(saved.Applies(SidebarMode.Full, TitleBarMode.Show));
        Assert.False(saved.Applies(SidebarMode.AutoHide, TitleBarMode.Show));
        Assert.False(saved.Applies(SidebarMode.Full, TitleBarMode.AutoHide));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"version\": 99, \"windows\": []}")] // from a newer Zinc
    [InlineData("{\"version\": 1}")]
    public void UnreadableSessionsAreIgnored(string json) => Assert.Null(SessionStore.Deserialize(json));

    [Fact]
    public void TestRunsNeverTouchTheRealSession()
    {
        Assert.Null(SessionStore.DefaultPath(n => n == "ZINC_CONFIG" ? @"C:\tmp\config" : null));
        Assert.Equal(@"C:\tmp\s.json", SessionStore.DefaultPath(n => n switch
        {
            "ZINC_CONFIG" => @"C:\tmp\config",
            "ZINC_SESSION" => @"C:\tmp\s.json",
            _ => null,
        }));
        Assert.EndsWith(@"Zinc\session.json", SessionStore.DefaultPath(_ => null));
    }

    [Theory]
    [InlineData("wsl.exe", "/home/jdoe", "wsl.exe --cd \"/home/jdoe\"", null)]
    [InlineData(@"C:\WINDOWS\system32\wsl.exe --distribution-id {1} --cd ~", "/srv/app",
        "C:\\WINDOWS\\system32\\wsl.exe --cd \"/srv/app\" --distribution-id {1}", null)]
    [InlineData("\"C:\\Program Files\\PowerShell\\7\\pwsh.exe\" -NoLogo", @"C:\src", "\"C:\\Program Files\\PowerShell\\7\\pwsh.exe\" -NoLogo", @"C:\src")]
    [InlineData(@"C:\Program Files\Git\bin\bash.exe", "/c/Users/JDoe", @"C:\Program Files\Git\bin\bash.exe", @"C:\Users\JDoe")]
    [InlineData("bash.exe", "/d", "bash.exe", @"D:\")]
    // wsl.exe translates a folder on a Windows drive. The folder is also the working directory, so callers check that it exists.
    [InlineData("wsl.exe -d Fedora --cd ~", @"C:\Users", "wsl.exe --cd \"C:\\Users\" -d Fedora", @"C:\Users")]
    [InlineData("wsl.exe", @"D:\", "wsl.exe --cd \"D:\\\"", @"D:\")]
    public void LaunchesInTheReportedDirectory(string command, string dir, string expectedCommand, string? expectedCwd) =>
        Assert.Equal((expectedCommand, expectedCwd), ShellDirectory.LaunchIn(command, dir));

    [Theory]
    [InlineData("wsl.exe", @"\\server\share")]     // WSL can't start in a share, so the tab starts where it usually does
    [InlineData("wsl.exe", "C:")]                   // not a full path
    [InlineData("pwsh.exe", "/home/jdoe")]          // a POSIX path means nothing to pwsh
    public void UnusableDirectoriesFallBack(string command, string dir) => Assert.Null(ShellDirectory.LaunchIn(command, dir));
}
