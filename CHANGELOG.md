# Changelog

What changed in each version, newest first. Each release's notes are this file's entry for it. The release
workflow checks that the entry is there, and hands it to the installer and to the GitHub release. The versions
named `0.1.0-dev.N` are the test builds from before the first release, where N counted the commits a build was
made from.

## Unreleased

### Changed
- A `clear` that leaves the scrollback alone, like Fedora's, erases the screen again, instead of moving the screen's lines into the scrollback. Ctrl+L at a prompt still moves the screen's lines into the scrollback, as Ghostty does.
- Zinc now uses libghostty-vt 1.1.0, Ghostty's terminal core.

### Fixed
- Programs that use the Kitty keyboard protocol and ask for key releases now get the release of a key that types a character, like A or Ctrl+A. Before, Zinc sent no release for those keys.
- In PowerShell, cmd, and other Windows console programs, keys with modifiers now reach the program as the keys they are, like Shift+Enter, Ctrl+Enter, Ctrl+Space, Ctrl+Tab, and Ctrl+Shift+A. Before, PowerShell never saw Shift+Enter (which starts a new line) or Ctrl+Space (which lists completions), and some keys typed an escape sequence at the prompt instead. Alt+Escape now does nothing in those programs, as in Windows' own console. Programs in WSL and over ssh get their keys as before.
- Triple-clicking a line now selects all of it, including the spaces at its start, so a copied line keeps its indentation.
- In bash, a command line long enough to wrap no longer leaves a copy of its start above the prompt when the pane gets narrower.
- An emoji with a skin tone, like ☝🏻, now takes two cells even when its base character is a text symbol by default, which is how Windows' console counts it. Before, Zinc drew it in one cell, so a console program that moved the cursor past it could draw what came after it one cell off.
- Copy with formatting now keeps the address of a link with letters outside ASCII, like `über`. Before, the copied link pointed at a garbled address. A link that isn't a web, email, or file address, like `javascript:`, keeps its text but no longer links anywhere.

## 0.1.1 (2026-12-14)

### Changed
- The memory details that `Settings > About > Memory` copies now describe the setup they were measured in. They name the display adapter and how much of its memory Zinc uses, each window's size and scale, and how long Zinc has been running. They also list each program under the program that started it. So a shell that starts through a launcher, as WSL and Git Bash do, shows under its launcher instead of being counted with it as "bash.exe x2".
- `Settings > About > Memory` now also says how much memory Zinc used before Settings opened, because the reading includes the Settings window.
- The debug log now records Zinc's memory. While the log is on, Zinc writes a line with its memory a few seconds after a window, a pane, or Settings opens or closes, and every ten minutes when the memory has changed by 5 MB or more. Each line says how far the memory moved since the line before, so a log shows when Zinc's memory grew and what happened just before it grew.

### Fixed
- When Zinc is the default terminal, a console program started outside Zinc now opens in front of your other windows. Before, a command run from the Run box or a script you double-clicked opened as a new workspace behind the window you were in.
- `Settings > Layout > Default terminal app` now updates when you change the default terminal in Windows Settings. Before, after you chose Windows Terminal there, the switch stayed off and couldn't be turned on until you went to another page and back.
- Searching Settings now finds the switches under `Settings > Profiles > Find shells on this PC`, like "SSH hosts" and "WSL distributions".
- Searching Settings now also finds "Default terminal app", "Default profile", "Environment variables", and the About page's cards, like "Settings backup", "Debug log file", and "Memory".
- Settings search results no longer repeat the "Profiles" heading above every profile they find.
- Zinc no longer keeps closed windows and panes in memory until it quits. Before, every Settings window, main window, and pane you closed stayed, so each time you opened Settings, Zinc used about 20 MB more. Zinc's memory use still grows a little the first few times Settings opens.
- When Windows refuses Zinc's jump list, Zinc no longer tries to write the list again every two seconds. Windows can refuse the jump list while "Show recently opened items in Start, Jump Lists, and File Explorer" is off in Windows Settings.

## 0.1.0 (2026-12-08)

### New
- Zinc has an ARM64 build for Windows on Arm PCs, with its own installer (`Zinc-win-arm64-Setup.exe`) and portable zip. It updates itself like the x64 build. The ARM64 build is new, though, and has had much less testing than x64.
- Animated images sent with the Kitty graphics protocol now play, like a GIF shown with `kitten icat`. An animation in a hidden tab or a minimized window pauses until you can see it again.

### Changed
- Zinc's defaults are now workspaces in a sidebar and panes as cards, where every pane has a header, the panes have a gap between them, and the focused one has a ring. Pane headers match the terminal's background by default. A `config.toml` that doesn't set these gets the new look. To go back, choose Compact in `Settings > Layout > Panes > Pane style`, "Along the top" in `Settings > Layout > Workspaces > Workspaces`, and Standard in `Settings > Appearance > Colors > Pane headers`.
- The welcome window's "How should panes look?" page starts on Cards instead of Compact. If you choose Cards there with the workspaces along the top, pane headers show only once a workspace is split, so a single pane doesn't get a second row under the workspaces.
- If you haven't chosen a color scheme, terminals follow Windows' light and dark mode, with Lit Cell while Windows is dark and Lit Cell Light while it's light. Before, they were always Lit Cell. To keep Lit Cell in light mode too, choose it in `Settings > Appearance > Colors > Color scheme`, or set `theme = "Lit Cell"` under `[colors]`.
- A color scheme that follows light and dark mode now matches Zinc's windows when `Settings > Appearance > Window > Light or dark` is set to Light or Dark. With "Same as Windows", it follows Windows as before.
- The welcome window's color scheme page starts with "Follow light and dark mode" on, set to Lit Cell and Lit Cell Light. Before, turning that on switched the dark scheme to Catppuccin Mocha.
- Clearing the screen at a prompt with Ctrl+L now moves what was on the screen into the scrollback instead of erasing it, as Ghostty does. So does a `clear` that leaves the scrollback alone, like Fedora's. The scrollbar's marks and the bars beside failed commands move with those lines. A `clear` that also clears the scrollback, like bash's and PowerShell's, still erases everything.
- The bundled color schemes are updated from iTerm2-Color-Schemes, which adds about 580 schemes and updates a few, like the GitHub and TokyoNight ones. Zenbones Light is gone from the collection, because it had the same colors as Zenbones. A config that names Zenbones Light gets a warning and Lit Cell's colors, so choose Zenbones instead.
- Zinc no longer adds Developer PowerShell and Developer Command Prompt profiles for Visual Studio unless you turn on `Settings > Profiles > Find shells on this PC > Visual Studio developer shells`, or set `visual-studio = true` under `[discover]`. When the setting is on, Zinc now finds Visual Studio Build Tools too, not only the full editions.
- Zinc starts about 0.6 seconds faster, because the installed app now comes with its code compiled ahead of time, and Zinc prepares its fonts while it builds the window. The compiled code makes the installer about 10 MB bigger.
- Zinc takes in a program's output two to almost four times faster, which shows when a program prints a lot, like a build or `cat` on a big file. Zinc now uses libghostty-vt 1.0.1, Ghostty's terminal core, which parses faster and no longer slows down once the scrollback is full.

### Fixed
- With a font that has no Nerd Font icons, like Fira Code or Consolas, the icons in a Powerline prompt or a file listing now show, drawn from the Cascadia Mono NF that comes with Zinc. Before, they showed as empty boxes unless you added a Nerd Font in `Settings > Appearance > Font > Fallback fonts`.
- Running a program like `zn` or `git` in PowerShell no longer flashes the path to `pwsh.exe` in the tab, the pane header, and the title bar as the program finishes, and quick commands in Command Prompt no longer flash their command line there. A title a program sets now shows once it has lasted 0.3 seconds, as a command does, so a title from `vim` or `htop` takes that long to appear.
- A new PowerShell or Command Prompt terminal no longer shows the shell's own path, like `C:\Program Files\PowerShell\7\pwsh.exe`, in the tab, the pane header, and the title bar for a moment as it starts. A terminal with shell integration now keeps its profile's name until the shell reaches its first prompt. If the shell hasn't reached one after 3 seconds, the title the shell set shows instead.
- A new window no longer flashes black and then gray as it opens. The window now shows once its workspaces are drawn. The Settings and welcome windows open the same way, once their content is drawn.
- In OSH, a command you type before the prompt has finished drawing is now tracked like any other. The tab and the command center show the command while it runs, and Zinc knows how long it took.
- The schemes' license file no longer shows as a color scheme called "LICENSE.txt" in `Settings > Appearance > Colors > Color scheme`, the command palette, or the welcome window.
- Deleting one of your color schemes in Settings now also takes the scheme out of every profile that chose it. Before, those profiles kept the deleted scheme's name, and Zinc warned that it couldn't find the scheme.
- A WSL profile now starts in its "Starting folder" (`working-directory`). Before, a WSL profile that Zinc found always started in your home folder in Linux, whatever the setting said. In a WSL profile, `~` is your home folder in Linux, a path that starts with `/` is a folder in the distro, and a Windows path like `C:\src` opens at its path in the distro, like `/mnt/c/src`.
- A WSL tab now opens a Windows folder at the right path, wherever the distro mounts its drives. Before, a workspace's Windows folder, or one you typed into "New tab in folder…" or "Workspace folder…", opened in the wrong place in a distro whose `wsl.conf` sets another `[automount] root`. When the Windows folder doesn't exist, the tab now starts where it usually does, and "New tab in folder…" asks for another folder. Before, the tab started in `/`.
- When a WSL shell is in a folder on a Windows drive, other shells now open that folder at its Windows path, like `C:\src`, wherever the distro mounts its drives. Before, in a distro whose `wsl.conf` sets another `[automount] root`, a PowerShell split beside a WSL tab opened the folder through the distro's network share.
- Zinc no longer crashes when the scrollback drops its oldest lines while the cursor is on them, or when narrowing a pane cuts a wide character in two, like a CJK character or an emoji.
- A Kitty graphics image with a negative z-index now shows under the text and over colored cell backgrounds, as the protocol says. Only a z-index below -1,073,741,824 puts an image under the backgrounds.
- Selecting wide characters highlights exactly what gets copied, and a wide character that wrapped onto the next line is copied too.
- Widening a pane no longer drops accents and other combining marks from lines that rewrap.
- Pasting several lines no longer adds a blank line or an extra Enter after each one.
- Programs that follow the mouse, like file managers and system monitors, hear about the pointer once each time it enters a new cell, instead of every time it moves a pixel.
- A pane header with a long title no longer shows a cut-off letter of the profile name after it.
- The scrollbar's marks and the bars beside failed commands no longer show over a full-screen app like `btm` or `vim`. They come back when the app exits.
- When a program sets the same title as an earlier command, the tab now shows that title. Before, it showed the command you ran instead.
- The new-workspace page fits a small window. In a short window, the Profile, Folder, and Layout lists shrink and scroll instead of being cut off at the bottom, and the Reopen chips keep to one row. In a narrow window, the layouts show only their pictures, with their names in a tooltip, and long names end in "…" instead of being cut off.
- In a short window, the new-workspace page's heading gets smaller and its intro hides. In a narrow window, the page's "Show this page" box hides, so the controls at the bottom stay on one row and the lists keep their room. You can still turn the page off in `Settings > Layout > Workspaces > Start page for new workspaces`.
- With workspaces in a sidebar, the command center at the top of a narrow window shrinks instead of running under the minimize, maximize, and close buttons.
- Windows programs that ask for the cursor's position, like fastfetch when it draws an image logo, now get the answer instead of waiting for it. Windows programs that ask whether Kitty images are supported get their answer too.
- A terminal you can't see no longer keeps a CPU core busy while its program writes output, like a build or a log. That includes a background tab, a minimized window, and a dismissed quick terminal.
- In `Settings > Appearance > Colors > Color scheme`, a light and dark pair shows both schemes by their full names, like "Lit Cell Light", instead of cutting them short. The dark one comes first, and each name's tooltip says whether it's the dark or the light scheme.

## 0.1.0-pre.1 (2026-11-14)

### New
- A new `config.toml` starts with a `#:schema` line, so editors that read it, like VS Code with Even Better TOML, complete its keys and point out mistakes with no setup.

### Changed
- Zinc is now licensed under Apache-2.0. `Settings > About > Open-source software` lists Zinc's own license first.
- The full list of settings and actions is now on [zincterminal.dev](https://zincterminal.dev/docs/config) instead of in the README, and a new `config.toml` points there. `zn`'s message for an unknown action points to `Settings > Keyboard`.
- Setting descriptions, command palette entries, notifications, config warnings, and `zn`'s messages are worded more clearly. Config warnings quote what you wrote, and a wrong choice lists the values the setting takes.
- Settings descriptions show what you'd type in `config.toml`, like `45s` or `~/.ssh/config`, in a code font.
- Discovered SSH hosts are named like "prod (SSH)" instead of "SSH - prod". Saved workspaces still find them.

### Fixed
- Duplicating a workspace named "api 2" names the copy "api 3" instead of "api 2 2".
- Terminals could stop updating after a big resize, such as dragging the window to another monitor and snapping it to maximize, when a pane header's title was too long to fit. The window kept resizing, but the terminals kept showing their old picture until you restarted Zinc. With pane tabs on, the same resize could instead leave the header's tab running past the pane's edge, with its × and + out of sight.

## 0.1.0-dev.428 (2026-10-22)

### New
- Panes now move instead of jumping. They slide into place when you split, close, maximize, or restore them, and when you drop one beside another, into its tabs, or into another window. Turn the animations off with `Settings > Layout > Panes > Pane animations` (`pane-animations` in `[window]`). While "Animation effects" is off in Windows Settings, panes jump into place as before.

### Changed
- Setting descriptions are worded more clearly.
- Quick commands like `ls` and `git status` no longer flash in tab labels (with `Folder and command as the title`) or the title bar. A command now shows there, and in pane headers, once it has run for 0.3 seconds. A title the program sets itself still shows right away.

### Fixed
- With an animated shader, the quick terminal kept using the graphics card after you dismissed it, and so did a minimized window. Hidden or minimized, terminals now draw nothing, and they give back their graphics memory after a minute, as background tabs do (`Free memory of hidden tabs`).
- A pane could miss a frame at startup, leaving an error in the crash log ("The last drawing session ... must be disposed").
- Choosing a split or a new tab from a menu (a pane's ⋯ menu, a tab's or workspace's right-click menu, or the terminal's right-click menu) no longer flickers focus back to the old pane for a moment before the new one takes it.
- In the quick terminal, Maximize pane from the command palette restored the pane right away, because closing the palette moved focus to the first pane. The pane now stays maximized.
- Dragging a pane or tab into another window made both windows flicker between active and inactive, because the window it came from took focus back. Now the window you drop it on stays active.
- A prompt that spans the window, like powerlevel10k's frame, no longer leaves copies of itself above the new one when a pane or window gets narrower. Zinc now clears the old prompt for your shell to draw again. It clears the whole prompt in zsh, fish, nushell, and elvish, and only the last line in bash, because bash draws only that line again.
- The scrollbar's marks at each prompt, and the bars beside failed commands, all went away once a full-screen app like `btm` or `vim` had run, and never came back, because Zinc took the app clearing its own screen for a clear of yours. Now they stay.
- Searching settings now finds "Pane style", "Programs using the clipboard", and "Background, text, cursor, and selection", which group several settings under a title of their own.
- Apps that draw their whole screen as one image, like `terminal-browser`, no longer flash while you move the pointer over them.
- The title bar and the tab switcher no longer show a terminal's folder twice ("~\dev\zinc  ·  C:\Users\you\dev\zinc"). The folder now reads the way pane headers show it, with your home folder as ~.
- In Settings, a config key under a setting now ends with "…" when it doesn't fit, and its tooltip shows the whole key.
- The prompt in the Settings preview is easier to read in light color schemes.

## 0.1.0-dev.393 (2026-10-15)

### New
- Panes can now be cards (`Settings > Layout > Panes > Pane style`). Pick Cards and each pane becomes a rounded card with a header, with a gap between the cards, header buttons on the focused pane, and a ring around it. Compact, the default, keeps panes edge to edge. The welcome page asks which you'd like. Change any of the settings under Pane style to make your own mix:
  - `Gap between panes` (`pane-gap`): the space between panes. You drag the gap to resize them, as you dragged the divider.
  - `Gap at the workspace edges` (`pane-gap-edges`): the same gap around the outside, so splitting never moves a pane's outer edges.
  - `Show focus with` (`pane-focus`): a ring around the focused pane, the accent line along its top, or nothing but the dimming.
- Pane headers now have a background of their own, a shade off the terminal's, so they don't look like empty space between split panes. Dimming an unfocused pane dims its header too. Make the header subtler or stronger, the same as the terminal, or a color of your own with `Settings > Appearance > Colors > Pane headers` (`pane-header` in `[colors]`, per profile if you like, to suit each scheme). With "Same as the terminal", the other tabs take the shade instead, so the one you're on still stands out. A card's border is a step stronger than its header, so cards stand clear of the window. A card has no border when its header is the same as the terminal.
- Panes can now have header buttons (`Settings > Layout > Panes > Header buttons`, `pane-header-buttons` in `[window]`). Split, Maximize pane, and a menu with the pane's other commands (including Close pane) sit on the right of a pane's header. Show them on every pane, on the focused pane, only while the pointer is over a header, or not at all (the default). With the buttons, the header also shows a program's progress. With `Tabs inside panes` off, the buttons end with ×, which closes the pane, and the title no longer has its own. Without buttons, middle-click the title or use its right-click menu.
- A tab whose program exits with an error and stays open (a dropped `ssh` session, a command profile that crashed, or WSL shutting down) now gets a red dot when you weren't looking, and the taskbar button flashes if Zinc is in the background. The tab comes first for Next tab needing attention, and a pane header with buttons shows "Exited (code N)".
- You can move a pane like a tab by dragging the empty part of its header, beside its tabs. Drop it on another pane's edge to put it there, or on its header or middle to add its tabs to that pane, in any workspace or window. Drop it on the title bar for a workspace of its own, or outside Zinc for a window of its own. A workspace's only pane takes the workspace with it. Dragging from a maximized pane shows the other panes until you let go, so you can drop it on them.
- You can give one tab in a pane its own name with "Rename tab…" in the tab's right-click menu, the pane's menu, or the command palette.
- "Maximize pane" fills the workspace with the focused pane and hides the others. Run it again, or move focus to another pane, to bring them back. Double-click the pane's header, use the command palette, or bind `maximize-pane` to a key. The other panes keep running and keep their size.
- "Close pane" closes the focused pane and every tab in it, asking once first if a command is still running in any of them. Run it from the command palette, or bind `close-pane` to a key.

### Changed
- A pane's tabs no longer scroll out of sight when they don't fit. The inactive tabs get shorter and show only their icon and dot. When even that doesn't fit, they fold into a count ("4 of 5") that opens a dropdown menu of all of them. To keep a pane's header that calm at every width, set `Settings > Layout > Panes > Show pane tabs as` to "A menu" (`pane-tabs-as = "menu"` in `[window]`).
- `Pane tab strip` is now `Pane headers` (`Settings > Layout > Panes`, `pane-headers` in `[window]`), with two new choices. `Automatic` gives every pane a header once a workspace is split, and `Never` hides them. A pane with one tab shows its title there instead of a single tab, also with `Always` and with `Tabs inside panes` off. The title is its folder and profile at the prompt, or a command once it has run for a moment. A long folder is shortened from its start, in a pane's tabs too, so you still see where you are. The old setting (`pane-tab-strip`) still works and keeps its original meaning.
- Dropping a tab anywhere on a pane's header now adds it to that pane's tabs. Before, a drop beside the tabs split the pane instead.
- Closing two or more tabs at once (a pane, a workspace, a window, or Close other tabs and Close other workspaces) now asks first, even when no command is running. Turn the question off with `Settings > Layout > Closing > Ask before closing`, which also stops the question about running commands.

### Fixed
- Closing a workspace's last tab or pane (the tab's ×, `close-tab`, or `close-pane`) closed the workspace for good, so Reopen closed workspace couldn't bring it back as it does after Close workspace. Now it can.
- A tab dragged while the quick terminal was showing (its hotkey pressed mid-drag) could be dropped into it. The quick terminal now takes no tabs or panes. Files still drop there as paths.
- Closing a tab with its × could show an error ("Not in this workspace") once the pane switched to another tab. Nothing was lost, and it no longer happens.

## 0.1.0-dev.344 (2026-10-10)

### New
- Copy with formatting puts the selection's colors and styles on the clipboard too, for pasting into a document (Word, for example) or an email, in your terminal's colors and font. Run it from the right-click menu or the command palette, or turn on `Terminal > Clipboard > Copy with formatting` for every copy.
- With Clink, `cmd` tabs now get exit codes and the exact command text from shell integration, so failed commands get their red bar, as in other shells. Shell integration keeps working with prompt themes like `oh-my-posh` or `starship`.
- You can now back up your settings from `Settings > About`. Export settings saves your settings, color schemes, shaders, and open windows in one zip file. Import settings brings them back, on this PC or another. Your current settings are saved first, so an import can be undone.

### Changed
- With `Tabs inside panes` off, `Settings > Keyboard` no longer shows two "New workspace" cards. The one for `Ctrl+Shift+T` (and keys for a specific profile) is now "New workspace with a profile". The workspace's folder menu and the setting for where new tabs and splits start now say they apply to splits only.

### Fixed
- A `cmd` tab or split opened from a WSL tab started in `C:\Windows`, because `cmd` can't use the distro's network-style folder. In a Windows folder (`/mnt/c/...`), it now starts in that folder (`C:\...`). In a folder only Linux has (`/home/...`), it starts in its profile's folder.
- Duplicating a tab whose shell never reported its folder, after its start folder was deleted, opened a pane that failed to start. It starts in the profile's folder now.
- A WSL distro with its own `hostname` in `/etc/wsl.conf` had its folder ignored (as if it were another machine) when it wasn't started with `wsl.exe` from the tab itself, such as with `ubuntu.exe` or from a PowerShell tab. Zinc now recognizes running distros by their own names.
- In zsh, after leaving an `ssh` session, the tab showed no folder until you changed folders. It shows the folder you're in again as soon as the prompt is back.

## 0.1.0-dev.330 (2026-10-07)

### New
- Zinc now draws ligatures for fonts that have them (Cascadia Code, JetBrains Mono, Fira Code). `=>` `!=` `->` `===` and
  the like are drawn as one shape, with each character still in its own cell. Turn them on in
  `Appearance > Font > Ligatures`.
- Duplicate workspace (the workspace's menu) copies the whole workspace now: its splits and tabs, each where its shell
  is, with its folder, icon, color, and name.

### Changed
- New tabs and splits start in the folder you're in (the focused terminal's, with shell integration), instead of the
  profile's. In a workspace with its own folder, new tabs still start there, and splits start where you are. To get
  the old behavior back, set `Layout > Panes > New tabs and splits start` to "In the profile's folder".
- Duplicate tab and Duplicate pane start where the original is now, not where it started.
- With Tabs inside panes off, "New tab" is called "New workspace" in menus, the command palette, and Settings, because
  that's what it opens.
- Some settings have clearer names in config.toml: `[window] pane-tabs`, `pane-tab-strip`, `unfocused-pane-opacity`,
  and `unfocused-pane-fill`. They were `tab-groups`, `group-tab-strip`, `unfocused-split-opacity`, and
  `unfocused-split-fill`, and the old names still work.

### Fixed
- A shell on another machine (over ssh) that reports its folder is no longer taken for a folder of the same name on
  this PC. New tabs, splits, and reopened tabs start in the folder you ran ssh from, and the tab shows the title the
  remote shell sets.

## 0.1.0-dev.318 (2026-10-05)

### New
- Right-clicking in a terminal opens a menu. It can copy, paste, and find, open or copy the link you clicked, copy the
  command you clicked or select or copy its output (with shell integration), split, open a new tab, and close. Each
  item shows its key. Shift+F10 or the Menu key opens the menu at the cursor.
- cmd now has shell integration. You can jump between its prompts, select or copy a command's output, and see its
  commands in the command center, and tabs follow its folder. cmd can't report exit codes, so failed commands get no
  red bar.
- Shell integration now covers elvish (your `rc.elv` still runs first) and OSH (Oils) in WSL, with prompts, commands
  with their exit codes, and folders.
- You can set the font weight and the bold weight, from thin to black (`Appearance > Font`). A font without that weight shows its nearest.
- You can pick fallback fonts for the characters yours lacks (Japanese, symbols, icons). Zinc tries them in order
  before Windows chooses (`Appearance > Font`).

### Changed
- Right-click opens that menu now, instead of copying a selection or pasting. To get the old behavior back, set
  `Terminal > Mouse > Right-click` to "Copy or paste" (or "Paste").

### Fixed
- Developer PowerShell for Visual Studio (and any PowerShell profile that runs a command and stays open) gets shell
  integration now, with command marks, failed-command bars, and the command center's folder.
- Git Bash and MSYS2's bash keep their shell integration even when your `.bashrc` sets `PROMPT_COMMAND` outright
  (`PROMPT_COMMAND='history -a'` used to switch the marks off).

## 0.1.0-dev.306 (2026-10-05)

### New
- New tabs pick up environment changes, so a PATH that an installer changed works without restarting Zinc (`Terminal > Shell > Pick up environment changes`).
- You can set environment variables of your own, for every program (`Terminal > Shell`) or per profile (on its page),
  in config.toml's `[environment]`. `%PATH%` and the like work in values, and an empty value removes a variable.
- You can open links with Alt+click, or a plain click, instead of Ctrl+click (`Terminal > Mouse > Open links with`).
- Middle-click can paste, if you turn on `Middle-click pastes` (`Terminal > Mouse`).
- A long command that finishes out of view can play a sound, either Windows' notification sound or its beep (`Notifications > Sound`).
- You can turn off the question before closing or quitting while a command runs (`Layout > Closing`).
- You can set how far a resize key moves a pane's divider (`Layout > Panes > Resize step`).
- Line height adds room between lines, as a percentage or in pixels (`Appearance > Font`). Box drawing still joins up.
- With `Match 256 colors to the scheme` (`Appearance > Colors`), programs using the extended palette get shades made
  from your scheme's colors.
- You can open a folder or a drive in Zinc from File Explorer's right-click menu. The menu entry is off by default (`Layout > When you come back`).

### Changed
- Pages inside a Settings page (a profile, color schemes, shaders, and the scheme editor) show where you are in their
  heading (`Profiles > PowerShell`). Click any part to go back up, or use the back arrow in the title bar.
- In a narrower window, the Settings sidebar folds to icons, and to a menu button when narrower still.
- Settings headings and text use Windows' own text styles.
- The welcome window's page dots slide from page to page.
- Workspace colors are a grid now, like the icons. Arrow keys move between them, and screen readers name the chosen one.
- Buttons say what they do ("Delete profile", "Close workspace", "Quit Zinc", "Don't allow"), key sequences show as
  Ctrl+A > C everywhere, and settings refer to each other by their exact names in quotes.
- An update that's ready offers "Restart Zinc" or "Install when I quit". A ready update always installs when you quit.
- Tab tooltips, screen readers, and the tab switcher ("@") now say what a dot means: "finished", "failed (exit 1)",
  or "needs you". The command-finished notification reads "npm test failed (exit 1)", followed by where the command
  ran and how long it took.

### Fixed
- Screen readers can now find and pick workspaces in the sidebar and tabs in a pane's tab strip. Before, they
  skipped them entirely.
- Arrow keys in the workspace icon and color choosers picked the next one and closed the menu. They move between
  choices now, and Enter, Space, or a click picks one.
- The preview at the top of the Appearance and profile pages in Settings lost its first lines for good when its rows
  got taller (line height) or the window narrower. The preview grows to fit now, and lays itself out again at each size.

## 0.1.0-dev.282 (2026-10-05)

### New
- Zinc has a jump list. Right-click Zinc's taskbar button for your recent profiles and folders, a new window, the quick
  terminal, Settings, and reopening what you closed. Each item opens in the window you used last. The same things
  work from the command line: `zinc --profile <id>`, `--folder <path>`, `--new-window`, `--quick-terminal`,
  `--settings`, `--reopen-workspace`, `--reopen-window`.
- Shaders have their own settings page (`Appearance > Shaders > Edit shaders`), with your list and a library of
  Zinc's shaders, yours, and the folders you add (a collection you cloned, say), each with a line about it.
  Click one to see it in the preview (and whether it compiles), and click it again to take it back. Add puts it in
  your list.
- Color schemes have their own page too (`Appearance > Color scheme`). The page shows the scheme in use (or your light
  and dark pair) with Edit and New scheme, and about 650 schemes as cards you can filter by Dark, Light, or Yours and
  search. Click one to see it in the preview, and click it again to take it back. Use puts it in place.

### Changed
- The Settings search box is in the title bar now (Ctrl+F or F3 goes there, and Esc clears it), and pages use more of
  a wide window (up to 1000 px, as Windows Settings does).
- Input methods (IMEs for Japanese, Chinese, Korean, and other languages) work by default. If keys ever behave oddly, `Terminal > Troubleshooting > Input methods` turns them off.
- Wording is clearer across the app (settings, menus, notices, and the palette). Some names changed:
  - "Window glass" is now Window background (Mica, Acrylic, or Clear), with Window tint and Window tint color.
  - Palette entries are now "Color scheme for this tab…", "Default color scheme…", "Workspace folder…",
    "Save tab text…", and "Go to workspace: …".
  - Tooltips show your own shortcuts.

### Fixed
- While you searched Settings (or edited a profile or a scheme), clicking the section that was open before did
  nothing. Clicking it goes back to that section now. Search results no longer show a section as selected.

## 0.1.0-dev.254 (2026-10-04)

### New
- Zinc comes with six shaders of its own: `scanlines`, `crt`, `glow`, `phosphor` (in Lit Cell's green),
  `cursor-glow`, and `cursor-trail`. Use them by name (`[shaders] files = ["crt", "glow"]`), or pick them from
  `Settings > Appearance > Shaders > Add`. Only `crt` and `cursor-trail` move on their own, so the others cost nothing
  while the terminal is idle.
- A downloaded update shows what's new in it under `Settings > About > "What's new in …"`, which is this file's entry
  for that version.

### Changed
- The quick terminal (``Win+` ``) is just the terminal now, with no title bar, frame, or tab strip. It's centered on
  the screen and fades and grows into place (`Settings > Quick terminal > Animation`). It's one terminal, which can
  split but has no tabs or workspaces. Dismissing it gives the foreground back to the window you came from, and
  closing it only hides it, so its shells and scrollback are still there next time.
- Resize the quick terminal by dragging its edges. Each monitor remembers its size. Double-click an edge (or run
  "Reset quick terminal size") to go back to the configured one.

### Fixed
- Alt+F4 typed an escape sequence into the terminal (and rang its bell) instead of closing the window.
- The quick terminal came out too big, or too small, the first time it opened on a monitor with another scale.
- Box-drawing lines (prompt frames, `─`) had a gap in every cell after a window moved to a monitor with another scale.
- A short Settings page (a search with few results) slid off the right side of a window wider than about 1230 px.
- Zinc could close without a word while a window was being resized, most likely when dragging fast. Resizing is also
  lighter now, because Zinc no longer draws every character's shape again at most sizes.

## 0.1.0-dev.228 (2026-10-04)

### Faster
- Japanese, Chinese, Korean, and emoji draw as fast as other text. A screen full of them took about 200 ms a frame
  (5 frames a second), and now takes about 1 ms.

### Less graphics memory
- Terminals with the same font share their drawn letters instead of each keeping a copy.
- A tab left in the background for a minute gives its graphics memory back (tens of MB for a maximized tab on a
  high-resolution screen) and makes it anew when you come back. `Settings > Terminal > Troubleshooting` has the
  switch and the delay.
- A terminal showing thousands of different characters no longer keeps growing its memory.

### Fixed
- With three or more shaders, effects piled up on themselves while they animated.
- Tabs in the background drew frames no one could see.
- Coming back to a tab showed its old picture for a moment, then jumped to the new one.
- Closed terminals could still react to their window moving to another monitor.
- Recovery after the graphics driver resets is more reliable.

## 0.1.0-dev.221 (2026-10-03)

### New
- Zinc supports custom shaders, as Ghostty does. They're effects drawn over the terminal (CRT screens, glow, and
  cursor trails), from GLSL files written for Ghostty or Shadertoy. Set them in `Settings > Appearance > Shaders` or
  `[shaders]` in config.toml, and a profile can have its own. A shader that doesn't compile is left out, and a notice
  says why. Saving a shader file applies it at once.

### Changed
- The installer is 49 MB instead of 85, and Zinc takes 95 MB on disk instead of 200.
- `zn list` cuts long names, titles, and folders to fit a terminal.
- About's list of open-source software is in alphabetical order.

## 0.1.0-dev.213 (2026-10-03)

### Fixed
- Notices were hard to read over the new-workspace page.
- An update's download showed no progress.

## 0.1.0-dev.212 (2026-10-03)

### Fixed
- Failure marks stayed beside commands that `clear` had erased.
- After a prompt drawn with Write-Host, the cursor could land on the line below it.

## 0.1.0-dev.209 (2026-10-03)

### New
- `zn` is a new command-line tool for controlling Zinc from its terminals and scripts. It's off until you turn on
  `Settings > Terminal > Command line`.
- Tabs show the folder at the prompt, and the command while one runs (`shell-titles`).

### Changed
- Low-latency drawing is on for everyone, so what you type shows up about a screen refresh sooner.

### Fixed
- A terminal could stop drawing while still on screen.
- zsh's prompt marks could go astray, and fish and nushell were handed bash and zsh settings.
- The debug log no longer fills with missing-profile warnings.

## 0.1.0-dev.201 (2026-10-03)

### New
- Experimental low-latency drawing (`[window] low-latency-drawing`) makes each terminal show each frame as soon as
  it's drawn.

## 0.1.0-dev.200 (2026-10-03)

### New
- The debug log can trace typing (key to screen, stage by stage), to track down sluggish input. Logging no longer
  slows down the terminal.

## 0.1.0-dev.199 (2026-10-03)

### Fixed
- Zinc wouldn't start on a fresh Windows install ("Unable to load DLL 'ghostty-vt'"). It starts now, because it
  brings the Visual C++ runtime it needs.

## 0.1.0-dev.198 (2026-10-02)

This is the first release with an installer. Zinc installs per user, keeps itself up to date (it checks once a day,
downloads in the background, and installs on restart or when you quit), and appears in `Settings > Apps`.

Builds before this one came as zip files.
