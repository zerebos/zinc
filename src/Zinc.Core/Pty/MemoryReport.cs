using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Zinc.Pty;

/// <summary>Which of Zinc's windows a <see cref="WindowReading"/> is.</summary>
public enum WindowKind
{
    Main,
    Quick,
    Settings,
}

/// <summary>One of Zinc's windows, for the memory text. The size is in physical pixels, and a scale of 1.25 is 125%.</summary>
public sealed record WindowReading(WindowKind Kind, int Width, int Height, double Scale, int Panes, bool IsVisible = true);

/// <summary>
/// The display adapter Zinc draws with, and how much of its memory Zinc uses, as DXGI reports it. On an adapter that
/// shares the system's memory (most integrated ones), everything Zinc uses is in <paramref name="UsedLocalBytes"/>.
/// The two used figures are null when Windows doesn't report them.
/// </summary>
public sealed record GraphicsAdapter(string Name, long DedicatedBytes, bool SharesSystemMemory, long? UsedLocalBytes = null, long? UsedNonLocalBytes = null);

/// <summary>A program Zinc started, or one that such a program started, with the programs it started in turn.</summary>
public sealed record ProcessReading(string Name, long PrivateBytes, IReadOnlyList<ProcessReading> Children)
{
    /// <summary>How many processes this is, counting itself and everything under it.</summary>
    public int Count => 1 + Children.Sum(c => c.Count);

    public long TotalBytes => PrivateBytes + Children.Sum(c => c.TotalBytes);
}

/// <summary>
/// Where this process's memory goes, for Settings > About. It covers the process's own private memory, with the .NET
/// heap's share of it (the rest is native, such as WinUI, Direct3D and the graphics driver, and libghostty's screens),
/// and the programs it started (shells and their console hosts), which Task Manager adds to Zinc's row. The app passes
/// in what Core can't read: the windows, the display adapter, and the private memory from before the Settings window
/// opened. That last figure shows what the Settings window adds, because the reading is taken with Settings open. It's
/// measured on demand, so nothing runs in the background.
/// </summary>
public sealed record MemoryReport(
    long PrivateBytes,
    long WorkingSetBytes,
    long ManagedHeapBytes,
    long ManagedCommittedBytes,
    TimeSpan RunningFor,
    IReadOnlyList<WindowReading> Windows,
    IReadOnlyList<ProcessReading> Children,
    GraphicsAdapter? Adapter = null,
    long? PrivateBytesBeforeSettings = null)
{
    public long ChildBytes => Children.Sum(c => c.TotalBytes);

    public int ChildCount => Children.Sum(c => c.Count);

    /// <summary>The windows that hold terminals, which leaves out Settings.</summary>
    private IEnumerable<WindowReading> TerminalWindows => Windows.Where(w => w.Kind != WindowKind.Settings);

    internal static string Mb(long bytes) => $"{bytes / 1048576.0:N0} MB";

    /// <summary>Megabytes below 1 GB, and gigabytes with at most one decimal at 1 GB and above.</summary>
    private static string MbOrGb(long bytes) =>
        bytes < 1L << 30 ? Mb(bytes) : string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.#} GB");

    /// <summary>A few sentences for the About row.</summary>
    public string Summary
    {
        get
        {
            var windows = TerminalWindows.ToList();
            var text = new StringBuilder($"Zinc uses {Mb(PrivateBytes)}, including {Mb(ManagedHeapBytes)} for .NET, ");
            text.Append(windows.Count == 0
                ? "with no windows open."
                : $"across {Plural(windows.Sum(w => w.Panes), "pane")} in {Plural(windows.Count, "window")}.");
            text.Append(" Most of Zinc's memory goes to Windows' UI framework, the graphics driver, and your terminals' screens and scrollback.");
            if (PrivateBytesBeforeSettings is { } before)
            {
                text.Append($" Before Settings opened, Zinc used {Mb(before)}.");
            }

            text.Append(ChildCount == 0
                ? " Zinc hasn't started any programs."
                : $" Programs Zinc started use {Mb(ChildBytes)} in {Plural(ChildCount, "process", "processes")}.");
            return text.ToString();
        }
    }

    /// <summary>Everything, for a bug report.</summary>
    public string Text()
    {
        var text = new StringBuilder();
        text.AppendLine($"Zinc memory: private {Mb(PrivateBytes)}, working set {Mb(WorkingSetBytes)}");
        if (PrivateBytesBeforeSettings is { } before)
        {
            text.AppendLine($"Before Settings opened: private {Mb(before)}");
        }

        text.AppendLine($".NET heap {Mb(ManagedHeapBytes)} (committed {Mb(ManagedCommittedBytes)})");
        text.AppendLine($"Running for {Duration(RunningFor)}");
        if (Adapter is { } adapter)
        {
            text.AppendLine($"Display adapter: {adapter.Name} ({MbOrGb(adapter.DedicatedBytes)} dedicated)");
            if (GraphicsMemory(adapter) is { } used)
            {
                text.AppendLine($"Graphics memory: {used}");
            }
        }

        var number = 0;
        foreach (var window in Windows)
        {
            var name = window.Kind switch
            {
                WindowKind.Settings => "Settings window",
                WindowKind.Quick => "Quick terminal",
                _ => $"Window {++number}",
            };
            var scale = string.Create(CultureInfo.InvariantCulture, $"{Math.Round(window.Scale * 100):0}%");
            text.AppendLine($"{name}: {window.Width} x {window.Height} pixels at {scale}" +
                (window.Kind == WindowKind.Settings ? "" : $", {Plural(window.Panes, "pane")}") +
                (window.IsVisible ? "" : ", hidden"));
        }

        text.AppendLine(ChildCount == 0
            ? "Programs Zinc started: none"
            : $"Programs Zinc started: {Mb(ChildBytes)} in {Plural(ChildCount, "process", "processes")}");
        AppendProcesses(text, Children, depth: 1);
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// What Zinc uses on the adapter, in Task Manager's words. An adapter that shares the system's memory has no
    /// dedicated memory to use, so everything Zinc uses there is shared. <paramref name="between"/> joins the two figures.
    /// </summary>
    internal static string? GraphicsMemory(GraphicsAdapter adapter, string between = ", ")
    {
        if (adapter.UsedLocalBytes is not { } local)
        {
            return null;
        }

        var nonLocal = adapter.UsedNonLocalBytes ?? 0;
        return adapter.SharesSystemMemory ? $"{Mb(local + nonLocal)} shared" : $"{Mb(local)} dedicated{between}{Mb(nonLocal)} shared";
    }

    private static void AppendProcesses(StringBuilder text, IReadOnlyList<ProcessReading> processes, int depth)
    {
        foreach (var process in processes)
        {
            text.Append(' ', depth * 2).AppendLine($"{process.Name}: {Mb(process.PrivateBytes)}");
            AppendProcesses(text, process.Children, depth + 1);
        }
    }

    /// <summary>A length of time in its two largest units, like "3 hours and 12 minutes".</summary>
    internal static string Duration(TimeSpan time)
    {
        if (time < TimeSpan.FromMinutes(1))
        {
            return Plural(Math.Max(0, (int)time.TotalSeconds), "second");
        }

        if (time < TimeSpan.FromHours(1))
        {
            return Plural((int)time.TotalMinutes, "minute");
        }

        var (large, small) = time < TimeSpan.FromDays(1)
            ? (Plural((int)time.TotalHours, "hour"), Plural(time.Minutes, "minute"))
            : (Plural((int)time.TotalDays, "day"), Plural(time.Hours, "hour"));
        return small.StartsWith("0 ", StringComparison.Ordinal) ? large : $"{large} and {small}";
    }

    private static string Plural(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    /// <summary>This process's private memory right now, without a collection first.</summary>
    public static long PrivateBytesNow()
    {
        using var self = Process.GetCurrentProcess();
        return self.PrivateMemorySize64;
    }

    /// <summary>Measures now (a full collection first, so the .NET figure is what's live).</summary>
    public static MemoryReport Measure(IReadOnlyList<WindowReading> windows, GraphicsAdapter? adapter = null, long? privateBytesBeforeSettings = null)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var self = Process.GetCurrentProcess();
        var gc = GC.GetGCMemoryInfo();
        var children = Read(ProcessTree.Under(self.Id), id =>
        {
            try
            {
                using var child = Process.GetProcessById(id);
                return child.PrivateMemorySize64;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return null; // gone already, or not ours to look at
            }
        });
        return new MemoryReport(self.PrivateMemorySize64, self.WorkingSet64, gc.HeapSizeBytes, gc.TotalCommittedBytes,
            DateTime.Now - self.StartTime, windows, children, adapter, privateBytesBeforeSettings);
    }

    /// <summary>
    /// Gives each process in the tree its private memory, from <paramref name="privateBytes"/>. A process that
    /// <paramref name="privateBytes"/> returns null for is left out, and the processes under it take its place.
    /// </summary>
    internal static IReadOnlyList<ProcessReading> Read(IReadOnlyList<ProcessNode> processes, Func<int, long?> privateBytes)
    {
        var found = new List<ProcessReading>();
        foreach (var process in processes)
        {
            var children = Read(process.Children, privateBytes);
            if (privateBytes(process.Id) is { } bytes)
            {
                found.Add(new ProcessReading(process.Name, bytes, children));
            }
            else
            {
                found.AddRange(children);
            }
        }

        return found;
    }
}

/// <summary>A process in a tree of processes, with the ones it started.</summary>
public sealed record ProcessNode(int Id, string Name, IReadOnlyList<ProcessNode> Children);

/// <summary>The processes a process started, from a Toolhelp snapshot of every process and its parent.</summary>
public static partial class ProcessTree
{
    /// <summary>The processes <paramref name="root"/> started, each with the ones it started in turn.</summary>
    public static IReadOnlyList<ProcessNode> Under(int root) => Under(root, Snapshot());

    /// <summary>
    /// The same over a given list of (id, parent, name), with each process's children in the list's order. Ids can be
    /// reused, so a cycle stops at the first repeat.
    /// </summary>
    public static IReadOnlyList<ProcessNode> Under(int root, IReadOnlyList<(int Id, int Parent, string Name)> processes)
    {
        var byParent = processes.Where(p => p.Id != p.Parent).ToLookup(p => p.Parent);
        var seen = new HashSet<int> { root };
        return Children(root);

        List<ProcessNode> Children(int parent)
        {
            var own = byParent[parent].Where(child => seen.Add(child.Id)).ToList();
            return own.Select(child => new ProcessNode(child.Id, child.Name, Children(child.Id))).ToList();
        }
    }

    private static List<(int Id, int Parent, string Name)> Snapshot()
    {
        var list = new List<(int, int, string)>();
        var snapshot = CreateToolhelp32Snapshot(2 /* TH32CS_SNAPPROCESS */, 0);
        if (snapshot == -1)
        {
            return list;
        }

        try
        {
            var entry = new ProcessEntry { Size = Marshal.SizeOf<ProcessEntry>() };
            for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
            {
                list.Add(((int)entry.ProcessId, (int)entry.ParentProcessId, entry.ExeFile));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        return list;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public int Size;
        public uint Usage;
        public uint ProcessId;
        public nint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(nint snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(nint snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
}
