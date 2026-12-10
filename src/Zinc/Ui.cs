using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace Zinc;

/// <summary>
/// Running work where an exception mustn't end the app. A DispatcherQueue callback or a
/// DispatcherQueueTimer tick doesn't go through Application.UnhandledException, so an exception
/// escaping one ends the process on the spot, with nothing logged (test:throw shows this). Every
/// such callback goes through <see cref="Guard"/>, which records the exception (crash.log) and
/// shows it, and the app carries on.
/// </summary>
internal static class Ui
{
    public static void Guard(string where, Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex)
        {
            Log.Crash(where, ex);
            App.Instance.ShowSurvivedError(ex);
        }
    }

    /// <summary><see cref="DispatcherQueue.TryEnqueue(DispatcherQueueHandler)"/>, guarded.</summary>
    public static bool SafeEnqueue(this DispatcherQueue queue, Action work) =>
        queue.TryEnqueue(() => Guard("queued work", work));

    /// <inheritdoc cref="SafeEnqueue(DispatcherQueue, Action)"/>
    public static bool SafeEnqueue(this DispatcherQueue queue, DispatcherQueuePriority priority, Action work) =>
        queue.TryEnqueue(priority, () => Guard("queued work", work));

    /// <summary>The ticks added to each timer, kept alive for as long as something holds the timer.</summary>
    private static readonly ConditionalWeakTable<DispatcherQueueTimer, List<Action<DispatcherQueueTimer>>> Ticks = [];

    /// <summary>
    /// Adds <paramref name="tick"/> to the timer's Tick, guarded. The timer refers to <paramref name="tick"/> only
    /// weakly, because a timer keeps its handlers alive for good, along with what they refer to, which is usually the
    /// window or pane that holds the timer. <c>Ticks</c> keeps <paramref name="tick"/> alive only while something
    /// holds the timer, so the timer has to live in a field, or it stops ticking at the next garbage collection.
    /// </summary>
    public static void OnTick(this DispatcherQueueTimer timer, Action<DispatcherQueueTimer> tick)
    {
        Ticks.GetOrCreateValue(timer).Add(tick);
        var weak = new WeakReference<Action<DispatcherQueueTimer>>(tick);
        timer.Tick += (sender, _) =>
        {
            if (weak.TryGetTarget(out var live))
            {
                Guard("timer", () => live(sender));
            }
        };
    }

    /// <summary>
    /// Runs <paramref name="action"/> when the window closes. The handler removes itself, because a handler left on a
    /// window's own event keeps the window alive for good when it refers to the window.
    /// </summary>
    public static void OnClosed(this Window window, Action action)
    {
        TypedEventHandler<object, WindowEventArgs>? handler = null;
        handler = (_, _) =>
        {
            window.Closed -= handler;
            action();
        };
        window.Closed += handler;
    }
}
