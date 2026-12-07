using Microsoft.Graphics.Canvas.Text;

namespace Zinc.Terminal;

/// <summary>
/// The installed fonts as one DirectWrite font set, shared by every pane, because DirectWrite takes tens of milliseconds
/// to build one. The set is dropped when Windows reports that the installed fonts changed, or the config reloads.
/// </summary>
internal static class SystemFonts
{
    private static readonly Lock Gate = new();
    private static Task<CanvasFontSet>? _set;

    /// <summary>Starts building the set on a background thread, unless it's built or being built.</summary>
    private static void Prepare()
    {
        lock (Gate)
        {
            _set ??= Task.Run(CanvasFontSet.GetSystemFontSet);
        }
    }

    /// <summary>
    /// Returns the set. It waits for a build that's under way, and builds the set on the calling thread when no build
    /// has started or the background build failed.
    /// </summary>
    public static CanvasFontSet Get()
    {
        Task<CanvasFontSet>? pending;
        lock (Gate)
        {
            pending = _set;
        }

        if (pending != null)
        {
            try
            {
                return pending.GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.Write($"font: the background font set failed, so it's built here: {ex.Message}");
            }
        }

        var set = CanvasFontSet.GetSystemFontSet();
        lock (Gate)
        {
            if (_set == pending)
            {
                _set = Task.FromResult(set);
            }
        }

        return set;
    }

    /// <summary>Drops the set, so the next pane that sets its font sees the fonts installed now.</summary>
    public static void Forget()
    {
        lock (Gate)
        {
            _set = null;
        }
    }

    /// <summary>
    /// Loads the fonts the first pane needs, which are the installed fonts and the bundled font's files, on background
    /// threads while the UI thread builds the window. The pane would otherwise wait for them on the UI thread.
    /// </summary>
    public static void WarmUp()
    {
        Prepare();
        _ = Task.Run(() =>
        {
            BundledFonts.Set(italic: false); // logs and returns null when a file can't be loaded
            BundledFonts.Set(italic: true);
        });
    }
}
