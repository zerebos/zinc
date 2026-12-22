using System.Diagnostics;
using System.Globalization;

namespace Zinc.Pty;

/// <summary>
/// This process's memory, threads, and handles right now, for a memory line in the debug log. It's read without a
/// collection, so <paramref name="ManagedBytes"/> includes what the next collection would free.
/// </summary>
public sealed record MemorySample(long PrivateBytes, long WorkingSetBytes, long ManagedBytes, int Threads, int Handles)
{
    public static MemorySample Read()
    {
        using var self = Process.GetCurrentProcess();
        return new MemorySample(self.PrivateMemorySize64, self.WorkingSet64, GC.GetTotalMemory(forceFullCollection: false),
            self.Threads.Count, self.HandleCount);
    }
}

/// <summary>
/// What's open, for a memory line: the terminals, the windows that hold them, and the closed terminals and closed
/// windows that the garbage collector hasn't freed.
/// </summary>
public sealed record MemoryCounts(int Panes, int Windows, int ClosedPanes = 0, int ClosedWindows = 0);

/// <summary>Something that happened just before a memory line, like ("pane", "opened").</summary>
public readonly record struct MemoryEvent(string Thing, string Happened);

/// <summary>
/// Writes the debug log's memory lines. Each line follows something that changes memory, or a timer, and says how far
/// the private memory moved since the line before, so the log shows which event each step followed.
/// </summary>
public sealed class MemoryTimeline
{
    /// <summary>How far the private memory has to move before a timer's reading gets a line.</summary>
    public const long Step = 5 * 1048576;

    private readonly Lock _gate = new();
    private long? _lastPrivateBytes;
    private DateTime _lastAt;

    /// <summary>
    /// The line for a reading taken after <paramref name="events"/>. With no events it's a timer's reading, which gets
    /// a line only when the private memory moved by <see cref="Step"/> since the last line, and null otherwise.
    /// </summary>
    public string? Line(IReadOnlyList<MemoryEvent> events, MemorySample sample, MemoryCounts counts, GraphicsAdapter? adapter, DateTime now)
    {
        lock (_gate)
        {
            var moved = sample.PrivateBytes - _lastPrivateBytes;
            if (events.Count == 0 && moved is { } bytes && Math.Abs(bytes) < Step)
            {
                return null;
            }

            var what = events.Count > 0 ? Describe(events)
                : _lastPrivateBytes == null ? "now"
                : $"{MemoryReport.Duration(now - _lastAt)} later";
            var change = _lastPrivateBytes is { } last ? $" ({Signed(Megabytes(sample.PrivateBytes) - Megabytes(last))})" : "";
            var graphics = adapter != null && MemoryReport.GraphicsMemory(adapter, " and ") is { } used ? $", graphics {used}" : "";
            _lastPrivateBytes = sample.PrivateBytes;
            _lastAt = now;
            return $"memory: {what}: private {MemoryReport.Mb(sample.PrivateBytes)}{change}, working set {MemoryReport.Mb(sample.WorkingSetBytes)}, " +
                $".NET {MemoryReport.Mb(sample.ManagedBytes)}{graphics}, {Open(counts)}, " +
                $"{Number(sample.Threads)} threads, {Number(sample.Handles)} handles";
        }
    }

    /// <summary>The events in the order they first happened, with repeats counted, such as "window opened, 4 panes opened".</summary>
    internal static string Describe(IReadOnlyList<MemoryEvent> events) =>
        string.Join(", ", events.GroupBy(e => e).Select(group =>
            group.Count() == 1 ? $"{group.Key.Thing} {group.Key.Happened}" : $"{group.Count()} {group.Key.Thing}s {group.Key.Happened}"));

    private static string Open(MemoryCounts counts)
    {
        var open = counts.Windows == 0 ? "no windows" : $"{Plural(counts.Panes, "pane")} in {Plural(counts.Windows, "window")}";
        var closed = new List<string>();
        if (counts.ClosedPanes > 0)
        {
            closed.Add(Plural(counts.ClosedPanes, "closed pane"));
        }

        if (counts.ClosedWindows > 0)
        {
            closed.Add(Plural(counts.ClosedWindows, "closed window"));
        }

        return closed.Count == 0 ? open : $"{open} ({string.Join(" and ", closed)} not freed)";
    }

    private static long Megabytes(long bytes) => (long)Math.Round(bytes / 1048576.0);

    /// <summary>
    /// A change in megabytes with its sign. It's the difference between the two figures as the lines show them, so a
    /// reader who subtracts one line's figure from the next gets the same number.
    /// </summary>
    private static string Signed(long megabytes) =>
        $"{(megabytes < 0 ? "-" : "+")}{Math.Abs(megabytes).ToString("N0", CultureInfo.InvariantCulture)} MB";

    private static string Plural(int n, string one) => $"{n} {(n == 1 ? one : one + "s")}";

    private static string Number(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
}
