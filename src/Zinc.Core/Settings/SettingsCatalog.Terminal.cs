namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the Terminal section, in the order the window shows them.</summary>
    private static SettingDef[] TerminalSettings() =>
    [
        new("terminal", "Shell", "terminal.shell-integration", "Shell integration",
            "Jump between prompts and copy a command's output in PowerShell, bash, zsh, cmd, and Elvish (including shells in WSL). Applies to new tabs.",
            SettingKind.Choice)
            {
                Choices = [new("On", "auto"), new("Off", "off")],
                Binding = Bind.Enum<ShellIntegrationMode>((c, v) => c with { ShellIntegration = v }),
            },
        new("terminal", "Shell", "terminal.command-marks", "Command marks", "Marks command output with a bar in the margin. Requires shell integration.", SettingKind.Choice)
            {
                Choices = [new("Failed commands", "failures"), new("Every command", "all"), new("None", "none")],
                Binding = Bind.Enum<CommandMarks>((c, v) => c with { CommandMarks = v }),
            },
        new("terminal", "Shell", "terminal.close-on-exit", "When the program ends", "", SettingKind.Choice)
            {
                Choices =
                [
                    new("Close on success", "success", "If the program fails, the tab stays open until you press a key."),
                    new("Always close", "always"),
                    new("Keep the tab open", "never", "Press any key to close the tab."),
                ],
                Binding = Bind.Enum<CloseOnExit>((c, v) => c with { CloseOnExit = v }),
            },
        new("terminal", "Shell", "terminal.reload-environment", "Refresh environment variables",
            "New tabs pick up changes to PATH and other Windows environment variables without restarting Zinc.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.ReloadEnvironment, (c, v) => c with { ReloadEnvironment = v }) },
        new("terminal", "Shell", "terminal.program-titles", "Program tab titles",
            "Lets programs set their own tab title, even when \"Shell tab titles\" is on.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.ProgramTitles, (c, v) => c with { ProgramTitles = v }) },
        new("terminal", "Shell", "terminal.shell-titles", "Shell tab titles",
            "Shows the current folder at the prompt and the command while it runs. Requires shell integration.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.ShellTitles, (c, v) => c with { ShellTitles = v }) },
        new("terminal", "Scrollback", "terminal.scrollback-lines", "Scrollback lines", "Lowering this limit discards the oldest lines when the terminal next receives output.", SettingKind.Number)
        {
            Minimum = 0, Maximum = Config.MaxScrollbackLines, Step = 1000,
            Binding = Bind.Number(c => c.ScrollbackLines, (c, v) => c with { ScrollbackLines = (int)v }, whole: true),
        },
        new("terminal", "Mouse", "terminal.mouse-pointer", "Pointer over text", "", SettingKind.Choice)
            {
                Choices = [new("Arrow", "arrow"), new("I-beam", "text")],
                Binding = Bind.Custom((c, v) => v switch
                {
                    "arrow" => c with { TextPointer = false },
                    "text" => c with { TextPointer = true },
                    _ => null,
                }, [Accepts.Choices]),
            },
        new("terminal", "Mouse", "terminal.word-boundaries", "Word boundaries",
            "Double-click selects a word up to one of these characters, a space, or a tab. Leave this blank to use the characters shown.", SettingKind.Text)
            {
                Placeholder = "'\"│`|:;,()[]{}<>$", DefaultText = "Zinc's own set",
                // Empty means the built-in set, so it's accepted too.
                Binding = Bind.Custom((c, v) => v is string s ? c with { WordBoundaries = s.Length > 0 ? s : null } : null, [Accepts.Text()]),
            },
        new("terminal", "Mouse", "terminal.click-to-move", "Click to move the cursor",
            "Click anywhere in the command you're typing to move the cursor there. Requires shell integration.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.ClickToMove, (c, v) => c with { ClickToMove = v }) },
        new("terminal", "Mouse", "terminal.right-click", "Right-click", "Shift+F10 or the Menu key always opens the context menu.",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Context menu", "menu"),
                    new("Copy or paste", "copy-paste", "Copies the selection or pastes if nothing is selected."),
                    new("Paste", "paste"),
                ],
                Binding = Bind.Enum<RightClick>((c, v) => c with { RightClick = v }),
            },
        new("terminal", "Mouse", "terminal.link-click", "Open links with", "",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Ctrl+click", "ctrl", "Holding Ctrl underlines the links."),
                    new("Alt+click", "alt", "Holding Alt underlines the links."),
                    new("Single click", "click", "Drag across a link to select it. Programs that capture the mouse still get the click."),
                ],
                Binding = Bind.Enum<LinkClick>((c, v) => c with { LinkClick = v }),
            },
        new("terminal", "Mouse", "terminal.middle-click-paste", "Paste on middle-click",
            "Programs that capture the mouse handle the click instead.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.MiddleClickPaste, (c, v) => c with { MiddleClickPaste = v }) },
        new("terminal", "Mouse", "window.focus-follows-mouse", "Focus follows mouse",
            "Moving the pointer into a pane gives it keyboard focus.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.FocusFollowsMouse, (c, v) => c with { FocusFollowsMouse = v }) },
        new("terminal", "Clipboard", "terminal.copy-on-select", "Copy on select",
            "Text stays selected after it's copied.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.CopyOnSelect, (c, v) => c with { CopyOnSelect = v }) },
        new("terminal", "Clipboard", "terminal.copy-formatting", "Copy with formatting",
            "Includes colors and text styles when you paste into apps that support them.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.CopyFormatting, (c, v) => c with { CopyFormatting = v }) },
        new("terminal", "Clipboard", "terminal.paste-warning", "Multiline paste warning", "",
            SettingKind.Choice)
            {
                Binding = Bind.Enum<Terminal.PasteWarning>((c, v) => c with { PasteWarning = v }),
                Choices =
                [
                    new("Automatic", "auto", "Asks before pasting text with a line break unless the program has enabled bracketed paste."),
                    new("Always", "multiline", "Asks before pasting text with a line break, even if it's only at the end."),
                    new("Never", "never", "You may still see a warning for pastes over 5 KB if \"Large paste warning\" is on."),
                ],
            },
        new("terminal", "Clipboard", "terminal.large-paste-warning", "Large paste warning", "Asks before pasting more than 5 KB.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.LargePasteWarning, (c, v) => c with { LargePasteWarning = v }) },
        new("terminal", "Clipboard", "terminal.clipboard-write", "Write to clipboard",
            "Allow programs like tmux and Neovim to copy text to your clipboard using OSC 52, even over SSH.", SettingKind.Toggle)
            {
                // true or false, or "allow" or "deny" as the read setting takes them.
                Binding = Bind.Custom((c, v) => v switch
                {
                    true or "allow" => c with { ClipboardWrite = true },
                    false or "deny" => c with { ClipboardWrite = false },
                    _ => null,
                }, [Accepts.Bool], c => c.ClipboardWrite),
            },
        new("terminal", "Clipboard", "terminal.clipboard-read", "Read from clipboard",
            "Programs can request the contents of your clipboard using OSC 52. This includes programs running on remote machines.", SettingKind.Choice)
            {
                Choices =
                [
                    new("Ask each time", "ask", "Zinc asks whether to let the program read the clipboard once, for the tab, or not at all."),
                    new("Allow", "allow"),
                    new("Deny", "deny"),
                ],
                // "ask", "allow" or "deny", or true and false for the last two.
                Binding = Bind.Custom((c, v) => v switch
                {
                    true => c with { ClipboardRead = ClipboardAccess.Allow },
                    false => c with { ClipboardRead = ClipboardAccess.Deny },
                    string s when Config.TryMode<ClipboardAccess>(s, out var access) => c with { ClipboardRead = access },
                    _ => null,
                }, [Accepts.Choices]),
            },
        new("terminal", "Bell", "terminal.bell", "Bell alerts", "",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Tab dot", "attention", "Shows a dot on an unfocused tab. The taskbar button also flashes if Zinc is in the background."),
                    new("Flash the pane", "flash", "Also shows a dot on an unfocused tab and flashes the taskbar button if Zinc is in the background."),
                    new("None", "none", "Turns off visual alerts. \"Bell sound\" still works."),
                ],
                Binding = Bind.Enum<BellMode>((c, v) => c with { Bell = v }),
            },
        new("terminal", "Bell", "terminal.bell-sound", "Bell sound", "Plays the Windows default sound even when \"Bell alerts\" is set to \"None\".", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.BellSound, (c, v) => c with { BellSound = v }) },
        new("terminal", "Bell", "terminal.screen-flash-bell", "Visual bell",
            "Treat screen flashes from programs like Git Bash as a bell. The same alert and sound settings apply.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ScreenFlashBell, (c, v) => c with { ScreenFlashBell = v }) },
        new("terminal", "Command line", "cli.remote-control", "Remote control",
            "Any program running under your account can use `zn` to open, arrange, and close tabs, read their contents, and send keystrokes.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.RemoteControl, (c, v) => c with { RemoteControl = v }) },
        new("terminal", "Command line", "cli.path", "Use zn in other terminals",
            "Adds `zn` to your PATH for new shells. You can always use `zn` in Zinc.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ZnOnPath, (c, v) => c with { ZnOnPath = v }) },
        new("terminal", "Troubleshooting", "terminal.input-method", "Input methods",
            "Use Windows input methods (IME) to type in languages like Japanese, Chinese, and Korean. Turn this off if keystrokes behave unexpectedly.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.InputMethod, (c, v) => c with { InputMethod = v }) },
        new("terminal", "Troubleshooting", "window.low-latency-drawing", "Low-latency drawing",
            "Shows typed characters about one frame sooner. Turn this off if text looks wrong or stops updating. Applies to new terminals.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.LowLatencyDrawing, (c, v) => c with { LowLatencyDrawing = v }) },
        new("terminal", "Troubleshooting", "window.free-hidden-memory", "Free graphics memory when hidden",
            "Applies to hidden tabs, minimized windows, and the hidden quick terminal. Turn this off if switching tabs causes a flash. Requires \"Low-latency drawing\".",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.FreeHiddenMemory, (c, v) => c with { FreeHiddenMemory = v }) },
        new("terminal", "Troubleshooting", "window.free-hidden-after", "Free memory after",
            "Enter a delay in seconds or include a unit (like `45s` or `2m`).", SettingKind.Text)
            {
                Placeholder = "60", NumbersAsNumbers = true,
                Binding = Bind.Custom(
                    (c, v) => Bind.AsText(v) is { } s && Config.TryDuration(s, out var d) && d >= TimeSpan.FromSeconds(1)
                        ? c with { FreeHiddenAfter = d }
                        : null,
                    [Accepts.Number(1, null), Accepts.Text()],
                    c => Bind.Tidy(c.FreeHiddenAfter.TotalSeconds)),
            },
        new("terminal", "Troubleshooting", "window.software-rendering", "Software rendering",
            "Uses the CPU instead of the GPU. This can be slower, but may fix display issues in virtual machines or over Remote Desktop. Applies to new terminals.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.SoftwareRendering, (c, v) => c with { SoftwareRendering = v }) },
    ];
}
