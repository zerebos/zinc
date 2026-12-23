using Zinc.Ghostty;
using Zinc.Terminal;

namespace Zinc.Tests;

/// <summary>SelectionGesture against a real terminal. The geometry mimics an 8x16 px cell grid.</summary>
public class SelectionTests
{
    private const int CellW = 8, CellH = 16;

    private static readonly GhosttySelectionGestureGeometry Geometry = new()
    {
        Columns = 40, CellWidth = CellW, PaddingLeft = 0, ScreenHeight = 5 * CellH,
    };

    private static (TerminalSession Session, SelectionGesture Gesture) Create()
    {
        var session = new TerminalSession(40, 5, TerminalTheme.Default);
        session.WriteToScreen("hello world foo\r\nsecond line here\r\nthird");
        return (session, new SelectionGesture(session));
    }

    private static void At(SelectionGesture g, GesturePhase phase, ushort col, uint row, ulong timeNs, bool rectangle = false) =>
        g.Handle(phase, col, row, col * CellW + 2, row * CellH + 8, Geometry, timeNs, 8, CellH, rectangle);

    private static void Block(SelectionGesture g, ushort x, uint y, ushort endX, uint endY)
    {
        At(g, GesturePhase.Press, x, y, 1_000_000_000, rectangle: true);
        At(g, GesturePhase.Drag, endX, endY, 1_000_000_001);
        At(g, GesturePhase.Release, endX, endY, 1_000_000_002);
    }

    [Theory]
    [InlineData(1, 0, 3, 2)]
    [InlineData(3, 0, 1, 2)]
    [InlineData(1, 2, 3, 0)]
    [InlineData(3, 2, 1, 0)]
    public void RectanglesIncludeBothCorners(ushort x, uint y, ushort endX, uint endY)
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var g = new SelectionGesture(session);
        session.WriteToScreen("a123z\r\nb456z\r\nc789z");
        Block(g, x, y, endX, endY);
        Assert.Equal("123\n456\n789", session.GetSelectionText());
        var html = session.GetSelectionHtml("Consolas", 11)!;
        Assert.Contains("123", html);
        Assert.Contains("789", html);
        Assert.DoesNotContain("456z", html);
    }

    [Fact]
    public void RectanglesKeepVisibleRowsAndInternalWhitespace()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var g = new SelectionGesture(session);
        session.WriteToScreen("x 1 2".PadRight(40, '-') + "x3   -\r\nx    -\r\nx4   -");
        Block(g, 1, 0, 4, 3);
        Assert.Equal(" 1 2\n3\n\n4", session.GetSelectionText());
    }

    [Fact]
    public void SingleColumnCopyKeepsWideCharactersWhole()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var g = new SelectionGesture(session);
        session.WriteToScreen("x界z\r\ny12z");
        Block(g, 1, 0, 1, 1);
        Assert.Equal("界\n1", session.GetSelectionText());
        Block(g, 2, 0, 2, 1);
        Assert.Equal("界\n2", session.GetSelectionText());
    }

    [Fact]
    public void ShiftPreservesRectanglesAndAltShiftConvertsAnOrdinarySelection()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            const ulong t = 1_000_000_000;
            Click(g, 1, 0, t);
            Block(g, 1, 0, 1, 2);
            Assert.Equal("e\ne\nh", session.GetSelectionText());
            At(g, GesturePhase.ShiftPress, 2, 1, t + 3);
            At(g, GesturePhase.Release, 2, 1, t + 4);
            Assert.Equal("el\nec", session.GetSelectionText());
            At(g, GesturePhase.Press, 1, 0, t + 5);
            At(g, GesturePhase.Drag, 3, 0, t + 6);
            At(g, GesturePhase.Release, 3, 0, t + 7);
            Assert.Equal("el", session.GetSelectionText());
            At(g, GesturePhase.ShiftPress, 3, 1, t + 8, rectangle: true);
            Assert.Equal("ell\neco", session.GetSelectionText());
        }
    }

    [Fact]
    public void AltShiftStartsFreshInMouseModeAndScrollsAsAColumn()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var g = new SelectionGesture(session);
        session.WriteToScreen("aaa\r\nbbb\r\nccc\r\nddd\r\neee\r\nfff\r\nggg\e[?1000h");
        Block(g, 0, 0, 1, 1);
        At(g, GesturePhase.ShiftPress, 2, 2, 5_000_000_000, rectangle: true);
        Assert.Null(session.GetSelectionText());
        Assert.True(Edge(g, GesturePhase.Drag));
        Assert.True(Edge(g, GesturePhase.AutoscrollTick));
        Assert.Equal("b\nc\nd\ne", session.GetSelectionText());
    }

    private static void Click(SelectionGesture g, ushort col, uint row, ulong timeNs)
    {
        At(g, GesturePhase.Press, col, row, timeNs);
        At(g, GesturePhase.Release, col, row, timeNs);
    }

    private static bool Edge(SelectionGesture gesture, GesturePhase phase, bool top = true) =>
        gesture.Handle(phase, 2, top ? 0u : 4u, 18, top ? -8 : 88, Geometry, 6_000_000_000, 8, cellHeightPx: 16);

    [Fact]
    public void StationaryDragExtendsSelectionAndStopsAtEitherEnd()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var gesture = new SelectionGesture(session);
        session.WriteToScreen("aaa\r\nbbb\r\nccc\r\nddd\r\neee\r\nfff\r\nggg");
        At(gesture, GesturePhase.Press, 0, 2, 5_000_000_000);
        Assert.True(Edge(gesture, GesturePhase.Drag));
        Assert.True(Edge(gesture, GesturePhase.AutoscrollTick));
        Assert.Equal(1ul, session.GetScrollbar().Offset);
        Assert.StartsWith("b", session.GetSelectionText());
        Assert.False(Edge(gesture, GesturePhase.AutoscrollTick));
        Assert.Equal(0ul, session.GetScrollbar().Offset);
        Assert.StartsWith("a", session.GetSelectionText());

        Assert.True(Edge(gesture, GesturePhase.Drag, top: false));
        Assert.True(Edge(gesture, GesturePhase.AutoscrollTick, top: false));
        Assert.False(Edge(gesture, GesturePhase.AutoscrollTick, top: false));
        Assert.Equal(2ul, session.GetScrollbar().Offset);
        Assert.Contains("eee\nfff\ng", session.GetSelectionText());
    }

    [Fact]
    public void DraggingFartherSpeedsUpAndReturningToTheEdgeSlowsDown()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var gesture = new SelectionGesture(session);
        session.WriteToScreen(string.Join("\r\n", Enumerable.Range(0, 45).Select(n => $"row {n}")));
        At(gesture, GesturePhase.Press, 0, 2, 5_000_000_000);

        void DragAndTick(double y, ulong time)
        {
            Assert.True(gesture.Handle(GesturePhase.Drag, 0, 0, 2, y, Geometry, time, 8, CellH));
            Assert.True(gesture.Handle(GesturePhase.AutoscrollTick, 0, 0, 2, y, Geometry, time + 50_000_000, 8, CellH));
        }

        DragAndTick(-3 * CellH, 6_000_000_000);
        Assert.Equal(36ul, session.GetScrollbar().Offset);
        DragAndTick(-100 * CellH, 7_000_000_000);
        Assert.Equal(26ul, session.GetScrollbar().Offset);
        DragAndTick(0, 8_000_000_000);
        Assert.Equal(25ul, session.GetScrollbar().Offset);
        Assert.StartsWith("row 25\n", session.GetSelectionText());

        // At the monitor edge the pointer can't travel any farther.
        Assert.True(gesture.Handle(GesturePhase.AutoscrollTick, 0, 0, 2, 0, Geometry, 10_000_000_000, 8, CellH));
        Assert.Equal(21ul, session.GetScrollbar().Offset);
        DragAndTick(-1, 11_000_000_000);
        Assert.Equal(20ul, session.GetScrollbar().Offset);
    }

    [Fact]
    public void SwitchingScreensInvalidatesTheDragAnchor()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var gesture = new SelectionGesture(session);
        session.WriteToScreen("aaa\r\nbbb\r\nccc\r\nddd\r\neee\r\nfff");
        At(gesture, GesturePhase.Press, 0, 2, 5_000_000_000);
        Assert.True(Edge(gesture, GesturePhase.Drag));
        session.WriteToScreen("\e[?1049h");
        Assert.False(Edge(gesture, GesturePhase.AutoscrollTick));
        session.WriteToScreen("\e[?1049l");
        Assert.False(Edge(gesture, GesturePhase.AutoscrollTick));
        Assert.Equal(1ul, session.GetScrollbar().Offset);
    }

    [Fact]
    public void ReturningInsideReleasingOrLosingCaptureStopsAutoscroll()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var gesture = new SelectionGesture(session);
        session.WriteToScreen("aaa\r\nbbb\r\nccc\r\nddd\r\neee\r\nfff");
        At(gesture, GesturePhase.Press, 0, 2, 5_000_000_000);
        Assert.True(Edge(gesture, GesturePhase.Drag));
        Assert.False(gesture.Handle(GesturePhase.Drag, 2, 1, 18, 24, Geometry, 6_000_000_000, 8, cellHeightPx: 16));
        Assert.True(Edge(gesture, GesturePhase.Drag));
        Assert.False(Edge(gesture, GesturePhase.Release));
        Assert.False(Edge(gesture, GesturePhase.AutoscrollTick));

        At(gesture, GesturePhase.Press, 0, 2, 8_000_000_000);
        Assert.True(Edge(gesture, GesturePhase.Drag));
        var text = session.GetSelectionText();
        gesture.Cancel();
        Assert.False(Edge(gesture, GesturePhase.AutoscrollTick));
        Assert.Equal(text, session.GetSelectionText());
        Assert.Equal(1ul, session.GetScrollbar().Offset);
    }

    [Fact]
    public void WordBoundariesDecideWhereADoubleClickedWordEnds()
    {
        var session = new TerminalSession(40, 5, TerminalTheme.Default);
        session.WriteToScreen("src/app-main.cs next");
        using (session)
        using (var g = new SelectionGesture(session))
        {
            const ulong t = 9_000_000_000;

            // Ghostty's set: '/' and '-' are part of the word.
            Click(g, 5, 0, t);
            Click(g, 5, 0, t + 100_000_000);
            Assert.Equal("src/app-main.cs", session.GetSelectionText());

            // With "/-" as boundaries, only "app".
            g.SetWordBoundaries(SelectionGesture.Boundaries("/-"));
            Click(g, 5, 0, t + 2_000_000_000);
            Click(g, 5, 0, t + 2_100_000_000);
            Assert.Equal("app", session.GetSelectionText());

            // And back.
            g.SetWordBoundaries(SelectionGesture.Boundaries(null));
            Click(g, 5, 0, t + 4_000_000_000);
            Click(g, 5, 0, t + 4_100_000_000);
            Assert.Equal("src/app-main.cs", session.GetSelectionText());
        }
    }

    [Fact]
    public void ShiftClickMovesTheEndpointAcrossTheOriginalAnchor()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            const ulong t = 1_000_000_000;
            At(g, GesturePhase.Press, 6, 0, t);
            At(g, GesturePhase.Drag, 11, 0, t);
            At(g, GesturePhase.Release, 11, 0, t);
            At(g, GesturePhase.ShiftPress, 4, 1, t + 1);
            At(g, GesturePhase.Release, 4, 1, t + 1);
            Assert.Equal("world foo\nsecon", session.GetSelectionText());
            At(g, GesturePhase.ShiftPress, 9, 0, t + 2);
            Assert.Equal("worl", session.GetSelectionText());
            At(g, GesturePhase.Drag, 6, 0, t + 2);
            Assert.Equal("w", session.GetSelectionText());
            At(g, GesturePhase.Drag, 1, 0, t + 3);
            At(g, GesturePhase.Release, 1, 0, t + 3);
            Assert.Equal("ello", session.GetSelectionText());
            session.ClearSelection();
            At(g, GesturePhase.ShiftPress, 0, 2, t + 4);
            Assert.Null(session.GetSelectionText());
            At(g, GesturePhase.Drag, 3, 2, t + 5);
            Assert.Equal("thi", session.GetSelectionText());
        }
    }

    [Fact]
    public void ShiftDragIncludesEachCellAsThePointerEntersIt()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            const ulong t = 1_000_000_000;
            At(g, GesturePhase.Press, 6, 0, t);
            At(g, GesturePhase.Drag, 11, 0, t);
            At(g, GesturePhase.Release, 11, 0, t);
            g.Handle(GesturePhase.ShiftPress, 2, 0, 2 * CellW + 7, 8, Geometry, t + 1, 8, CellH);
            Assert.Equal("llo", session.GetSelectionText());
            g.Handle(GesturePhase.Drag, 1, 0, 1 * CellW + 7, 8, Geometry, t + 1, 8, CellH);
            Assert.Equal("ello", session.GetSelectionText());
            At(g, GesturePhase.Release, 1, 0, t + 1);
            At(g, GesturePhase.ShiftPress, 6, 0, t + 2);
            Assert.Equal("w", session.GetSelectionText());
            At(g, GesturePhase.Drag, 6, 0, t + 3);
            Assert.Equal("w", session.GetSelectionText());
            At(g, GesturePhase.Drag, 7, 0, t + 4);
            Assert.Equal("wo", session.GetSelectionText());
            At(g, GesturePhase.Drag, 9, 0, t + 5);
            Assert.Equal("worl", session.GetSelectionText());
            At(g, GesturePhase.Release, 9, 0, t + 6);
            At(g, GesturePhase.Press, 6, 0, t + 2_000_000_000);
            At(g, GesturePhase.Drag, 9, 0, t + 2_000_000_000);
            Assert.Equal("wor", session.GetSelectionText());
        }
    }

    [Fact]
    public void ShiftDragIncludesTheCellAfterAutoscroll()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var g = new SelectionGesture(session);
        session.WriteToScreen("aaaa\r\nbbbb\r\ncccc\r\ndddd\r\neeee\r\nffff\r\ngggg");
        const ulong t = 1_000_000_000;
        At(g, GesturePhase.Press, 0, 2, t);
        At(g, GesturePhase.Drag, 3, 2, t);
        At(g, GesturePhase.Release, 3, 2, t);
        Assert.True(Edge(g, GesturePhase.ShiftPress));
        Assert.True(Edge(g, GesturePhase.AutoscrollTick));
        Assert.StartsWith("bb\n", session.GetSelectionText());
        Assert.True(Edge(g, GesturePhase.Drag, top: false));
        Assert.False(Edge(g, GesturePhase.AutoscrollTick, top: false));
        Assert.EndsWith("\nggg", session.GetSelectionText());
    }

    [Fact]
    public void ShiftDragStartsFreshWhenTheAppTracksTheMouse()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            session.WriteToScreen("\e[?1000h");
            Assert.True(session.IsMouseTracking);
            const ulong t = 1_000_000_000;
            At(g, GesturePhase.ShiftPress, 0, 0, t);
            At(g, GesturePhase.Drag, 5, 0, t);
            At(g, GesturePhase.Release, 5, 0, t);
            Assert.Equal("hello", session.GetSelectionText());
            At(g, GesturePhase.ShiftPress, 6, 0, t + 1);
            Assert.Null(session.GetSelectionText());
            At(g, GesturePhase.Drag, 11, 0, t + 2);
            Assert.Equal("world", session.GetSelectionText());
        }
    }

    [Theory]
    [InlineData(2, "world foo\nsecond")]
    [InlineData(3, "hello world foo\nsecond line here")]
    public void ShiftClickKeepsWordOrLineSelection(int clicks, string expected)
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            for (ulong i = 0; i < (ulong)clicks; i++)
            {
                Click(g, 8, 0, 1_000_000_000 + i * 100_000_000);
            }

            At(g, GesturePhase.ShiftPress, 2, 1, 2_000_000_000);
            Assert.Equal(expected, session.GetSelectionText());
        }
    }

    [Fact]
    public void ShiftClickUsesTheStartOfCommandOutputInsteadOfAnOlderClick()
    {
        using var session = new TerminalSession(40, 5, TerminalTheme.Default);
        using var g = new SelectionGesture(session);
        session.WriteToScreen("\e]133;A\a$ \e]133;B\als\r\n\e]133;C\aa.txt\r\nb.txt\r\n\e]133;D;0\a\e]133;A\a$ ");
        Click(g, 2, 0, 1_000_000_000);
        Assert.True(session.SelectOutput(session.CommandInView()!));
        At(g, GesturePhase.ShiftPress, 2, 2, 2_000_000_000);
        Assert.Equal("a.txt\nb.t", session.GetSelectionText());
    }

    [Fact]
    public void DragSelectsAcrossLines()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            At(g, GesturePhase.Press, 6, 0, 1_000_000_000);
            At(g, GesturePhase.Drag, 4, 1, 1_000_000_000);
            At(g, GesturePhase.Release, 4, 1, 1_000_000_000);
            Assert.Equal("world foo\nseco", session.GetSelectionText());
        }
    }

    [Fact]
    public void DoubleClickSelectsWordTripleClickSelectsLine()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            const ulong t = 5_000_000_000;
            Click(g, 13, 1, t);
            Assert.Null(session.GetSelectionText());

            Click(g, 13, 1, t + 100_000_000);
            Assert.Equal("here", session.GetSelectionText());

            Click(g, 13, 1, t + 200_000_000);
            Assert.Equal("second line here", session.GetSelectionText());
        }
    }

    [Fact]
    public void TripleClickKeepsTheLinesIndentation()
    {
        var session = new TerminalSession(40, 5, TerminalTheme.Default);
        session.WriteToScreen("if x:\r\n    return y");
        using (session)
        using (var g = new SelectionGesture(session))
        {
            const ulong t = 7_000_000_000;
            for (var i = 0ul; i < 3; i++)
            {
                Click(g, 6, 1, t + i * 100_000_000);
            }

            Assert.Equal("    return y", session.GetSelectionText());
        }
    }

    [Fact]
    public void SlowSecondClickDoesNotSelectWord()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            const ulong t = 5_000_000_000;
            Click(g, 13, 1, t);
            Click(g, 13, 1, t + (ulong)(SelectionGesture.RepeatInterval.Ticks * 100) + 1);
            Assert.Null(session.GetSelectionText());
        }
    }

    [Fact]
    public void PlainClickClearsSelection()
    {
        var (session, g) = Create();
        using (session)
        using (g)
        {
            // A cell joins a drag selection once the pointer passes its midpoint; At()
            // points near each cell's left edge, so ending in column 5 selects columns 0-4.
            At(g, GesturePhase.Press, 0, 0, 1_000_000_000);
            At(g, GesturePhase.Drag, 5, 0, 1_000_000_000);
            At(g, GesturePhase.Release, 5, 0, 1_000_000_000);
            Assert.Equal("hello", session.GetSelectionText());

            Click(g, 2, 2, 9_000_000_000);
            Assert.Null(session.GetSelectionText());
        }
    }
}
