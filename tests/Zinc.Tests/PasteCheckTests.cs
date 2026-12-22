using Zinc.Terminal;

namespace Zinc.Tests;

public class PasteCheckTests
{
    [Theory]
    [InlineData("ls -la", false, PasteWarning.Auto, null)]
    [InlineData("rm -rf build\nmake", false, PasteWarning.Auto, PasteConcern.CouldRunCommands)]
    [InlineData("echo done\r", false, PasteWarning.Auto, PasteConcern.CouldRunCommands)] // one line, but it ends in Enter
    [InlineData("line one\nline two", true, PasteWarning.Auto, null)]                    // bracketed: the shell holds it
    [InlineData("line one\nline two", true, PasteWarning.Multiline, PasteConcern.MultipleLines)]
    [InlineData("line one\nline two", false, PasteWarning.Multiline, PasteConcern.CouldRunCommands)]
    [InlineData("line one\nline two", false, PasteWarning.Never, null)]
    public void MultilinePastesAskWhenTheSettingSaysSo(string text, bool bracketed, PasteWarning warning, PasteConcern? expected) =>
        Assert.Equal(expected, PasteCheck.Concern(text, bracketed, warning, warnLarge: true));

    [Fact]
    public void LargePastesAskWhenTurnedOn()
    {
        var big = new string('x', PasteCheck.LargeBytes + 1);
        Assert.Equal(PasteConcern.Large, PasteCheck.Concern(big, bracketed: true, PasteWarning.Auto, warnLarge: true));
        Assert.Null(PasteCheck.Concern(big, bracketed: true, PasteWarning.Auto, warnLarge: false));
        Assert.Null(PasteCheck.Concern(new string('x', PasteCheck.LargeBytes), bracketed: true, PasteWarning.Auto, warnLarge: true));
    }

    [Theory]
    [InlineData("one", 1)]
    [InlineData("one\ntwo", 2)]
    [InlineData("one\r\ntwo\r\n", 2)]
    [InlineData("one\n", 1)]
    public void CountsLines(string text, int lines) => Assert.Equal(lines, PasteCheck.Lines(text));

    [Theory]
    [InlineData("one\r\ntwo\r\n", false, "one\rtwo\r")]                        // one Enter per line, not two
    [InlineData("one\ntwo", false, "one\rtwo")]
    [InlineData("one\rtwo", false, "one\rtwo")]                                  // a lone CR stays
    [InlineData("one\r\ntwo\r\n", true, "\e[200~one\ntwo\n\e[201~")]
    [InlineData("tab\there\e", true, "\e[200~tab\there \e[201~")]               // ESC still becomes a space
    public void PastesEndEachLineOnce(string text, bool bracketed, string expected) =>
        Assert.Equal(expected, System.Text.Encoding.UTF8.GetString(TerminalSession.EncodePaste(text, bracketed)));

    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void PreviewMarksOnlyOmittedLines(string separator)
    {
        var first = string.Join(separator, Enumerable.Repeat("x", 24));
        Assert.Null(PasteCheck.Preview(first + separator, 24).Note);
        var preview = PasteCheck.Preview(first + separator + "last", 24);
        Assert.Equal("Showing the first 24 of 25 lines.", preview.Note);
        Assert.Equal(string.Join('\n', Enumerable.Repeat("x", 24)), preview.Text);
    }

    [Fact]
    public void ShortClipboardPreviewKeepsWholeCharacters()
    {
        var preview = PasteCheck.Preview("one\U0001F600two", 6, 4);
        Assert.Equal("one", preview.Text);
        Assert.NotNull(preview.Note);
    }

    [Fact]
    public void LargeTitleShowsTheActualUtf8Size()
    {
        var text = new string('x', 5119) + "\u00e9";
        Assert.Equal($"Paste {5121:N0} bytes?", PasteCheck.LargeTitle(text));
    }

    [Fact]
    public void TheSettingsReadBack()
    {
        var config = ConfigFile.Parse("[terminal]\npaste-warning = \"multiline\"\nlarge-paste-warning = false\ncopy-on-select = true\nword-boundaries = \" ,\"\n\n[window]\nfocus-follows-mouse = true\n");
        Assert.Empty(config.Warnings);
        var g = config.Global;
        Assert.Equal((PasteWarning.Multiline, false, true, " ,", true), (g.PasteWarning, g.LargePasteWarning, g.CopyOnSelect, g.WordBoundaries, g.FocusFollowsMouse));
    }
}
