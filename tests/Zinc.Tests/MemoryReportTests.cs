using System.Diagnostics;
using Zinc.Pty;

namespace Zinc.Tests;

public class MemoryReportTests
{
    private const long Mb = 1048576;

    private static ProcessReading Leaf(string name, long megabytes) => new(name, megabytes * Mb, []);

    /// <summary>Two panes, Git Bash and WSL, whose shells each start through a launcher, read with Settings open.</summary>
    private static MemoryReport TwoPanes() => new(
        PrivateBytes: 202 * Mb,
        WorkingSetBytes: 263 * Mb,
        ManagedHeapBytes: 7 * Mb,
        ManagedCommittedBytes: 11 * Mb,
        RunningFor: TimeSpan.FromSeconds(35),
        Windows:
        [
            new WindowReading(WindowKind.Main, 1100, 700, 1.25, Panes: 2),
            new WindowReading(WindowKind.Settings, 1040, 780, 1.25, Panes: 0),
        ],
        Children:
        [
            Leaf("OpenConsole.exe", 3),
            new ProcessReading("bash.exe", 3 * Mb, [Leaf("bash.exe", 10)]),
            Leaf("OpenConsole.exe", 3),
            new ProcessReading("wsl.exe", 3 * Mb,
                [new ProcessReading("wsl.exe", 4 * Mb, [new ProcessReading("wslhost.exe", 4 * Mb, [Leaf("conhost.exe", 2)])])]),
        ],
        Adapter: new GraphicsAdapter("NVIDIA GeForce RTX 5090", 32L * 1024 * Mb, SharesSystemMemory: false, 61 * Mb, 9 * Mb),
        PrivateBytesBeforeSettings: 170 * Mb);

    [Fact]
    public void TextNamesEverythingAReaderNeeds()
    {
        string[] expected =
        [
            "Zinc memory: private 202 MB, working set 263 MB",
            "Before Settings opened: private 170 MB",
            ".NET heap 7 MB (committed 11 MB)",
            "Running for 35 seconds",
            "Display adapter: NVIDIA GeForce RTX 5090 (32 GB dedicated)",
            "Graphics memory: 61 MB dedicated, 9 MB shared",
            "Window 1: 1100 x 700 pixels at 125%, 2 panes",
            "Settings window: 1040 x 780 pixels at 125%",
            "Programs Zinc started: 32 MB in 8 processes",
            "  OpenConsole.exe: 3 MB",
            "  bash.exe: 3 MB",
            "    bash.exe: 10 MB",
            "  OpenConsole.exe: 3 MB",
            "  wsl.exe: 3 MB",
            "    wsl.exe: 4 MB",
            "      wslhost.exe: 4 MB",
            "        conhost.exe: 2 MB",
        ];
        Assert.Equal(expected, TwoPanes().Text().Split(Environment.NewLine));
    }

    [Fact]
    public void SummarySaysWhatZincUsedBeforeSettingsOpened()
    {
        Assert.Equal(
            "Zinc uses 202 MB, including 7 MB for .NET, across 2 panes in 1 window. " + Explanation +
            " Before Settings opened, Zinc used 170 MB. Programs Zinc started use 32 MB in 8 processes.",
            TwoPanes().Summary);
    }

    [Fact]
    public void SummaryWithOnlySettingsOpenSaysNoWindowsAreOpen()
    {
        var report = TwoPanes() with { Windows = [new WindowReading(WindowKind.Settings, 1000, 800, 1, Panes: 0)] };
        Assert.StartsWith("Zinc uses 202 MB, including 7 MB for .NET, with no windows open. " + Explanation, report.Summary);
    }

    private const string Explanation =
        "Most of Zinc's memory goes to Windows' UI framework, the graphics driver, and your terminals' screens and scrollback.";

    [Fact]
    public void AReadingOutsideSettingsLeavesTheEarlierFigureOut()
    {
        var report = TwoPanes() with
        {
            PrivateBytesBeforeSettings = null,
            Adapter = null,
            Children = [],
            Windows = [new WindowReading(WindowKind.Main, 1100, 700, 1, Panes: 1)],
        };
        Assert.Equal("Zinc uses 202 MB, including 7 MB for .NET, across 1 pane in 1 window. " + Explanation + " Zinc hasn't started any programs.", report.Summary);
        string[] expected =
        [
            "Zinc memory: private 202 MB, working set 263 MB",
            ".NET heap 7 MB (committed 11 MB)",
            "Running for 35 seconds",
            "Window 1: 1100 x 700 pixels at 100%, 1 pane",
            "Programs Zinc started: none",
        ];
        Assert.Equal(expected, report.Text().Split(Environment.NewLine));
    }

    [Fact]
    public void WindowsAreNumberedFromOneAndAHiddenOneSaysSo()
    {
        var report = TwoPanes() with
        {
            Windows =
            [
                new WindowReading(WindowKind.Main, 1100, 700, 1.25, Panes: 2),
                new WindowReading(WindowKind.Main, 3840, 2160, 1.5, Panes: 1),
                new WindowReading(WindowKind.Quick, 1920, 500, 1, Panes: 1, IsVisible: false),
            ],
        };
        var text = report.Text();
        Assert.Contains("Window 1: 1100 x 700 pixels at 125%, 2 panes" + Environment.NewLine, text);
        Assert.Contains("Window 2: 3840 x 2160 pixels at 150%, 1 pane" + Environment.NewLine, text);
        Assert.Contains("Quick terminal: 1920 x 500 pixels at 100%, 1 pane, hidden" + Environment.NewLine, text);
        Assert.Contains("across 4 panes in 3 windows", report.Summary);
    }

    [Fact]
    public void AnAdapterThatSharesSystemMemoryHasOnlySharedMemoryInUse()
    {
        var report = TwoPanes() with { Adapter = new GraphicsAdapter("Qualcomm Adreno X1-85", 0, SharesSystemMemory: true, 300 * Mb, 0) };
        var text = report.Text();
        Assert.Contains("Display adapter: Qualcomm Adreno X1-85 (0 MB dedicated)" + Environment.NewLine, text);
        Assert.Contains("Graphics memory: 300 MB shared" + Environment.NewLine, text);

        var unknown = TwoPanes() with { Adapter = new GraphicsAdapter("Old adapter", 512 * Mb, SharesSystemMemory: false) };
        Assert.Contains("Display adapter: Old adapter (512 MB dedicated)", unknown.Text());
        Assert.DoesNotContain("Graphics memory", unknown.Text());

        var fractional = TwoPanes() with { Adapter = new GraphicsAdapter("Adapter", 1536 * Mb, SharesSystemMemory: false) };
        Assert.Contains("(1.5 GB dedicated)", fractional.Text());
    }

    [Theory]
    [InlineData(0, "0 seconds")]
    [InlineData(1, "1 second")]
    [InlineData(59, "59 seconds")]
    [InlineData(60, "1 minute")]
    [InlineData(59 * 60 + 59, "59 minutes")]
    [InlineData(3600, "1 hour")]
    [InlineData(3 * 3600 + 12 * 60, "3 hours and 12 minutes")]
    [InlineData(24 * 3600, "1 day")]
    [InlineData(2 * 24 * 3600 + 3600, "2 days and 1 hour")]
    public void DurationUsesItsTwoLargestUnits(int seconds, string expected) =>
        Assert.Equal(expected, MemoryReport.Duration(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void TheTreePutsEachProcessUnderItsParent()
    {
        (int, int, string)[] processes =
        [
            (10, 1, "zinc.exe"), (11, 10, "OpenConsole.exe"), (12, 10, "bash.exe"), (13, 12, "bash.exe"), (14, 13, "git.exe"),
            (15, 10, "OpenConsole.exe"), (16, 10, "pwsh.exe"),
            (20, 1, "explorer.exe"), (21, 20, "other.exe"), (30, 30, "loop.exe"),
        ];
        var tree = ProcessTree.Under(10, processes);
        Assert.Equal(["OpenConsole.exe", "bash.exe", "OpenConsole.exe", "pwsh.exe"], tree.Select(p => p.Name)); // in the list's order
        var launcher = tree[1];
        Assert.Equal(12, launcher.Id);
        var shell = Assert.Single(launcher.Children);
        Assert.Equal((13, "bash.exe"), (shell.Id, shell.Name));
        Assert.Equal("git.exe", Assert.Single(shell.Children).Name);
        Assert.Empty(tree[0].Children);
        Assert.Empty(ProcessTree.Under(99, processes));
    }

    [Fact]
    public void ACycleOfReusedIdsEnds()
    {
        // 31's parent is 13, and a second 13 names 31 as its parent, which happens when Windows reuses an id.
        (int, int, string)[] processes = [(11, 10, "a.exe"), (13, 11, "b.exe"), (31, 13, "c.exe"), (13, 31, "reused.exe"), (10, 31, "root-again.exe")];
        var a = Assert.Single(ProcessTree.Under(10, processes));
        var b = Assert.Single(a.Children);
        var c = Assert.Single(b.Children);
        Assert.Equal(["a.exe", "b.exe", "c.exe"], [a.Name, b.Name, c.Name]);
        Assert.Empty(c.Children);
    }

    [Fact]
    public void AProcessThatIsGoneLeavesItsChildrenInItsPlace()
    {
        ProcessNode[] tree =
        [
            new(11, "OpenConsole.exe", []),
            new(12, "launcher.exe", [new(13, "shell.exe", [new(14, "git.exe", [])])]),
        ];
        var read = MemoryReport.Read(tree, id => id == 12 ? null : id * Mb);
        Assert.Equal(["OpenConsole.exe", "shell.exe"], read.Select(p => p.Name));
        Assert.Equal(13 * Mb, read[1].PrivateBytes);
        Assert.Equal("git.exe", Assert.Single(read[1].Children).Name);
        Assert.Equal(2, read[1].Count);
        Assert.Equal(27 * Mb, read[1].TotalBytes);
    }

    [Fact]
    public void FindsARealChild()
    {
        using var child = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c ping -n 5 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            var started = Assert.Single(ProcessTree.Under(Environment.ProcessId), p => p.Id == child.Id);
            Assert.Equal("cmd.exe", started.Name, ignoreCase: true);

            var report = MemoryReport.Measure([new WindowReading(WindowKind.Main, 800, 600, 1, Panes: 2)]);
            Assert.True(report.PrivateBytes > 0);
            Assert.True(report.RunningFor > TimeSpan.Zero);
            // Other tests start programs too, so the cmd.exe this test started may not be the only one.
            Assert.Contains(report.Children, c => c.Name.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase) && c.PrivateBytes > 0);
            Assert.Contains("2 panes in 1 window", report.Summary);
            Assert.Contains(".NET heap", report.Text());
            Assert.Contains("  cmd.exe: ", report.Text());
        }
        finally
        {
            child.Kill(entireProcessTree: true);
        }
    }
}
