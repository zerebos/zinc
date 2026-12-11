using Microsoft.UI.Dispatching;
using Zinc.Pty;
using Zinc.Terminal;

namespace Zinc;

/// <summary>
/// Writes memory lines to the debug log while the log is on. A line follows a few seconds after something that changes
/// memory (a window, a pane, or Settings opening or closing), and a timer adds one when the private memory moved by
/// <see cref="MemoryTimeline.Step"/> or more since the last line. A reading runs no collection, so taking one doesn't
/// change what the next one reads.
/// </summary>
internal sealed class MemoryLog
{
    /// <summary>Every main window, quick terminal, and Settings window made, for the count of closed ones not freed.</summary>
    public static readonly LiveObjects AllWindows = new();

    /// <summary>Every terminal made, the Settings preview included.</summary>
    public static readonly LiveObjects AllPanes = new();

    // How long after the last event the reading is taken. A new window goes on taking memory through its first frames,
    // and several events close together (a restored session's panes) share one line.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan TimerInterval = TimeSpan.FromMinutes(10);

    private readonly MemoryTimeline _timeline = new();
    private readonly List<MemoryEvent> _events = [];
    private readonly DispatcherQueueTimer _settleTimer;
    private readonly DispatcherQueueTimer _intervalTimer;
    private readonly Func<IReadOnlyList<WindowReading>> _windows;
    private Task _reading = Task.CompletedTask; // the last reading started, set on the UI thread only

    /// <param name="windows">The open windows, read on the UI thread.</param>
    public MemoryLog(DispatcherQueue queue, Func<IReadOnlyList<WindowReading>> windows)
    {
        _windows = windows;
        _settleTimer = queue.CreateTimer();
        _settleTimer.Interval = Settle;
        _settleTimer.IsRepeating = false;
        _settleTimer.OnTick(_ => Read());
        _intervalTimer = queue.CreateTimer();
        _intervalTimer.Interval = TimerInterval;
        _intervalTimer.OnTick(_ =>
        {
            if (_events.Count == 0) // otherwise the line for those events is seconds away, and it names what moved the memory
            {
                Read();
            }
        });
        if (Log.Enabled)
        {
            _intervalTimer.Start();
        }
    }

    /// <summary>Call after the debug log may have been turned on or off. The ten-minute timer runs only while the log is on.</summary>
    public void LoggingChanged(bool wasEnabled)
    {
        if (!Log.Enabled)
        {
            _intervalTimer.Stop();
            _settleTimer.Stop();
            _events.Clear();
            return;
        }

        _intervalTimer.Start();
        if (!wasEnabled)
        {
            Note("debug log", "on");
        }
    }

    /// <summary>Something that changes memory happened, so a line follows once things settle.</summary>
    public void Note(string thing, string happened)
    {
        if (Log.Enabled)
        {
            _events.Add(new MemoryEvent(thing, happened));
            _settleTimer.Stop();
            _settleTimer.Start(); // counted from the last event
        }
    }

    /// <summary>Writes a line now, for a test that just forced a collection and wants the counts of what wasn't freed.</summary>
    public void ReadNow(string thing, string happened)
    {
        if (Log.Enabled)
        {
            _events.Add(new MemoryEvent(thing, happened));
            _settleTimer.Stop();
            Read();
        }
    }

    private void Read()
    {
        if (!Log.Enabled)
        {
            return;
        }

        // What only the UI thread can read is read here. The process's own figures take a few milliseconds (the thread
        // count comes from a snapshot of every process), so they're read on a pool thread.
        MemoryEvent[] events = [.. _events];
        _events.Clear();
        var terminalWindows = _windows().Where(w => w.Kind != WindowKind.Settings).ToList();
        var counts = new MemoryCounts(terminalWindows.Sum(w => w.Panes), terminalWindows.Count, AllPanes.Count().Closed, AllWindows.Count().Closed);
        // Reading the adapter creates Win2D's device when there is none, which would add the device's memory to a
        // reading taken before the first terminal.
        var adapter = GraphicsAdapterReader.IsDeviceCreated ? GraphicsAdapterReader.Read() : null;
        var now = DateTime.Now;
        // Each reading waits for the one before, so the lines come out in order and each change is measured from the
        // line above it.
        _reading = _reading.ContinueWith(_ =>
        {
            try
            {
                if (_timeline.Line(events, MemorySample.Read(), counts, adapter, now) is { } reading)
                {
                    Log.Write(reading);
                }
            }
            catch (Exception ex)
            {
                Log.Write($"memory: the reading failed: {ex.Message}");
            }
        }, TaskScheduler.Default);
    }
}
