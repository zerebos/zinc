using System.Runtime.CompilerServices;
using Zinc.Pty;

namespace Zinc.Tests;

public class MemoryTimelineTests
{
    private const long Mb = 1048576;

    private static readonly DateTime Start = new(2026, 12, 11, 9, 0, 0);

    private static readonly GraphicsAdapter Nvidia = new("NVIDIA GeForce RTX 5090", 32L * 1024 * Mb, SharesSystemMemory: false, 76 * Mb, 7 * Mb);

    private static MemorySample Sample(long privateMb) => new(privateMb * Mb, (privateMb + 50) * Mb, 6 * Mb, Threads: 196, Handles: 1840);

    private static readonly MemoryEvent[] WindowOpened = [new("window", "opened")];

    [Fact]
    public void LineSaysWhatHappenedAndWhatZincUses()
    {
        var line = new MemoryTimeline().Line([new("Zinc", "started"), new("window", "opened"), new("pane", "opened")],
            Sample(165), new MemoryCounts(Panes: 1, Windows: 1), Nvidia, Start);
        Assert.Equal("memory: Zinc started, window opened, pane opened: private 165 MB, working set 215 MB, .NET 6 MB, " +
            "graphics 76 MB dedicated and 7 MB shared, 1 pane in 1 window, 196 threads, 1,840 handles", line);
    }

    [Fact]
    public void LineSaysHowFarPrivateMemoryMovedSinceTheLastLine()
    {
        var timeline = new MemoryTimeline();
        timeline.Line(WindowOpened, Sample(165), new MemoryCounts(1, 1), null, Start);
        var opened = timeline.Line([new("Settings window", "opened")], Sample(198), new MemoryCounts(1, 1), null, Start.AddSeconds(30));
        var closed = timeline.Line([new("Settings window", "closed")], Sample(196), new MemoryCounts(1, 1), null, Start.AddSeconds(60));
        Assert.StartsWith("memory: Settings window opened: private 198 MB (+33 MB), working set", opened);
        Assert.StartsWith("memory: Settings window closed: private 196 MB (-2 MB), working set", closed);
    }

    [Fact]
    public void ChangeThatRoundsToNothingIsPlusZero()
    {
        var timeline = new MemoryTimeline();
        timeline.Line(WindowOpened, Sample(165), new MemoryCounts(1, 1), null, Start);
        var sample = Sample(165) with { PrivateBytes = 165 * Mb - 200_000 };
        Assert.StartsWith("memory: pane closed: private 165 MB (+0 MB), working set", timeline.Line([new("pane", "closed")], sample, new MemoryCounts(1, 1), null, Start));
    }

    [Fact]
    public void RepeatedEventsAreCounted()
    {
        MemoryEvent[] events = [new("window", "opened"), new("pane", "opened"), new("pane", "opened"), new("pane", "closed"), new("pane", "opened")];
        Assert.Equal("window opened, 3 panes opened, pane closed", MemoryTimeline.Describe(events));
    }

    [Fact]
    public void TimerReadingGetsALineOnlyWhenPrivateMemoryMoved()
    {
        var timeline = new MemoryTimeline();
        timeline.Line(WindowOpened, Sample(165), new MemoryCounts(1, 1), null, Start);
        Assert.Null(timeline.Line([], Sample(169), new MemoryCounts(1, 1), null, Start.AddMinutes(10)));
        Assert.Null(timeline.Line([], Sample(161), new MemoryCounts(1, 1), null, Start.AddMinutes(20)));

        // The step is counted from the last line, not from the last reading, so slow growth still gets a line.
        var grown = timeline.Line([], Sample(171), new MemoryCounts(1, 1), null, Start.AddMinutes(30));
        Assert.StartsWith("memory: 30 minutes later: private 171 MB (+6 MB), working set", grown);
        var shrunk = timeline.Line([], Sample(160), new MemoryCounts(1, 1), null, Start.AddMinutes(40));
        Assert.StartsWith("memory: 10 minutes later: private 160 MB (-11 MB), working set", shrunk);
    }

    [Fact]
    public void FirstTimerReadingGetsALine()
    {
        var line = new MemoryTimeline().Line([], Sample(75), new MemoryCounts(0, 0), null, Start);
        Assert.Equal("memory: now: private 75 MB, working set 125 MB, .NET 6 MB, no windows, 196 threads, 1,840 handles", line);
    }

    [Theory]
    [InlineData(1, 0, "2 panes in 1 window (1 closed pane not freed)")]
    [InlineData(0, 2, "2 panes in 1 window (2 closed windows not freed)")]
    [InlineData(3, 1, "2 panes in 1 window (3 closed panes and 1 closed window not freed)")]
    public void LineCountsClosedPanesAndWindowsThatArentFreed(int closedPanes, int closedWindows, string expected)
    {
        var line = new MemoryTimeline().Line(WindowOpened, Sample(165), new MemoryCounts(2, 1, closedPanes, closedWindows), null, Start);
        Assert.Contains($", {expected}, 196 threads", line);
    }

    [Fact]
    public void AdapterThatSharesSystemMemoryHasOneGraphicsFigure()
    {
        var intel = new GraphicsAdapter("Intel(R) Iris(R) Xe Graphics", 128 * Mb, SharesSystemMemory: true, 90 * Mb, 4 * Mb);
        var line = new MemoryTimeline().Line(WindowOpened, Sample(165), new MemoryCounts(1, 1), intel, Start);
        Assert.Contains(", graphics 94 MB shared, 1 pane", line);
    }

    [Fact]
    public void SampleReadsThisProcess()
    {
        var sample = MemorySample.Read();
        Assert.True(sample.PrivateBytes > 0);
        Assert.True(sample.WorkingSetBytes > 0);
        Assert.True(sample.ManagedBytes > 0);
        Assert.True(sample.Threads > 0);
        Assert.True(sample.Handles > 0);
    }

    [Fact]
    public void LiveObjectsCountsOpenAndClosed()
    {
        var objects = new LiveObjects();
        object first = new(), second = new();
        objects.Add(first);
        objects.Add(second);
        Assert.Equal((2, 0), objects.Count());

        objects.MarkClosed(first);
        Assert.Equal((1, 1), objects.Count());
        GC.KeepAlive(first);
        GC.KeepAlive(second);
    }

    [Fact]
    public void LiveObjectsStopsCountingWhatWasFreed()
    {
        var objects = new LiveObjects();
        var held = AddOneHeldAndOneDropped(objects);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.Equal((0, 1), objects.Count()); // the closed object that something still holds
        GC.KeepAlive(held);
    }

    // Not inlined, so the dropped object has no reference left on the caller's stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object AddOneHeldAndOneDropped(LiveObjects objects)
    {
        object held = new(), dropped = new();
        objects.Add(held);
        objects.Add(dropped);
        objects.MarkClosed(held);
        objects.MarkClosed(dropped);
        return held;
    }
}
