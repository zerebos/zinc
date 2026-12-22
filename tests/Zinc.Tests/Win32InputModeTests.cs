using System.Text;
using Zinc.Pty;

namespace Zinc.Tests;

public class Win32InputModeTests
{
    [Theory]
    [InlineData("\e[c\e[?1004h\e[?9001h", true)] // what ConPTY sends when it starts
    [InlineData("\e[?1004l\e[?9001l", false)]
    [InlineData("\e[?9001h text \e[?9001l", false)] // the last change wins
    [InlineData("plain output", null)]
    [InlineData("\e[?9001", null)] // cut off at the end of a read
    [InlineData("\e[?9001h text \e[?9001", true)] // a cut-off sequence after a change doesn't hide it
    [InlineData("\e[?9001h text \e[?9001;1004h", true)]
    [InlineData("\e[?9001l text \e[?9001;1004h", false)] // ConPTY sends `?9001` on its own, so a sequence that sets it with other modes is skipped
    public void FindsWhereConptyTurnsTheModeOnOrOff(string output, bool? expected) =>
        Assert.Equal(expected, Win32InputMode.FindChange(Encoding.UTF8.GetBytes(output)));

    [Fact]
    public void EscapeBecomesAPressAndReleaseOfTheEscapeKey() =>
        Assert.Equal("\e[27;1;27;1;0;1_\e[27;1;27;0;0;1_", Text(Win32InputMode.EncodeKey("\e"u8)));

    [Fact]
    public void AltEscapeBecomesTwoEscapePresses() =>
        Assert.Equal("\e[27;1;27;1;0;1_\e[27;1;27;0;0;1_\e[27;1;27;1;0;1_\e[27;1;27;0;0;1_", Text(Win32InputMode.EncodeKey("\e\e"u8)));

    [Fact]
    public void AltBackspaceIsWrappedInAltPresses() =>
        Assert.Equal("\e[18;56;0;1;2;1_\e[8;14;8;1;2;1_\e[8;14;8;0;2;1_\e[18;56;0;0;0;1_", Text(Win32InputMode.EncodeKey("\e\x7f"u8)));

    [Fact]
    public void AltWithACharacterUsesTheKeyThatTypesIt()
    {
        // ESC x is Alt+x. The key's character stays x, and Alt is held around it.
        var records = Text(Win32InputMode.EncodeKey("\ex"u8));
        Assert.StartsWith("\e[18;56;0;1;2;1_", records);
        Assert.Contains(";120;1;", records);
        Assert.EndsWith("\e[18;56;0;0;0;1_", records);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("\e[A")] // complete sequences parse the same in either mode
    [InlineData("\e[13;2~")] // Shift+F3, which Ghostty encodes this way instead of as CSI 1;2R
    [InlineData("\e\x01")] // Ctrl+Alt+A
    [InlineData("\eé")]
    public void OtherInputGoesAsItIs(string input) =>
        Assert.Null(Win32InputMode.EncodeKey(Encoding.UTF8.GetBytes(input)));

    [Fact]
    public void AKittyGraphicsReplyBecomesAPressAndAReleasePerCharacter()
    {
        var records = Text(Win32InputMode.EncodeReply("\e_Gi=1;OK\e\\"u8));
        Assert.StartsWith("\e[0;0;27;1;0;1_\e[0;0;27;0;0;1_\e[0;0;95;1;0;1_", records);
        Assert.EndsWith("\e[0;0;92;1;0;1_\e[0;0;92;0;0;1_", records);
    }

    [Theory]
    [InlineData("\e[5;7R")] // ConPTY passes cursor position reports through once it has had a record
    [InlineData("\e[?62;22c")]
    [InlineData("\eP>|zinc\e\\")]
    public void OtherRepliesGoAsTheyAre(string reply) =>
        Assert.Null(Win32InputMode.EncodeReply(Encoding.UTF8.GetBytes(reply)));

    private static string Text(byte[]? bytes) => Encoding.ASCII.GetString(Assert.IsType<byte[]>(bytes));
}
