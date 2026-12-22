Zinc {version}
A native terminal for Windows built around workspaces. Zinc uses libghostty,
the same terminal engine that powers Ghostty.

https://zincterminal.dev
https://github.com/zerebos/zinc

Getting started

  Using the portable zip? Right-click it, choose "Extract All", then open
  Zinc.exe in the extracted folder. Keep the other files alongside it.

  Try out panes and tabs in your first workspace with this short tutorial.
  https://zincterminal.dev/docs/getting-started

  Ctrl+,          Open Settings
  Ctrl+Shift+P    Open the command palette
  Ctrl+Alt+T      Open a new workspace

  To make Zinc your default terminal, turn on "Default terminal app" under
  Settings > General > Windows integration. This requires Windows Terminal.

Updates

  Installed copies check for updates after startup and once a day after that.
  When a download finishes, choose "Restart Zinc" or "Install when I quit".

  Closing the last window can leave Zinc running. If you still see its icon
  in the system tray, right-click it and choose "Quit Zinc".

  Check manually or turn off automatic checks in Settings > About > Updates.

  Portable copies don't update themselves. Download the latest zip and
  extract it to a new folder.
  https://github.com/zerebos/zinc/releases/latest

Settings and files

  Installed and portable copies share the same settings by default.
  Paste %APPDATA%\Zinc into the File Explorer address bar to find them.

  config.toml     Settings and keyboard shortcuts
  themes\         Your color schemes
  shaders\        Your shaders
  session.json    Saved window and workspace layout
  logs\zinc.log   Debug log (when enabled)
  crash.log       Crash reports

  To edit config.toml, go to Settings > General > Configuration and choose
  "Open in editor" next to "Config file".

Troubleshooting

  If Zinc won't start, check %APPDATA%\Zinc\crash.log. Zinc records crashes
  even when the debug log is off.

  Links can wrap across lines. If a program inserts a line break in a URL,
  only the part before the break is clickable.

  Git Bash and MSYS2 can slow down when a command prints a lot of output,
  especially in color.

  More troubleshooting tips
  https://zincterminal.dev/docs#troubleshooting

Reporting a problem

  Turn on "Debug log" in Settings > Advanced > Troubleshooting. Reproduce
  the problem, then choose "Copy log". You can turn logging off afterward.

  Check the log for private details like folder names and window titles
  before sharing it. Include what you did and what happened in your report.
  https://github.com/zerebos/zinc/issues/new/choose

  Report security problems privately.
  https://github.com/zerebos/zinc/security/advisories/new

Removing Zinc

  Installed copy     In Windows Settings, find Zinc under Apps and choose
                     "Uninstall". This also removes the Windows integration
                     for that copy.
  Portable copy      Quit Zinc and delete the folder you extracted it to.

  Your files stay in %APPDATA%\Zinc. Before deleting that folder, check
  whether another copy of Zinc uses it.
