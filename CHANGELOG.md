# Changelog

Versions like `0.1.0-dev.198` are test builds from before Zinc's first stable release. The last number is the commit count at the time of the build.

## Unreleased

## 0.1.2 (2026-12-22)

You can now select a column of text, extend a selection with `Shift`, and scroll through long output without letting go of the mouse. Zinc's terminal engine got an update, and Settings got a "slight" revamp.

### New

- Drag past the top or bottom of a pane to scroll while selecting text.
- Hold `Shift` and click or drag to move the end of a selection.
- Hold `Alt` and drag to select a rectangle (like a column in a table).

### Changed

- Press `Ctrl+Enter` to confirm a paste when Zinc warns that commands may run immediately.
- With low-latency drawing enabled, Zinc used about 7 MB less memory and 65 fewer threads on our NVIDIA test system.
- The command palette remembers recent commands even if you rename a profile. This update clears the old list once.
- The tab switcher now finds tabs by folder even while a command is running.
- Editors that use Zinc's config schema can now show what each option does when suggesting values.
- Reworked the descriptions throughout Settings and the help and error messages in `zn`.
- Settings search now finds options like "Reopen windows" and "Start fresh" regardless of which one is selected.
- Moved startup, Windows integration, and settings backups to General. Command line, rendering, and troubleshooting are now under Advanced.
- Right-click a profile setting to jump to the setting it inherits from.
- Open a shader directly from its compilation error or change an unavailable quick terminal shortcut from the notice.
- Updated libghostty-vt to 1.1.0.
- Commands that only clear the screen (like `clear` on Fedora) no longer move its contents into scrollback. `Ctrl+L` at the prompt still does.

### Fixed

- Fixed a clipboard permission issue where copying something while the prompt was open could send the new text to the requesting program.
- Paste warnings now tell you when the preview only shows part of the text.
- Reopening Welcome no longer overwrites custom tab layouts or notification settings you haven't changed.
- Zinc now checks for running commands in the quick terminal before quitting (even when it’s hidden).
- Fixed shortcuts like `Shift+Enter` and `Ctrl+Space` in PowerShell, cmd, and other Windows console programs. `Alt+Escape` now does nothing in those programs.
- Programs that request key releases through the Kitty keyboard protocol now get them for keys like `A` and `Ctrl+A`.
- Triple-clicking a line now includes its indentation in the selection.
- Narrowing a pane in Bash no longer duplicates the start of a command that wraps onto a second line.
- Emoji with skin tone modifiers now take up two cells, keeping the text that follows aligned with the Windows console.
- Copy with formatting now preserves non-ASCII characters in links. Only web, email, and file links stay clickable.

## 0.1.1 (2026-12-14)

### Changed

- Memory reports now list the graphics adapter, GPU memory used by Zinc, window sizes and scaling, uptime, and a process tree.
- `Settings > About > Memory` now shows how much memory Zinc used before you opened Settings.
- Added memory tracking to the debug log.

### Fixed

- Fixed a memory leak when closing windows and panes (about 20 MB per Settings window).
- When Zinc is the default terminal, console programs launched outside Zinc now open in the foreground.
- The "Default terminal app" switch now updates when you change the default in Windows Settings.
- Settings search now finds shell discovery options, the default terminal and profile settings, environment variables, and cards on the About page.
- Removed duplicate "Profiles" headings from search results.
- Zinc no longer retries every two seconds when Windows rejects its jump list.

## 0.1.0 (2026-12-08)

Zinc's first stable release is here! Thank you to everyone who tried the previews, reported bugs, and helped get Zinc to this point.

If you're trying Zinc for the first time, press `Alt+Shift+Plus` to split your workspace, then `Ctrl+Shift+T` to open a tab. See where it opened? Each pane gets its own tabs, so you can keep a build in sight on one side while you switch between shells on the other.

### Upgrade notes

- Workspaces now default to the sidebar and panes default to Cards. To get the preview layout back, choose "Along the top" in `Settings > Layout > Workspaces > Workspaces`, Compact in `Settings > Layout > Panes > Pane style`, and Standard in `Settings > Appearance > Colors > Pane headers`.
- If you haven't picked a color scheme, Zinc now switches between Lit Cell and Lit Cell Light. To keep the dark scheme, choose Lit Cell in `Settings > Appearance > Colors > Color scheme`.
- Removed Zenbones Light as a duplicate. If you used it, switch to Zenbones to keep the same colors.
- Visual Studio shell discovery is now opt-in and includes Build Tools. To keep those profiles, turn on `Settings > Profiles > Find shells on this PC > Visual Studio developer shells`.

### New

- Added an ARM64 installer and portable zip for Windows on Arm. (The ARM64 build has had much less testing than x64.)
- Animated images now play through the Kitty graphics protocol. Try opening a GIF with `kitten icat` to see it in action.

### Changed

- The installed app starts about 0.6 seconds faster, but the installer grew by about 10 MB.
- Zinc now processes large volumes of output 2 to nearly 4 times faster with `libghostty-vt 1.0.1`. Filling the scrollback no longer slows it down.
- `Ctrl+L` at the prompt now moves the screen into scrollback, command marks included. Commands that explicitly clear scrollback still clear it.
- Added about 580 color schemes and updated several others, including GitHub and TokyoNight.
- Color scheme pairs now follow the light or dark mode you select in Zinc.

### Fixed

- Fixed a crash when the cursor was on a line that scrolled out of history.
- Fixed a crash when narrowing a pane split a wide character (like an emoji).
- Hidden terminals no longer tie up a CPU core while a build or log keeps running.
- WSL profiles now respect their starting folder. Tabs and splits open the right folder even if WSL mounts Windows drives somewhere other than `/mnt`.
- Fixed extra line breaks when pasting multiple lines.
- Fixed selection and copying of wide characters, lost accents after resizing, and missing Nerd Font icons.
- Fixed a flash when opening a window.
- Fixed flickering and stale tab titles. Like commands, titles set by programs now appear after 0.3 seconds.
- The new workspace page and command center now fit in smaller windows.
- Fixed an issue where Zinc could miss commands typed before the OSH prompt finished drawing.
- Command marks no longer show over full-screen apps like `vim`.
- Fixed a layering issue where colored cell backgrounds could hide Kitty images with a negative z-index.
- Programs that track the mouse now get one update per cell instead of one per pixel.
- Windows programs now get a response when they ask for the cursor position or check for Kitty graphics support.
- Color scheme pairs now show both names in full. Deleting a scheme also clears the selection in any profile that used it.
- Zinc no longer offers `LICENSE.txt` as a color scheme.

## 0.1.0-pre.1 (2026-11-14)

### New

- New `config.toml` files include a `#:schema` line so compatible editors can suggest settings and flag mistakes as you type.

### Changed

- Zinc is now licensed under Apache-2.0. You'll find the license first in `Settings > About > Open-source software`.
- Moved the settings and action lists from the README to zincterminal.dev. New config files link directly to the reference.
- If `zn` doesn't recognize an action, it now points you to `Settings > Keyboard`.
- Reworded settings, command palette entries, notifications, and `zn` messages.
- Config warnings now quote what you entered and list the available choices when you pick an invalid one.
- Settings now uses a monospace font for values you'd type in `config.toml` (like `45s` or `~/.ssh/config`).
- Discovered SSH hosts now appear as "prod (SSH)" instead of "SSH - prod". Saved workspaces still find them.

### Fixed

- Duplicating a workspace named "api 2" now gives you "api 3" instead of "api 2 2".
- Fixed an issue where resizing a window with a long pane title could freeze terminal output or push the tab controls out of view.

## 0.1.0-dev.428 (2026-10-22)

### New

- Panes now slide into place when you split, close, maximize, restore, or move them. Turn off `Settings > Layout > Panes > Pane animations` to skip the animations. Zinc also respects "Animation effects" in Windows Settings.

### Changed

- Reworded several setting descriptions.
- Quick commands like `ls` no longer flash in tab titles, pane headers, or the title bar. Commands appear after 0.3 seconds. Titles set by programs still appear immediately.

### Fixed

- Animated shaders no longer keep the GPU busy after you dismiss the quick terminal or minimize a window. Both now follow the same memory settings as background tabs.
- Fixed a startup error that could cause a pane to skip a frame.
- Opening a tab or split from a menu no longer briefly returns focus to the previous pane.
- Fixed an issue where maximizing a pane from the command palette in the quick terminal immediately restored it.
- Dragging a pane or tab between windows no longer makes them fight over focus. The window you drop it on stays active.
- Fixed duplicate prompts when narrowing a pane with a full-width prompt (like a Powerlevel10k frame). In Bash, only the last line gets redrawn.
- Command marks no longer disappear after you exit a full-screen app like `vim`.
- Settings search now finds "Pane style", "Programs using the clipboard", and "Background, text, cursor, and selection".
- Fixed flickering when moving the pointer over apps that draw the screen as one image (like `terminal-browser`).
- The title bar and tab switcher no longer show the same folder twice.
- Hover over a shortened config key in Settings to see the full key.
- Made the prompt in the Settings preview easier to read with light color schemes.

## 0.1.0-dev.393 (2026-10-15)

You can now move a whole pane, tabs and all! Drag the empty part of a pane's header outside Zinc to give it a window of its own.

### New

- Added Cards in `Settings > Layout > Panes > Pane style`. Each pane gets a header and a little space around it, with a ring around the focused pane. Compact is still the default. You can also adjust the spacing and focus indicator separately.
- Drop a pane on another pane's edge to split, on its header or center to combine their tabs, or on the title bar for a new workspace. If it's the only pane in a workspace, the workspace goes with it.
- Double-click a pane header to maximize it. The other panes keep running. Double-click again or focus another pane to bring them back.
- Added "Maximize pane" and "Close pane" to the command palette. You can also bind `maximize-pane` and `close-pane` to keys. Closing a pane closes all its tabs.
- Right-click a tab and choose "Rename tab" to give it a name of its own.
- Customize pane header colors per profile in `Settings > Appearance > Colors > Pane headers`. Unfocused headers dim along with their panes.
- Choose when to show the split, maximize, and menu buttons in `Settings > Layout > Panes > Header buttons`. Headers with buttons also show program progress.
- If a program exits with an error and its tab stays open in the background, the tab gets a red dot. Zinc also flashes in the taskbar if you're in another app. "Next tab needing attention" takes you there first.

### Changed

- When tabs run out of room, inactive tabs shrink to icons, then fold into a menu. To always use the menu, choose "A menu" in `Settings > Layout > Panes > Show pane tabs as`.
- Renamed "Pane tab strip" to "Pane headers" in `Settings > Layout > Panes`. Choose "Automatic" to show headers once you split a workspace or "Never" to hide them entirely. In `config.toml`, use `pane-headers` under `[window]`. The old `pane-tab-strip` key still works.
- A pane with one tab now shows its title in the header. Long paths shorten from the left so you can still see the folder you're in.
- Dropping a tab anywhere on a pane's header now adds it to that pane.
- Zinc now asks before closing multiple tabs, even if no commands are running. Turning off `Settings > Layout > Closing > Ask before closing` also disables the warning about running commands.

### Fixed

- You can now reopen a workspace after closing its last tab or pane.
- The quick terminal no longer accepts dropped tabs or panes. You can still drop files to paste their paths.
- Fixed a "Not in this workspace" error when closing a tab with its close button.

## 0.1.0-dev.344 (2026-10-10)

### New

- Use "Copy with formatting" from the right-click menu or command palette to keep your terminal's colors, font, and styling when pasting into a document or email. Turn on `Settings > Terminal > Clipboard > Copy with formatting` to do this every time.
- With Clink installed, Zinc now gets the exact command and exit code from `cmd`, so failed commands get a red bar. This also works with prompt themes like `oh-my-posh` and `starship`.
- Back up your settings, color schemes, shaders, and open windows to a zip file from `Settings > About`. You can import it on another PC, too. Zinc backs up your current settings before importing so you can undo the change.

### Changed

- With "Tabs inside panes" off, `Settings > Keyboard` now distinguishes "New workspace" from "New workspace with a profile" (`Ctrl+Shift+T`). Folder options that only apply to splits now say so.

### Fixed

- Opening `cmd` from WSL now translates Windows paths (like `/mnt/c/src` to `C:\src`). For Linux-only folders, `cmd` starts in its profile's folder.
- If the shell never reported its folder and the starting folder was deleted, duplicating the tab now uses the profile's folder.
- Fixed folder detection for WSL distros with a custom hostname when launched through another shell or a launcher like `ubuntu.exe`.
- In zsh, the tab now shows your folder again as soon as you exit an `ssh` session.

## 0.1.0-dev.330 (2026-10-07)

### Upgrade notes

- With shell integration, new tabs and splits now start in your current folder. If you've set a workspace folder, new tabs still start there. To go back, choose "In the profile's folder" in `Settings > Layout > Panes > New tabs and splits start`.

### New

- Added font ligatures. Try turning on `Settings > Appearance > Font > Ligatures` with Cascadia Code, JetBrains Mono, or Fira Code. You'll see combinations like `=>` and `!=` drawn as one symbol, but each character still gets its own cell.
- "Duplicate workspace" now copies the whole layout, including splits, tabs, and each shell's current folder. It also keeps the workspace name, icon, color, and folder.

### Changed

- Duplicating a tab or pane now opens the copy in the shell's current folder.
- With "Tabs inside panes" off, "New tab" is now called "New workspace" in menus, Settings, and the command palette.
- Renamed `tab-groups` to `pane-tabs` and `group-tab-strip` to `pane-tab-strip` under `[window]` in `config.toml`.
- Renamed `unfocused-split-opacity` to `unfocused-pane-opacity` and `unfocused-split-fill` to `unfocused-pane-fill`. All four old names still work.

### Fixed

- Zinc no longer mistakes a remote folder for a local one over SSH. New tabs, splits, and reopened tabs use the folder you ran `ssh` from. The tab shows the title set by the remote shell.

## 0.1.0-dev.318 (2026-10-05)

### Upgrade notes

- Right-clicking in the terminal now opens a menu. To bring back the previous behavior, choose "Copy or paste" in `Settings > Terminal > Mouse > Right-click`. You can also choose "Paste".

### New

- Press `Shift+F10` or the Menu key to open the right-click menu at the cursor. It shows the shortcut for each action.
- Right-click a link to open or copy it. With shell integration, right-click a command to copy it, select its output, or copy the output.
- Added shell integration for `cmd`. You can jump between prompts, copy command output, and see commands in the command center. Tabs follow your current folder, too. Failed commands don't get a red bar because `cmd` can't report exit codes.
- Added shell integration for Elvish and OSH (Oils) in WSL, including exit codes and folder tracking. Your `rc.elv` still runs first.
- Choose separate weights for regular and bold text in `Settings > Appearance > Font`. Zinc uses the closest weight available.
- Pick fallback fonts for missing characters (like icons or Japanese text) in `Settings > Appearance > Font`. Zinc tries them in order before asking Windows to pick one.

### Fixed

- Shell integration now works in PowerShell profiles that run a command and stay open (like Developer PowerShell for Visual Studio).
- Setting `PROMPT_COMMAND` in `.bashrc` no longer breaks shell integration in Git Bash or MSYS2 Bash.

## 0.1.0-dev.306 (2026-10-05)

### New

- New tabs pick up environment changes. If an installer adds a program to `PATH`, you can use it in a new tab without restarting Zinc. Toggle this in `Settings > Terminal > Shell > Pick up environment changes`.
- Set environment variables for all profiles in `Settings > Terminal > Shell` or for individual profiles on their settings pages. In `config.toml`, use `[environment]`. Values can reference other variables (like `%PATH%`). An empty value removes a variable.
- Open folders and drives in Zinc from File Explorer's right-click menu. Enable it in `Settings > Layout > When you come back`.
- In `Settings > Terminal > Mouse`, choose whether to open links with `Ctrl+click`, `Alt+click`, or a plain click. You can also turn on "Middle-click pastes".
- Long commands that finish out of view can now play the Windows notification sound or beep (`Settings > Notifications > Sound`).
- Turn off the warning about closing or quitting while a command is running in `Settings > Layout > Closing`.
- Choose how far the keyboard shortcuts move a pane divider in `Settings > Layout > Panes > Resize step`.
- Adjust line height in pixels or as a percentage in `Settings > Appearance > Font`. Box-drawing characters still line up.
- Turn on "Match 256 colors to the scheme" in `Settings > Appearance > Colors` to use shades from your color scheme for the extended palette.

### Changed

- Click a heading in Settings (like "Profiles" in "Profiles > PowerShell") to go back to that page. The back arrow works, too.
- As you narrow the Settings window, the sidebar shrinks to icons and then to a menu button.
- Settings now uses the standard Windows text styles.
- The page indicator in the welcome window now slides between pages.
- Workspace colors now appear in a grid like workspace icons. Screen readers announce the selected color.
- Buttons now name the action (like "Delete profile"). Key sequences use the same format throughout Zinc (`Ctrl+A > C`), and settings refer to each other by name.
- When an update is ready, choose "Restart Zinc" or "Install when I quit". Zinc always installs pending updates when you quit.
- Tab tooltips, screen readers, and the tab switcher now explain what each dot means (like "failed (exit 1)").
- Command notifications now include the result, where the command ran, and how long it took.

### Fixed

- Screen reader users can now select workspaces in the sidebar and tabs in a pane.
- Arrow keys now move between workspace icons and colors without closing the menu. Press `Enter` or `Space` to select one.
- Fixed an issue where increasing line height or narrowing Settings could cut off the first lines of the terminal preview.

## 0.1.0-dev.282 (2026-10-05)

### New

- Right-click Zinc on the taskbar for recent profiles and folders, a new window, the quick terminal, and Settings. You can also reopen closed workspaces and windows. The jump list uses your last active window.
- The same actions are available from the command line with `zinc --profile <id>`, `--folder <path>`, `--new-window`, `--quick-terminal`, `--settings`, `--reopen-workspace`, and `--reopen-window`.
- Browse and preview about 650 color schemes in `Settings > Appearance > Color scheme`. Search by name or filter by Dark, Light, or Yours. Click a scheme to preview it, click again to cancel, or choose "Use" to keep it.
- Browse built-in shaders and your own collections in `Settings > Appearance > Shaders > Edit shaders`. Add a folder to include its shaders in the library. Click a shader to preview it and check whether it compiles before adding it.

### Changed

- Input methods (IMEs) for Japanese, Chinese, Korean, and other languages are now on by default. If a key behaves unexpectedly, you can turn them off in `Settings > Terminal > Troubleshooting > Input methods`.
- Moved Settings search to the title bar. Press `Ctrl+F` or `F3` to search and `Esc` to clear it.
- Settings pages now use up to 1,000 pixels of horizontal space.
- Renamed "Window glass" to "Window background" and clarified the names of the tint settings.
- Reworded menus, notices, and command palette entries. The palette now distinguishes "Color scheme for this tab" from "Default color scheme".
- Tooltips now show your custom shortcuts.

### Fixed

- You can now return to the previous Settings section from search, a profile, or a color scheme.
- Settings search no longer leaves the previous section highlighted.

## 0.1.0-dev.254 (2026-10-04)

### Upgrade notes

- The quick terminal now opens as a single terminal without a title bar, frame, tabs, or workspaces. You can still split it into panes. Closing it just hides it, so your shells and scrollback will be there when you come back.

### New

- Added six shaders in `Settings > Appearance > Shaders > Add`. Try `scanlines`, `glow`, `cursor-glow`, or `phosphor` (in Lit Cell green) for a static effect. Only `crt` and `cursor-trail` keep animating when the terminal is idle.
- Once an update finishes downloading, you can read its release notes in `Settings > About`.

### Changed

- The quick terminal now opens in the center of the screen. Adjust how it fades and grows into place in `Settings > Quick terminal > Animation`.
- Drag an edge to resize the quick terminal. Zinc remembers the size on each monitor. Double-click an edge to reset it.
- Dismissing the quick terminal returns focus to the window you came from.
- Zinc now reuses rendered characters at most window sizes to speed up resizing.

### Fixed

- `Alt+F4` now closes the window instead of sending an escape sequence to the terminal and ringing the bell.
- Fixed the quick terminal opening at the wrong size on a monitor with a different display scale.
- Fixed gaps in box-drawing characters after moving a window between monitors with different display scales.
- Short Settings pages no longer slide out of view in wide windows.
- Fixed a crash when resizing a window, especially when dragging quickly.

## 0.1.0-dev.228 (2026-10-04)

### Changed

- Drawing a full screen of emoji or text in Japanese, Chinese, or Korean now takes about 1 ms per frame (down from about 200 ms).
- Terminals using the same font now share a single copy of each rendered character.
- Background tabs release their graphics memory after a minute. That can save tens of MB per maximized tab on a high-resolution display. Change the delay or turn this off in `Settings > Terminal > Troubleshooting`.
- Displaying thousands of different characters no longer causes memory usage to grow indefinitely.

### Fixed

- Fixed an issue where animated effects would build up over time with three or more shaders enabled.
- Background tabs no longer draw frames while hidden.
- Switching tabs no longer briefly shows an outdated frame.
- Closed terminals no longer respond when you move the window to another monitor.
- Zinc now recovers more reliably after a graphics driver reset.

## 0.1.0-dev.221 (2026-10-03)

### New

- Added support for custom shaders. Try a CRT effect, a little glow, or a cursor trail with GLSL shaders written for Ghostty or Shadertoy.
- Add shaders in `Settings > Appearance > Shaders` or under `[shaders]` in `config.toml`. Each profile can have its own. Zinc picks up changes as soon as you save the file. If a shader doesn't compile, Zinc skips it and tells you why.

### Changed

- The installer shrank from 85 MB to 49 MB. Zinc now takes up 95 MB on disk (down from 200 MB).
- `zn list` now shortens long names, titles, and folder paths to fit the terminal.
- Alphabetized the list of open-source software in `Settings > About`.

## 0.1.0-dev.213 (2026-10-03)

### Fixed

- Made notices easier to read on the new workspace page.
- Fixed missing download progress for updates.

## 0.1.0-dev.212 (2026-10-03)

### Fixed

- The red bars beside failed commands now disappear when `clear` removes those commands.
- Fixed an issue where the cursor could land one line below a prompt drawn with `Write-Host`.

## 0.1.0-dev.209 (2026-10-03)

### New

- Added `zn`, a command-line tool for controlling Zinc from a terminal or script. Turn it on in `Settings > Terminal > Command line`.
- Tab titles now show your current folder at the prompt and the command while it runs (`shell-titles`).

### Changed

- Enabled low-latency drawing by default. What you type now appears about one screen refresh sooner.

### Fixed

- Fixed an issue where a visible terminal could stop updating.
- Fixed misplaced prompt marks in zsh.
- Fish and Nushell no longer receive settings meant for Bash and zsh.
- Fixed repeated warnings about missing profiles in the debug log.

## 0.1.0-dev.201 (2026-10-03)

### New

- Added experimental low-latency drawing. Set `low-latency-drawing = true` under `[window]` to show each frame as soon as it's drawn.

## 0.1.0-dev.200 (2026-10-03)

### New

- To help track down input lag, the debug log can now trace each step from keypress to screen.

### Fixed

- Logging no longer slows down the terminal.

## 0.1.0-dev.199 (2026-10-03)

### Fixed

- Fixed a startup error on fresh Windows installs ("Unable to load DLL 'ghostty-vt'"). Zinc now includes the Visual C++ runtime it needs.

## 0.1.0-dev.198 (2026-10-02)

Zinc has an installer! Earlier builds came as zip files. Zinc now installs just for your Windows account and shows up in `Settings > Apps`.

Zinc checks for updates once a day and downloads them in the background. Updates install when you restart or quit Zinc.
