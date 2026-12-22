using Zinc.Terminal;

namespace Zinc.Tests;

public class WorkspaceFolderTests
{
    private const string Fedora = "wsl.exe --distribution-id {abc}";
    private const string Pwsh = "pwsh.exe";
    private const string GitBash = "\"C:\\Program Files\\Git\\bin\\bash.exe\" --login -i";

    [Theory]
    [InlineData("/home/jdoe/src/ghostty", "ghostty")]
    [InlineData(@"C:\Users\JDoe\dev\zinc\", "zinc")]
    [InlineData("~", "~")]
    [InlineData(@"C:\", @"C:")]
    public void ItsNameIsTheLastFolder(string path, string name) =>
        Assert.Equal(name, new WorkspaceFolder(path).Name);

    [Fact]
    public void ADistrosFolderOpensThereInWslAndThroughItsShareElsewhere()
    {
        var folder = new WorkspaceFolder("/home/jdoe/src", "Fedora");
        Assert.Equal(("wsl.exe --cd \"/home/jdoe/src\" --distribution-id {abc}", (string?)null), folder.LaunchFor(Fedora, "Fedora"));
        Assert.Equal((Pwsh, @"\\wsl.localhost\Fedora\home\jdoe\src"), folder.LaunchFor(Pwsh, null));
        Assert.Null(folder.LaunchFor("wsl.exe -d Ubuntu", "Ubuntu")); // another distro's: its usual folder
        Assert.Null(folder.LaunchFor("cmd.exe", null)); // cmd can't start in a share
    }

    [Fact]
    public void ADistrosViewOfAWindowsDriveIsThatWindowsFolderElsewhere()
    {
        var folder = new WorkspaceFolder("/mnt/c/Users/JDoe/dev", "Ubuntu");
        Assert.Equal(("cmd.exe", @"C:\Users\JDoe\dev"), folder.LaunchFor("cmd.exe", null));
        Assert.Equal((Pwsh, @"C:\Users\JDoe\dev"), folder.LaunchFor(Pwsh, null));
        Assert.Equal((GitBash, @"C:\"), new WorkspaceFolder("/mnt/c", "Ubuntu").LaunchFor(GitBash, null));
        // Another distro gets the Windows folder, which wsl.exe translates with that distro's own mount settings.
        Assert.Equal(("wsl.exe --cd \"C:\\Users\\JDoe\\dev\" --distribution-id {abc}", @"C:\Users\JDoe\dev"), folder.LaunchFor(Fedora, "Fedora"));
        // The distro's own shells keep its path (a custom mount root would make /mnt/c an ordinary folder).
        Assert.Equal(("wsl.exe --cd \"/mnt/c/Users/JDoe/dev\" -d Ubuntu", (string?)null), folder.LaunchFor("wsl.exe -d Ubuntu", "Ubuntu"));
    }

    [Fact]
    public void ADistrosDrivesAreWhereItMountsThem()
    {
        // With drives at the root, /c/dev is the Windows folder, and /mnt/c/dev is a folder of the distro's own.
        Assert.Equal((Pwsh, @"C:\dev"), new WorkspaceFolder("/c/dev", "Ubuntu").LaunchFor(Pwsh, null, "/"));
        Assert.Equal((Pwsh, @"\\wsl.localhost\Ubuntu\mnt\c\dev"), new WorkspaceFolder("/mnt/c/dev", "Ubuntu").LaunchFor(Pwsh, null, "/"));
        // A distro that mounts no drives has only folders of its own.
        Assert.Equal((Pwsh, @"\\wsl.localhost\Ubuntu\mnt\c\dev"), new WorkspaceFolder("/mnt/c/dev", "Ubuntu").LaunchFor(Pwsh, null, null));
        // Another distro gets the Windows folder too, for wsl.exe to translate.
        Assert.Equal(("wsl.exe --cd \"C:\\dev\" --distribution-id {abc}", @"C:\dev"), new WorkspaceFolder("/c/dev", "Ubuntu").LaunchFor(Fedora, "Fedora", "/"));
    }

    [Fact]
    public void AWindowsFolderOpensEverywhere()
    {
        var folder = new WorkspaceFolder(@"C:\Users\JDoe\dev");
        Assert.Equal((Pwsh, @"C:\Users\JDoe\dev"), folder.LaunchFor(Pwsh, null));
        Assert.Equal((GitBash, @"C:\Users\JDoe\dev"), folder.LaunchFor(GitBash, null));
        Assert.Equal(("wsl.exe --cd \"C:\\Users\\JDoe\\dev\" --distribution-id {abc}", @"C:\Users\JDoe\dev"), folder.LaunchFor(Fedora, "Fedora"));
    }

    [Fact]
    public void MsysPathsAndHomeResolveForWindowsShells()
    {
        Assert.Equal((GitBash, @"C:\src"), new WorkspaceFolder("/c/src").LaunchFor(GitBash, null));
        Assert.NotNull(new WorkspaceFolder("~").LaunchFor(Pwsh, null)?.WorkingDirectory);
        Assert.Null(new WorkspaceFolder("~", "Fedora").LaunchFor(Pwsh, null)); // WSL's home isn't known from Windows
    }

    [Theory]
    [InlineData(@"\\wsl.localhost\Fedora\home\jdoe", "Fedora", "/home/jdoe", "Fedora")]
    [InlineData(@"\\wsl$\fedora\etc", "Fedora", "/etc", "Fedora")]
    [InlineData(@"\\wsl.localhost\Fedora", "Fedora", "/", "Fedora")]
    [InlineData(@"\\wsl.localhost\Ubuntu\home", "Fedora", @"\\wsl.localhost\Ubuntu\home", null)] // another distro's: a Windows path
    [InlineData(@"\\wsl.localhost\FedoraX\home", "Fedora", @"\\wsl.localhost\FedoraX\home", null)]
    [InlineData(@"C:\dev", "Fedora", @"C:\dev", null)]
    [InlineData(@"C:\dev", null, @"C:\dev", null)]
    public void AFolderChosenInWindowsIsTheDistrosOwnOnItsShare(string chosen, string? distro, string path, string? owner)
    {
        var folder = WorkspaceFolder.FromWindows(chosen, distro);
        Assert.Equal((path, owner), (folder.Path, folder.WslDistro));
    }

    [Fact]
    public void RecentFoldersOfferWhatAProfileCanReach()
    {
        var now = DateTimeOffset.UtcNow;
        var recent = new RecentFolders();
        recent.Note(new RecentFolder("/home/jdoe/a", "wsl:Fedora", "Fedora", now));
        recent.Note(new RecentFolder(@"C:\dev", "pwsh", null, now));
        recent.Note(new RecentFolder("/home/u/b", "wsl:Ubuntu", "Ubuntu", now));
        recent.Note(new RecentFolder("/home/jdoe/a", "wsl:Fedora", "Fedora", now.AddMinutes(1))); // again: moves to the top

        Assert.Equal(["/home/jdoe/a", @"C:\dev"], recent.For("wsl:Fedora", "Fedora").Select(f => f.Path));
        Assert.Equal([@"C:\dev"], recent.For("pwsh", null).Select(f => f.Path));
        Assert.Equal(3, recent.All.Count);
        Assert.Equal("/home/jdoe/a", recent.All[0].Path);
    }
}
