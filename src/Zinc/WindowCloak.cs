using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Zinc;

/// <summary>
/// Keeps a new window off the screen until XAML has drawn its content. DWM doesn't show a cloaked window, but the window
/// still renders. Shown at once, the window would be black until its backdrop came up, and then show the bare backdrop
/// while the first frame laid out its content.
/// </summary>
internal sealed partial class WindowCloak
{
    /// <summary>How long after the window is shown it uncloaks anyway, if XAML hasn't drawn by then.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long after its third frame a window drawn by XAML alone stays cloaked. XAML builds such a window over a few
    /// frames, and they reach the screen a few frames after that.
    /// </summary>
    public static readonly TimeSpan XamlSettle = TimeSpan.FromMilliseconds(50);

    private const int DwmwaCloak = 13;

    private readonly nint _hwnd;
    private readonly TimeSpan _settle;

    /// <summary>Uncloaks the window after <see cref="Limit"/>.</summary>
    private readonly DispatcherQueueTimer _timer;

    private int _frames;

    /// <summary>When the third frame came, as a <see cref="Stopwatch"/> timestamp. The settle time counts from it.</summary>
    private long _thirdFrame;

    private bool _cloaked = true;

    /// <summary>
    /// Cloaks a window that hasn't been shown yet, until XAML has committed the frame that lays out
    /// <paramref name="root"/>, and for <paramref name="settle"/> after that. The window calls <see cref="Stop"/> when it
    /// closes.
    /// </summary>
    /// <param name="settle">
    /// <see cref="XamlSettle"/> for a window drawn by XAML alone. The main window passes none, because its panes present
    /// their own pictures at the end of the first frame.
    /// </param>
    /// <returns>Null when Windows doesn't cloak the window, which then shows as it's built.</returns>
    public static WindowCloak? UntilDrawn(Window window, FrameworkElement root, TimeSpan settle = default)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var on = 1;
        return DwmSetWindowAttribute(hwnd, DwmwaCloak, ref on, sizeof(int)) == 0 ? new WindowCloak(window, root, hwnd, settle) : null;
    }

    private WindowCloak(Window window, FrameworkElement root, nint hwnd, TimeSpan settle)
    {
        _hwnd = hwnd;
        _settle = settle;
        _timer = window.DispatcherQueue.CreateTimer();
        _timer.IsRepeating = false;
        _timer.Interval = Limit;
        _timer.OnTick(_ => Uncloak());

        // A window that starts minimized may not draw, so the timer starts when the window is shown, not when it loads.
        window.VisibilityChanged += (_, args) =>
        {
            if (args.Visible && _cloaked && !_timer.IsRunning)
            {
                _timer.Start();
            }
        };

        root.Loaded += (_, _) =>
        {
            if (_cloaked)
            {
                CompositionTarget.Rendering -= OnRendering; // `Loaded` can come more than once
                CompositionTarget.Rendering += OnRendering;
            }
        };
    }

    /// <summary>Leaves a closing window as it is, cloaked or not.</summary>
    public void Stop()
    {
        _cloaked = false;
        CompositionTarget.Rendering -= OnRendering;
        _timer.Stop();
    }

    // `Loaded` comes before the first frame's `Rendering`, and the content loads during that frame's layout. So the
    // second `Rendering` after `Loaded` means the first frame, content and all, was committed. The window waits two
    // frames more, because the backdrop can still show bare for a frame or two after that. The settle time counts from
    // the third frame, and the window uncloaks once it has passed and the fourth frame has come. `Rendering` fires once
    // per frame of the UI thread, not of this window. Counting those frames still works, because all of Zinc's windows
    // share that thread.
    private void OnRendering(object? sender, object e)
    {
        if (++_frames < 3)
        {
            return;
        }

        if (_frames == 3)
        {
            _thirdFrame = Stopwatch.GetTimestamp();
            return;
        }

        if (Stopwatch.GetElapsedTime(_thirdFrame) >= _settle)
        {
            Uncloak();
        }
    }

    private void Uncloak()
    {
        CompositionTarget.Rendering -= OnRendering;
        _timer.Stop();
        if (!_cloaked)
        {
            return;
        }

        _cloaked = false;
        var off = 0;
        DwmSetWindowAttribute(_hwnd, DwmwaCloak, ref off, sizeof(int));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
