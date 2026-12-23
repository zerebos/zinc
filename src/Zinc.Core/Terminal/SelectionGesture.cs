using Zinc.Ghostty;

namespace Zinc.Terminal;

public enum GesturePhase
{
    Press,
    ShiftPress,
    Drag,
    Release,
    AutoscrollTick,
}

/// <summary>
/// Mouse selection for one terminal (drag, double-click word, triple-click line),
/// driven by libghostty's selection gesture state machine.
/// </summary>
public sealed unsafe class SelectionGesture : IDisposable
{
    /// <summary>Max interval between clicks of a double/triple click.</summary>
    public static readonly TimeSpan RepeatInterval = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan AutoscrollInterval = TimeSpan.FromMilliseconds(50);

    private readonly TerminalSession _session;
    private readonly nint _gesture, _press, _drag, _release, _tick;
    private ulong _stationarySinceNs;
    private double _dragY;
    private bool _includePointerCell;
    private bool _rectangle;
    private bool _disposed;

    public SelectionGesture(TerminalSession session)
    {
        _session = session;
        Check(Native.SelectionGestureNew(0, out _gesture));
        Check(Native.SelectionGestureEventNew(0, out _press, SelectionGestureEventType.Press));
        Check(Native.SelectionGestureEventNew(0, out _drag, SelectionGestureEventType.Drag));
        Check(Native.SelectionGestureEventNew(0, out _release, SelectionGestureEventType.Release));
        Check(Native.SelectionGestureEventNew(0, out _tick, SelectionGestureEventType.AutoscrollTick));
    }

    /// <summary>Ghostty's own word boundaries (its <c>selection-word-chars</c> default), spelled out so "back to the default" is exact.</summary>
    public const string GhosttyWordBoundaries = "\t '\"│`|:;,()[]{}<>$";

    /// <summary>
    /// The characters that end a word on double-click for config <c>word-boundaries</c>, which are space, tab and
    /// each character of <paramref name="text"/>, or Ghostty's own set when <paramref name="text"/> is null.
    /// </summary>
    public static uint[] Boundaries(string? text) =>
        [.. (text == null ? GhosttyWordBoundaries : " \t" + text).EnumerateRunes().Select(r => (uint)r.Value).Distinct()];

    /// <summary>Sets the characters that end a word on double-click (<see cref="Boundaries"/>).</summary>
    public void SetWordBoundaries(uint[] codepoints)
    {
        lock (_session.Lock)
        {
            if (_disposed)
            {
                return;
            }

            // A tick extends a double-click selection by word, just like a drag.
            fixed (uint* p = codepoints)
            {
                var list = new GhosttyCodepoints { Ptr = p, Len = (nuint)codepoints.Length };
                Native.SelectionGestureEventSet(_press, SelectionGestureEventOption.WordBoundaryCodepoints, &list);
                Native.SelectionGestureEventSet(_drag, SelectionGestureEventOption.WordBoundaryCodepoints, &list);
                Native.SelectionGestureEventSet(_tick, SelectionGestureEventOption.WordBoundaryCodepoints, &list);
            }
        }
    }

    /// <summary>
    /// Feeds one pointer event at viewport cell (<paramref name="col"/>, <paramref name="row"/>)
    /// and applies the resulting selection to the terminal.
    /// </summary>
    /// <param name="xPx">Pointer position in surface pixels (including padding).</param>
    /// <param name="timestampNs">Monotonic time, which enables multi-click detection on press.</param>
    /// <param name="repeatDistancePx">Max pointer travel between clicks of a multi-click.</param>
    /// <returns>Whether another autoscroll tick is needed while the pointer stays here.</returns>
    public bool Handle(GesturePhase phase, ushort col, uint row, double xPx, double yPx,
        GhosttySelectionGestureGeometry geometry, ulong timestampNs, double repeatDistancePx, double cellHeightPx,
        bool rectangle = false)
    {
        lock (_session.Lock)
        {
            if (_disposed || _session.IsDisposed)
            {
                return false;
            }

            var terminal = _session.Handle;
            var shiftPress = phase == GesturePhase.ShiftPress;
            if (shiftPress || phase == GesturePhase.Press)
            {
                // Apps that track the mouse already use Shift to start a local selection.
                phase = shiftPress && !_session.IsMouseTracking && ResumeSelection(terminal, geometry, ref rectangle)
                    ? GesturePhase.Drag : GesturePhase.Press;
                if (phase == GesturePhase.Press && (rectangle || _rectangle))
                {
                    // A rectangle neither starts nor continues a double-click.
                    Native.SelectionGestureReset(_gesture, terminal);
                }

                _rectangle = rectangle;
                var behavior = default(SelectionGestureBehavior);
                _includePointerCell = !rectangle && phase == GesturePhase.Drag &&
                    Native.SelectionGestureGet(_gesture, terminal, SelectionGestureData.Behavior, &behavior) == GhosttyResult.Success &&
                    behavior == SelectionGestureBehavior.Cell;
            }
            else if (phase == GesturePhase.Release)
            {
                _includePointerCell = false;
            }

            var ev = phase switch
            {
                GesturePhase.Press => _press,
                GesturePhase.Drag => _drag,
                GesturePhase.AutoscrollTick => _tick,
                _ => _release,
            };

            var gridRef = default(GhosttyGridRef);
            var point = new GhosttyPoint { Tag = PointTag.Viewport, X = col, Y = row };
            if (phase == GesturePhase.AutoscrollTick)
            {
                // Ghostty scrolls one row before looking up the cell under the pointer.
                var viewport = new GhosttyPointCoordinate { X = col, Y = row };
                Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.Viewport, &viewport);
            }
            else
            {
                // A grid ref only lasts until the next terminal mutation. Resolve and use it under one lock.
                if (Native.TerminalGridRef(terminal, point, &gridRef) != GhosttyResult.Success)
                {
                    return false;
                }

                Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.Ref, &gridRef);
            }

            var position = new GhosttySurfacePosition { X = xPx, Y = yPx };
            Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.Position, &position);
            Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.Geometry, &geometry);

            if (phase == GesturePhase.Press)
            {
                // Timestamps enable double-click (word) and triple-click (line) selection.
                Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.TimeNs, &timestampNs);
                var intervalNs = (ulong)(RepeatInterval.Ticks * 100);
                Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.RepeatIntervalNs, &intervalNs);
                Native.SelectionGestureEventSet(ev, SelectionGestureEventOption.RepeatDistance, &repeatDistancePx);
            }

            if (shiftPress || phase == GesturePhase.Press || (phase == GesturePhase.Drag && yPx != _dragY))
            {
                _stationarySinceNs = timestampNs;
                _dragY = yPx;
            }

            // Ghostty advances one row per tick. Apply the whole batch before the next redraw.
            var rows = phase == GesturePhase.AutoscrollTick
                ? AutoscrollRows(yPx, geometry.ScreenHeight, cellHeightPx, timestampNs)
                : 1;
            for (var i = 0; i < rows; i++)
            {
                var selection = default(GhosttySelection);
                var result = Native.SelectionGestureEvent(_gesture, terminal, ev, &selection);
                if (_rectangle && phase is GesturePhase.Drag or GesturePhase.AutoscrollTick &&
                    result is GhosttyResult.Success or GhosttyResult.NoValue)
                {
                    // Use both cells in full. Ghostty's normal drag can exclude either one, even the
                    // entire column on a vertical drag. Resolve both corners after any viewport scroll.
                    if (Native.SelectionGestureGet(_gesture, terminal, SelectionGestureData.Anchor, &selection.Start) != GhosttyResult.Success ||
                        Native.TerminalGridRef(terminal, point, &selection.End) != GhosttyResult.Success)
                    {
                        return false;
                    }

                    selection.Rectangle = 1;
                    result = GhosttyResult.Success;
                }

                // Shift extends through the cell under the pointer, even at its leading edge.
                if (_includePointerCell && phase == GesturePhase.Drag && result == GhosttyResult.NoValue)
                {
                    selection.Start = gridRef;
                    result = GhosttyResult.Success;
                }

                if (result == GhosttyResult.Success)
                {
                    // A tick moves the viewport before selecting, so look up its endpoint after the scroll.
                    if (_includePointerCell && (phase == GesturePhase.Drag ||
                        Native.TerminalGridRef(terminal, point, &gridRef) == GhosttyResult.Success))
                    {
                        selection.End = gridRef;
                    }

                    _session.SelectionHasMouseAnchor =
                        Native.TerminalSet(terminal, TerminalOption.Selection, &selection) == GhosttyResult.Success;
                }
                else if (phase is GesturePhase.Press or GesturePhase.Drag && result == GhosttyResult.NoValue)
                {
                    // A plain click or a drag back to the anchor leaves nothing selected.
                    _session.ClearSelection();
                }

                if (phase is not (GesturePhase.Drag or GesturePhase.AutoscrollTick) || !CanAutoscroll(terminal))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private bool ResumeSelection(nint terminal, GhosttySelectionGestureGeometry geometry, ref bool rectangle)
    {
        var selection = default(GhosttySelection);
        if (Native.TerminalGet(terminal, TerminalData.Selection, &selection) != GhosttyResult.Success)
        {
            return false;
        }

        rectangle |= selection.Rectangle != 0;
        // Release keeps Ghostty's tracked anchor and word/line granularity intact.
        var anchor = default(GhosttyGridRef);
        if (_session.SelectionHasMouseAnchor &&
            Native.SelectionGestureGet(_gesture, terminal, SelectionGestureData.Anchor, &anchor) == GhosttyResult.Success)
        {
            return true;
        }

        // A command selection has no mouse press. Start at its first cell, even if it's offscreen.
        Native.SelectionGestureReset(_gesture, terminal);
        var position = new GhosttySurfacePosition { X = geometry.PaddingLeft + selection.Start.X * geometry.CellWidth };
        Native.SelectionGestureEventSet(_press, SelectionGestureEventOption.Ref, &selection.Start);
        Native.SelectionGestureEventSet(_press, SelectionGestureEventOption.Position, &position);
        Native.SelectionGestureEventSet(_press, SelectionGestureEventOption.Geometry, &geometry);
        return Native.SelectionGestureEvent(_gesture, terminal, _press, null) == GhosttyResult.NoValue;
    }

    private int AutoscrollRows(double y, uint height, double cellHeight, ulong nowNs)
    {
        var distance = Math.Max(-y, y - height);
        var byDistance = 1 + (int)Math.Clamp(distance / Math.Max(1, cellHeight), 0, 9);

        // A maximized pane can leave no room to drag farther. After a second at the edge,
        // ramp up to four rows per tick. Moving back toward the pane restores fine control.
        var heldMs = (nowNs - _stationarySinceNs) / 1_000_000;
        var byTime = (int)Math.Clamp(heldMs / 500, 1UL, 4UL);
        return Math.Max(byDistance, byTime);
    }

    private bool CanAutoscroll(nint terminal)
    {
        var direction = SelectionGestureAutoscroll.None;
        if (Native.SelectionGestureGet(_gesture, terminal, SelectionGestureData.Autoscroll, &direction) != GhosttyResult.Success ||
            direction == SelectionGestureAutoscroll.None)
        {
            return false;
        }

        // At the end of scrollback Ghostty still reports the direction until the pointer moves.
        var bar = _session.GetScrollbar();
        return direction == SelectionGestureAutoscroll.Up ? bar.Offset > 0 : bar.Offset + bar.Len < bar.Total;
    }

    public void Cancel()
    {
        lock (_session.Lock)
        {
            if (!_disposed && !_session.IsDisposed)
            {
                Native.SelectionGestureReset(_gesture, _session.Handle);
                _includePointerCell = false;
                _rectangle = false;
            }
        }
    }

    public void Dispose()
    {
        lock (_session.Lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Native.SelectionGestureEventFree(_press);
            Native.SelectionGestureEventFree(_drag);
            Native.SelectionGestureEventFree(_release);
            Native.SelectionGestureEventFree(_tick);
            Native.SelectionGestureFree(_gesture, _session.Handle);
        }
    }

    private static void Check(GhosttyResult result)
    {
        if (result != GhosttyResult.Success)
        {
            throw new InvalidOperationException($"libghostty-vt call failed: {result}");
        }
    }
}
