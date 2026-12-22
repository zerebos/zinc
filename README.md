<div align="center">
  <a href="https://zincterminal.dev">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="src/Zinc/Assets/Brand/quadrant-zinc-dark.svg">
      <img src="src/Zinc/Assets/Brand/quadrant-zinc-light.svg" alt="Zinc" height="96">
    </picture>
  </a>
  <p align="center"><em>Every cell, exactly right.</em></p>
</div>

Zinc is a native terminal for Windows built around workspaces. It uses libghostty, the same terminal engine that powers [Ghostty](https://ghostty.org).

You can give each project its own workspace and split it into panes. Each pane has its own tabs, so you can switch between PowerShell and WSL on one side while keeping your dev server visible on the other.

<div align="center">

[![Download Zinc][downloads-badge]][downloads-link] [![Documentation][docs-badge]][docs-link] [![Roadmap][roadmap-badge]][roadmap-link] [![Website][website-badge]][website-link] [![Discord][discord-badge]][discord-link]


[downloads-badge]: https://img.shields.io/github/downloads/zerebos/zinc/total?label=Download%20Zinc&labelColor=0C110E&color=3DF2A0&style=for-the-badge&logo=data:image/svg+xml;base64,PHN2ZyB3aWR0aD0iNDgiIGhlaWdodD0iNDgiIHZpZXdCb3g9IjAgMCA0OCA0OCIgZmlsbD0ibm9uZSIgeG1sbnM9Imh0dHA6Ly93d3cudzMub3JnLzIwMDAvc3ZnIj4KPHBhdGggZD0iTTEyLjI1IDM4LjVIMzUuNzVDMzYuNzE2NSAzOC41IDM3LjUgMzkuMjgzNSAzNy41IDQwLjI1QzM3LjUgNDEuMTY4MiAzNi43OTI5IDQxLjkyMTIgMzUuODkzNSA0MS45OTQyTDM1Ljc1IDQySDEyLjI1QzExLjI4MzUgNDIgMTAuNSA0MS4yMTY1IDEwLjUgNDAuMjVDMTAuNSAzOS4zMzE4IDExLjIwNzEgMzguNTc4OCAxMi4xMDY1IDM4LjUwNThMMTIuMjUgMzguNUgzNS43NUgxMi4yNVpNMjMuNjA2NSA2LjI1NThMMjMuNzUgNi4yNUMyNC42NjgyIDYuMjUgMjUuNDIxMiA2Ljk1NzExIDI1LjQ5NDIgNy44NTY0N0wyNS41IDhWMjkuMzMzTDMwLjI5MzEgMjQuNTQwN0MzMC45NzY1IDIzLjg1NzMgMzIuMDg0NiAyMy44NTczIDMyLjc2OCAyNC41NDA3QzMzLjQ1MTQgMjUuMjI0MiAzMy40NTE0IDI2LjMzMjIgMzIuNzY4IDI3LjAxNTZMMjQuOTg5OCAzNC43OTM4QzI0LjMwNjQgMzUuNDc3MiAyMy4xOTg0IDM1LjQ3NzIgMjIuNTE1IDM0Ljc5MzhMMTQuNzM2OCAyNy4wMTU2QzE0LjA1MzQgMjYuMzMyMiAxNC4wNTM0IDI1LjIyNDIgMTQuNzM2OCAyNC41NDA3QzE1LjQyMDIgMjMuODU3MyAxNi41MjgyIDIzLjg1NzMgMTcuMjExNyAyNC41NDA3TDIyIDI5LjMyOVY4QzIyIDcuMDgxODMgMjIuNzA3MSA2LjMyODgxIDIzLjYwNjUgNi4yNTU4TDIzLjc1IDYuMjVMMjMuNjA2NSA2LjI1NThaIiBmaWxsPSIjM0RGMkEwIi8+Cjwvc3ZnPgo=
[downloads-link]: #installing

[docs-badge]: https://img.shields.io/badge/documentation-green?labelColor=0C110E&color=3DF2A0&style=for-the-badge&logo=readthedocs&logoColor=3DF2A0
[docs-link]: https://zincterminal.dev/docs

[roadmap-badge]: https://img.shields.io/badge/roadmap-green?labelColor=0C110E&color=3DF2A0&style=for-the-badge&logo=read.cv&logoColor=3DF2A0
[roadmap-link]: ROADMAP.md

[website-badge]: https://img.shields.io/badge/website-green?labelColor=0C110E&color=3DF2A0&style=for-the-badge&logo=firefoxbrowser&logoColor=3DF2A0
[website-link]: https://zincterminal.dev

[discord-badge]: https://img.shields.io/badge/discord-green?labelColor=0C110E&color=3DF2A0&style=for-the-badge&logo=discord&logoColor=3DF2A0
[discord-link]: https://discord.gg/FrcFNCaaBZ

</div>

<div align="center">
  <img src="https://github.com/user-attachments/assets/b063dd2c-835d-4424-a4d8-afebb85f4bec" alt="Zinc with panes in the card style. It shows a focused card with a Powerline prompt, a file tree, and a box-drawn test summary, beside two smaller cards with a git log and a dev server. Three workspaces run along the top, and one has a green mark because its command finished.">
</div>

## Why Zinc?

I didn't originally plan on writing my own terminal. I wanted to help bring Ghostty to Windows.

When the [Windows port was put on hold](https://github.com/ghostty-org/ghostty/discussions/2563#discussioncomment-18856338), I still wanted a native terminal with some of the features I'd gotten used to on macOS and Linux. I missed Kitty graphics. Windows Terminal didn't support the Kitty keyboard protocol at the time either, which caused problems with my favorite editor, [Flow](https://flow-control.dev/).

More than anything, though, I wanted a better way to organize all the terminals I had open.

One of the biggest inspirations for Zinc was [Muxy](https://muxy.app/). I liked how it handled workspaces, but each tab had its own set of splits. What looked like a couple of tabs could easily be ten terminals.

So I flipped it around and gave each pane its own tabs. Now I can see the whole layout at a glance.

I wrote a bit more about [how Zinc came together](https://zerebos.com/projects/zinc/), including how it went through three names in its first week.

## Features

**Workspaces.** Keep your workspaces in the sidebar or along the top of the window. When you reopen Zinc, it restores your layout and starts fresh shells in the folders you left them in.

**Shell integration.** Zinc sets up shell integration automatically for PowerShell, bash, zsh, and several other shells. Jump between prompts, copy the output of a single command, or click to move the cursor along the line you're typing. See [what works in each shell](https://zincterminal.dev/docs#shell-integration).

**Notifications.** If your tests fail in another workspace, Zinc marks both the tab and the workspace so you know where to look. Press `Ctrl+Shift+O` to find the tab. Tabs that need your attention come first. You can also enable Windows notifications.

**Rendering.** Zinc uses Ghostty's rasterizer to draw box lines, blocks, Braille, and Powerline separators cell by cell. To see why that matters, try increasing the line height with a box-drawn table on screen. The rows get farther apart, but the borders still meet. Zinc also supports inline images and animations through the Kitty graphics protocol.

**Settings.** Press `Ctrl+,` to preview fonts, browse roughly 1,200 color schemes, or try a shader. Each setting shows its config key.

**Windows integration.** Open a folder in Zinc from Explorer or bring up the quick terminal with a global keyboard shortcut. Zinc automatically finds WSL distributions, Git Bash, MSYS2, and SSH hosts. To set Zinc as your default terminal, you'll need Windows Terminal installed. Preview and Canary work too.

**Scripting.** Zinc comes with its own command-line tool, `zn`. You can script an entire workspace layout, send commands to individual terminals, and read their output. To get started, enable **Remote control** in `Settings > Advanced > Command line`.

## Installing

Zinc is free and open source. It runs on Windows 11 and Windows 10 version 2004 (build 19041) or later.

Screen readers can read tabs, menus, and Settings, but they can't read terminal output yet.

| Your PC | Installer | Portable ZIP |
| --- | --- | --- |
| x64 (most PCs) | [Zinc-win-Setup.exe](https://github.com/zerebos/zinc/releases/latest/download/Zinc-win-Setup.exe) | [Zinc-win-Portable.zip](https://github.com/zerebos/zinc/releases/latest/download/Zinc-win-Portable.zip) |
| ARM64 (Windows on Arm) | [Zinc-win-arm64-Setup.exe](https://github.com/zerebos/zinc/releases/latest/download/Zinc-win-arm64-Setup.exe) | [Zinc-win-arm64-Portable.zip](https://github.com/zerebos/zinc/releases/latest/download/Zinc-win-arm64-Portable.zip) |

The ARM64 build has had much less testing than x64.

**Installer.** Zinc installs just for you, so you don't need admin rights. It downloads updates in the background and lets you choose when to restart.

**Portable ZIP.** Extract the entire ZIP to any folder and run `zinc.exe`. To update, download a new ZIP from the [latest release](https://github.com/zerebos/zinc/releases/latest).

> [!NOTE]
> Zinc isn't signed yet, so you may see "Windows protected your PC" the first time you run it.

## Keyboard shortcuts

If you're coming from Windows Terminal, a lot of the default shortcuts should feel familiar.

| Action | Shortcut |
| --- | --- |
| Open a new workspace | `Ctrl+Alt+T` |
| Open a new tab in the current pane | `Ctrl+Shift+T` |
| Add a pane to the right | `Alt+Shift+Plus` |
| Add a pane below | `Alt+Shift+Minus` |
| Move between panes | `Alt` + arrow keys |
| Open the tab switcher | `Ctrl+Shift+O` |

Press `Ctrl+Shift+P` to open the command palette. You can search for an action, see its shortcut, and run it right from the palette.

To change a shortcut, go to `Settings > Keyboard` or edit the `[keys]` table in `config.toml`.

## Configuration

After building [Ghostty Config](https://zerebos.com/projects/ghostty-config/), I figured it'd be a little silly if I had to dig through a config file to change the font in my own terminal.

The first time you open Zinc, it'll ask you a few questions and save your answers to `%APPDATA%\Zinc\config.toml`. You can change those settings and plenty more in **Settings** (`Ctrl+,`) or edit the file directly.

You can mix and match, too. Zinc picks up changes as soon as you save the file. If you change a setting through the UI, Zinc leaves your comments and formatting alone.

See the [config reference](https://zincterminal.dev/docs/config) for a full list of settings and actions.

## Building from source

You'll need Windows, Git, the .NET 10 SDK, Zig 0.17.0, and PowerShell 7.4 or later.

To build and test Zinc for x64, run these commands from the root of the repository.

```powershell
pwsh scripts/build/libghostty.ps1
dotnet build
dotnet test
```

The first command fetches Ghostty and builds Zinc's native DLLs. If you're only changing C# or XAML, you can skip that step after the first build.

The development guide covers [building for ARM64](docs/development.md#building-for-arm64) and [running a dev build alongside an installed copy](docs/development.md#running-a-dev-build). For a tour of the codebase, see the [architecture guide](docs/architecture.md).

## Acknowledgments

Thank you to everyone who works on the open source projects that make Zinc possible, from [Ghostty](https://ghostty.org) for the terminal engine to [Heroicons](https://heroicons.com) for the little reset arrow in Settings.

You can find the [full list of projects and their licenses](https://zincterminal.dev/notices) on the website or in `Settings > About > Open-source software`.

## License

Copyright 2026 Zerebos. Zinc is licensed under the [Apache License, Version 2.0](LICENSE).

If you [distribute a fork](docs/development.md#forking), give it its own name and icon. Saying it's based on Zinc is fine.
