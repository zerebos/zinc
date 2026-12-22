# Roadmap

I'm focusing on startup time, scrolling performance, and making Zinc easier to install. There's no fixed schedule for these changes. See the [changelog](https://zincterminal.dev/changelog) for what's shipped.

## Next

### Performance

- Open the first window sooner and get back to a prompt faster when restoring a workspace.
- Reduce stuttering when you move or resize a window.
- Avoid pauses when a command prints thousands of lines at once.
- Reduce memory use, starting with the extra memory some graphics drivers allocate for Zinc.

### Installation and updates

- Make Zinc available through `winget`.
- Sign the installer and updates. Signing is on hold until Zinc has enough users to qualify for SignPath's open source program.

### SSH

Zinc already finds your SSH hosts and adds them as profiles. I'm exploring two ways to make remote sessions feel more like local ones.

- Set up shell integration on the remote host so you get command marks and notifications over SSH.
- Transfer files in either direction over SFTP without leaving Zinc.

### Tabs and terminal output

- Show when a program is working, needs input, finishes, or fails. Tabs and pane headers would show the status the program reports (OSC 7501).
- Draw curly, dotted, and dashed underlines in the color the program requests.

## Before 1.0

I want all of these in place before releasing 1.0.

### Accessibility

Screen readers can already reach Zinc's tabs, menus, and Settings. They can't read the terminal text yet.

- Give screen readers access to terminal text and scrollback, including announcements of new output.
- Support selecting and copying terminal text with the keyboard.
- Make tabs, the sidebar, and pane headers reachable from the keyboard.
- Use system colors for the window controls and pane borders when a Windows contrast theme is active.

### Importing settings

Offer to import settings the first time you open Zinc.

- **Windows Terminal** profiles, color schemes, and keyboard shortcuts.
- **Ghostty** font, theme, keyboard shortcuts, and shaders.

### Testing and benchmarks

- Test the ARM64 build on Windows on Arm hardware. If you've tried it, [let me know how it went](https://github.com/zerebos/zinc/discussions).
- Compare typing latency, output speed, and memory use with other terminals. Publish the results and the tools to repeat the tests.

## Later

This is my wishlist. Some of these ideas may change or never make it into Zinc.

### Keeping track of your work

- **Workspace overview.** See the panes in each workspace and which ones need your attention. Jump to a pane or move a tab to another workspace.
- **Activity center.** Look up a notification after its dot disappears. Filter by workspace or event and jump back to the command if it's still in scrollback.
- **Search across terminals.** Search the scrollback of every open terminal. Group matches by workspace and tab so you can jump straight to the line you remember.
- **One-time alerts.** Ask Zinc to let you know when a command finishes, a particular line appears, or a terminal goes quiet.

### Organizing workspaces

- Park a workspace to get it out of the way while its programs keep running. Bring it back from the workspace overview.
- Open or create a Git worktree in its own workspace and see which branch you're on.
- Bring up a scratch terminal in the project's folder without rearranging your panes. Hide it when you're done or keep it as a tab.
- Save a layout and its startup commands in a file you can open again.
- Give panes in a saved layout names like `tests` or `logs` so a shortcut or `zn` script can target the same pane across projects.

### Sessions and shells

- Restore scrollback, including colors, when you reopen a workspace.
- Keep shells running when you quit Zinc and reconnect to them the next time you open it.
- Restart a dev server that exited or reconnect to a dropped SSH session in the same tab.
- Show tmux sessions as Zinc workspaces, panes, and tabs.
- Add shell integration for [more shells and startup configurations](https://zincterminal.dev/docs#not-yet).

### Keyboard and automation

- Add a shortcut that labels links, file paths, and commit hashes on screen. Typing a label would open or copy the matching text.
- Send what you type to every pane in a workspace at once.
- Lock a terminal to prevent accidental input while you search, select, or copy text.
- Let scripts use `zn` to wait for a command to finish or the current folder to change. Plugins and triggers based on terminal output could build on those events.

### Windows integration

- Let individual profiles run as administrator.
- Allow Zinc to be the default terminal even if Windows Terminal isn't installed.
- Switch the window between light and dark mode when Windows does. The terminal colors can already follow Windows, but the rest of the window needs a restart.
- Move **Open in Zinc** out of **Show more options** and into the main Windows 11 right-click menu.
- Publish Zinc in the Microsoft Store.

The Windows 11 menu change and the Store listing both depend on code signing.

### Releases and translations

- Offer nightly builds for people who want to try changes before the next release.
- Translate Zinc's interface into languages other than English.

## Not planned

- **Linux and macOS versions.** Zinc's interface and renderer both depend on Windows. [Ghostty](https://ghostty.org), which provides Zinc's terminal engine, runs on both Linux and macOS.
- **Sixel images.** Zinc supports inline images through the Kitty graphics protocol. I'd revisit Sixel if libghostty adds support.
- **A built-in editor or AI chat.** You can already run both inside Zinc.
- **Remote desktop, VNC, X11 forwarding, and serial ports.** I'd leave those connections to dedicated clients.

## Suggest a feature

[Open an issue](https://github.com/zerebos/zinc/issues/new/choose) or [start a discussion](https://github.com/zerebos/zinc/discussions) and tell me what you'd use it for. If you'd like to build a feature yourself, [bring it up first](CONTRIBUTING.md#before-you-start). Someone may already be working on it.
