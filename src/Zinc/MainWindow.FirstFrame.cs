using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace Zinc;

// A new window stays cloaked until XAML has drawn its content. Cloaked, DWM keeps the window off the screen while the
// window still renders. Shown at once, the window would be black until its backdrop came up, and then the bare
// backdrop while the first frame laid out and loaded the panes.
public sealed partial class MainWindow
{
    /// <summary>How long after the window is shown it uncloaks anyway, if XAML hasn't drawn by then.</summary>
    private static readonly TimeSpan CloakLimit = TimeSpan.FromSeconds(1);

    /// <summary>Uncloaks the window after <see cref="CloakLimit"/>.</summary>
    private DispatcherQueueTimer? _uncloakTimer;

    private bool _cloaked;

    /// <summary>Cloaks a new window until XAML has committed its first frame, the one that loads the panes.</summary>
    private void CloakUntilDrawn()
    {
        var on = 1;
        if (DwmSetWindowAttribute(WinRT.Interop.WindowNative.GetWindowHandle(this), 13 /* DWMWA_CLOAK */, ref on, sizeof(int)) != 0)
        {
            return;
        }

        _cloaked = true;
        var frames = 0;
        var timer = _uncloakTimer = DispatcherQueue.CreateTimer();
        timer.IsRepeating = false;
        timer.Interval = CloakLimit;
        timer.OnTick(_ => Uncloak());

        // A window that starts minimized may not draw, so the timer starts when the window is shown, not when it loads.
        VisibilityChanged += (_, args) =>
        {
            if (args.Visible && _cloaked && !timer.IsRunning)
            {
                timer.Start();
            }
        };

        // Loaded comes before the first frame's Rendering, and the panes load during that frame's layout. So the second
        // Rendering after Loaded means the first frame, panes and all, was committed. The window waits one frame more,
        // because at the second the backdrop can still show bare for a frame. Rendering fires once per frame of the UI
        // thread, not of this window, which counts the same here because all of Zinc's windows share that thread.
        void OnRendering(object? sender, object e)
        {
            if (++frames >= 3)
            {
                Uncloak();
            }
        }

        Root.Loaded += (_, _) =>
        {
            if (_cloaked)
            {
                CompositionTarget.Rendering -= OnRendering; // Loaded can come more than once
                CompositionTarget.Rendering += OnRendering;
            }
        };

        void Uncloak()
        {
            CompositionTarget.Rendering -= OnRendering;
            timer.Stop();
            if (!_cloaked || _windowClosed)
            {
                return;
            }

            _cloaked = false;
            var off = 0;
            DwmSetWindowAttribute(WinRT.Interop.WindowNative.GetWindowHandle(this), 13 /* DWMWA_CLOAK */, ref off, sizeof(int));
        }
    }
}
