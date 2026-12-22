using System.Runtime.InteropServices;
using System.Text;

namespace Zinc.Pty;

/// <summary>
/// ConPTY's win32 input mode, which ConPTY asks the terminal for with <c>CSI ? 9001 h</c> when it starts. In this mode
/// a terminal may send a key as a console input record, <c>CSI Vk ; Sc ; Uc ; Kd ; Cs ; Rc _</c>, instead of as VT
/// input. A program that reads console records gets its keys as records from libghostty's encoder
/// (<c>TerminalSession.EncodeKeyPress</c>). Everything else goes as ordinary VT input, and this class turns it into
/// records only where ConPTY would misread it otherwise.
/// </summary>
/// <remarks>
/// <para>ConPTY reads a cursor position report (<c>CSI row ; col R</c>) as F3 with modifiers, because xterm encodes
/// those keys the same way, unless it has had at least one record from the terminal. So <see cref="ConPty"/> sends
/// <see cref="Prime"/>, a key release with no key, as soon as ConPTY turns the mode on. After that ConPTY passes cursor
/// position reports through to the program as text.</para>
/// <para>Once ConPTY has had a record, it also holds back input that ends partway through an escape sequence, because
/// it expects the rest in its next read. A lone Escape, or Alt with Escape or a key like <c>[</c> or <c>O</c>, would
/// then wait for the next key and merge with it. <see cref="EncodeKey"/> sends those keys as records.</para>
/// <para>ConPTY drops APC strings from the input of a program that doesn't read VT input, so a Kitty graphics reply goes
/// as a press and a release per character instead (<see cref="EncodeReply"/>).</para>
/// </remarks>
public static partial class Win32InputMode
{
    private const int ShiftPressed = 0x10, LeftCtrlPressed = 0x08, LeftAltPressed = 0x02;
    private const int VkBack = 0x08, VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkEscape = 0x1B;

    private static ReadOnlySpan<byte> ModePrefix => "\e[?9001"u8;

    /// <summary>A key release with no key, which ConPTY reads as a record and the program ignores.</summary>
    public static ReadOnlySpan<byte> Prime => "\e[0;0;0;0;0;1_"u8;

    /// <summary>
    /// Whether <paramref name="output"/> from ConPTY turns the mode on (true) or off (false), going by the last change
    /// in it, or null when it does neither.
    /// </summary>
    /// <remarks>
    /// A change split across two reads is missed. ConPTY turns the mode on in a small write of its own when it starts,
    /// which arrives in one read, and a missed change only leaves Zinc sending input as it did before the change.
    /// </remarks>
    public static bool? FindChange(ReadOnlySpan<byte> output)
    {
        // The last complete sequence, skipping one that's cut off at the end of the read or that names more modes.
        for (var end = output.Length; output[..end].LastIndexOf(ModePrefix) is var i and >= 0; end = i)
        {
            var final = i + ModePrefix.Length < output.Length ? output[i + ModePrefix.Length] : (byte)0;
            if (final is (byte)'h' or (byte)'l')
            {
                return final == 'h';
            }
        }

        return null;
    }

    /// <summary>
    /// The records for a key press that ConPTY would hold back in this mode (Escape, or Alt with Escape or an ASCII key).
    /// Apart from Alt+Escape, they are the same records ConPTY makes from that input itself. Null for any other input,
    /// which goes as it is.
    /// </summary>
    public static byte[]? EncodeKey(ReadOnlySpan<byte> input)
    {
        if (input is [0x1B])
        {
            return Records(VkEscape, '\e', 0);
        }

        if (input is [0x1B, 0x1B])
        {
            // Alt+Escape (or Ctrl+Alt+[, which sends the same bytes) goes as two Escape presses, because conhost drops an
            // Escape record with Alt held. A program that reads VT input still gets ESC ESC, and any other program gets
            // Escape twice.
            return [.. Records(VkEscape, '\e', 0), .. Records(VkEscape, '\e', 0)];
        }

        if (input is not [0x1B, var c and >= 0x20 and <= 0x7F])
        {
            return null;
        }

        if (c == 0x7F)
        {
            return Records(VkBack, '\b', LeftAltPressed); // Alt+Backspace, as ConPTY reads ESC DEL
        }

        // The key that types the character on the current layout. The high byte says which modifiers it needs.
        var scan = VkKeyScanW(c);
        if (scan == -1)
        {
            return null;
        }

        var needs = scan >> 8;
        var state = LeftAltPressed | ((needs & 1) != 0 ? ShiftPressed : 0) | ((needs & 2) != 0 ? LeftCtrlPressed : 0);
        return Records(scan & 0xFF, (char)c, state);
    }

    /// <summary>
    /// The records for a Kitty graphics reply (an APC string), which ConPTY would drop in this mode, as a press and a
    /// release per character. Null for any other reply, which goes as it is, because ConPTY passes those through.
    /// </summary>
    public static byte[]? EncodeReply(ReadOnlySpan<byte> reply)
    {
        if (reply is not [0x1B, (byte)'_', ..])
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (var c in Encoding.UTF8.GetString(reply))
        {
            text.Append($"\e[0;0;{(int)c};1;0;1_\e[0;0;{(int)c};0;0;1_");
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>A press and release of <paramref name="vk"/>, wrapped in presses and releases of the modifiers in <paramref name="state"/>, in ConPTY's order.</summary>
    private static byte[] Records(int vk, char c, int state)
    {
        var text = new StringBuilder();
        var held = 0;
        void Modifier(int modifierVk, int flag, bool down)
        {
            held = down ? held | flag : held & ~flag;
            Record(modifierVk, '\0', down, held);
        }

        void Record(int key, char ch, bool down, int keyState) =>
            text.Append($"\e[{key};{MapVirtualKeyW((uint)key, 0)};{(int)ch};{(down ? 1 : 0)};{keyState};1_");

        if ((state & ShiftPressed) != 0) Modifier(VkShift, ShiftPressed, true);
        if ((state & LeftAltPressed) != 0) Modifier(VkMenu, LeftAltPressed, true);
        if ((state & LeftCtrlPressed) != 0) Modifier(VkControl, LeftCtrlPressed, true);
        Record(vk, c, true, state);
        Record(vk, c, false, state);
        if ((state & LeftCtrlPressed) != 0) Modifier(VkControl, LeftCtrlPressed, false);
        if ((state & LeftAltPressed) != 0) Modifier(VkMenu, LeftAltPressed, false);
        if ((state & ShiftPressed) != 0) Modifier(VkShift, ShiftPressed, false);
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    [LibraryImport("user32.dll")]
    private static partial short VkKeyScanW(ushort ch);

    [LibraryImport("user32.dll")]
    private static partial uint MapVirtualKeyW(uint code, uint mapType);
}
