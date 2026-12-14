# Roadmap

This is what's planned for Zinc, with the soonest work first. It says where Zinc is headed, not when, so nothing here has a date. The order changes when a bug or a better idea turns up. [CHANGELOG.md](CHANGELOG.md) has what already shipped.

If something you want isn't here, open an issue or start a discussion and say what you'd use it for. If you'd like to build one of these yourself, [CONTRIBUTING.md](CONTRIBUTING.md) asks you to bring it up first, because some of them are already being designed.

## Next

The releases after 0.1.0 are mostly about speed, and about making Zinc easier to install and to trust.

- Zinc starts faster, with the window on screen sooner and a restored shell's prompt ready sooner.
- Moving and resizing a window gets smoother.
- A program that writes tens of megabytes at once scrolls steadily, instead of pausing between batches.
- Zinc uses less memory, starting with what the graphics driver takes on some PCs.
- Zinc gets a winget package.
- The installer and the updates are signed, so Windows stops warning that it "protected your PC".
    - Signing waits until Zinc has more users, because SignPath's signing program for open-source projects only takes projects that people already use.
- SSH gets closer to working like a local shell. This one is still being designed.
    - Today Zinc finds your SSH hosts and opens them as profiles.
    - Zinc sets up its shell integration on the host you connect to, so command marks and notifications work there too.
    - A files button copies files to and from the host, like a small SFTP client.
- Tabs and pane headers start showing the status a program reports (OSC 7501), as working, waiting for you, done, or failed.
- Zinc starts drawing curly, dotted, and dashed underlines as the program asks for them, in the color the program picks.

## Before 1.0

1.0 waits for these. Most of them are about using Zinc with a screen reader or without a mouse.

- A screen reader can read the terminal's screen and scrollback, and it announces new output.
    - Today a screen reader reaches the tabs, the menus, and Settings, but not the text in the terminal.
- Selecting and copying text no longer needs a mouse.
- The keyboard reaches the tabs, the sidebar, and the pane headers, not only the terminal.
- Under a Windows contrast theme, the window around the terminal uses the system's colors.
- Zinc offers to bring over your profiles, color schemes, and keys from Windows Terminal, and your font, theme, keys, and shaders from a Ghostty config.
- The ARM64 build gets tested on real Windows on Arm PCs.
    - If you have one, an issue that says how it went helps a lot.
- Typing latency, throughput, and memory are measured against other terminals and published, with the tools to repeat the measurements.

## Later

These are wanted but not scheduled, and they're in no order.

- Scrollback comes back with its colors when Zinc reopens a workspace.
- A key labels every link, path, and hash on screen, and typing a label copies or opens the text it marks.
- What you type in one pane can go to every pane in the workspace.
- Shells keep running after Zinc quits, and Zinc picks them up again the next time it starts.
- tmux sessions show up as Zinc's own workspaces, panes, and tabs.
- A layout and its commands can be saved as a file and opened again.
- `zn` can wait for events, like a command finishing or a folder changing, so scripts can react.
    - Triggers that act on the terminal's output, and plugins in some form, would build on those events.
- Profiles get an option to run as administrator.
- Default terminal mode works without Windows Terminal installed.
- The window follows Windows' light and dark setting as it changes, not only at startup.
    - The terminal's colors already do, so after a switch the window and the terminal can disagree until Zinc restarts.
- Shell integration reaches the shells it misses today, which the README lists under [Known gaps](README.md#known-gaps).
- A nightly channel has the newest builds, for people who want them.
- Zinc is translated into other languages.

## Not planned

These come up often, so the reasons are written down. Any of them can change if its reason does.

- Zinc won't get a built-in editor or an AI chat. It's a terminal, and both of those run well inside one.
- Sixel images aren't planned unless libghostty adds them. Kitty graphics already show images inline.
- Remote desktop, VNC, X11 forwarding, and serial ports belong to a different kind of app.
- Zinc is built for Windows, so no Linux or macOS version is planned. Ghostty, whose terminal core Zinc is built on, already runs on both.
