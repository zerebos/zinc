# How Zinc tracks shell commands

Run `git status` outside a repository and you'll see Git's error in the terminal. How does Zinc know to draw a red line alongside it? The shell tells Zinc where the command started and what exit code Git returned. Git could print the same message in another language and Zinc would draw the same line.

For setup and supported shells, see [Shell integration in the user guide](https://zincterminal.dev/docs#shell-integration).

## Following one command

The shell mixes a few escape sequences into its output. These are the OSC 133 marks you might see for `git status` in PowerShell, with the escape characters left out.

| Mark | What just happened |
| --- | --- |
| `133;A;aid=<pid>;redraw=0` | PowerShell is about to draw the prompt. |
| `133;B` | The prompt is on screen. Input starts here. |
| `133;C;cmdline_url=git%20status` | You pressed Enter. PowerShell is about to run `git status`. |
| `133;D;128` | Git exited with code 128. PowerShell is ready to draw the next prompt. |

A single read from ConPTY can contain the prompt, the input, and part of the output. `WriteWithMarks` in [TerminalSession.Commands.cs](../src/Zinc.Core/Terminal/TerminalSession.Commands.cs) feeds that buffer to libghostty in pieces so Zinc can read the cursor position at each mark. If it wrote the whole buffer first, every mark would point at the end of the output.

Zinc needs two details beyond the positions.

- **What ran?** When C includes `cmdline_url`, Zinc decodes it for the command list, palette, and notifications. With a plain C, Zinc reads the input cells between B and C. It reads one row at a time so the blank space at the end of a short line doesn't cut off a multi-line command.
- **Did it work?** libghostty ignores the status on D, so [ShellMarks.cs](../src/Zinc.Core/Terminal/ShellMarks.cs) parses it for failure bars and notifications. A D without a status means the command finished and the result is unknown. Zinc checks `TerminalControl.RunningCommand` when deciding whether to warn you about closing a pane between C and D.

The shell reports its working folder separately. OSC 7 takes a URI like `file://host/home/me/my%20project`. Zinc's scripts percent-encode spaces, `#`, and non-ASCII characters. Windows shells can send a path directly with OSC 9;9. [ShellDirectory.cs](../src/Zinc.Core/Terminal/ShellDirectory.cs) also handles MSYS paths like `/c/src` and paths inside WSL distributions.

## How each shell gets its marks

[ShellIntegration.Prepare](../src/Zinc.Core/Terminal/ShellIntegration.cs) sets up the command line and environment before Zinc starts the shell. If you're tracking down a missing command, first check whether the shell supplies the text or Zinc has to read it off the screen.

| Shell | Where the marks come from | Command text |
| --- | --- | --- |
| PowerShell | [zinc.ps1](../assets/shell-integration/pwsh/zinc.ps1) after the profile | PSReadLine |
| Bash | [zinc.bash](../assets/shell-integration/bash/zinc.bash) | Input cells at `PS0` |
| OSH | The Bash script in WSL | Input cells after Enter |
| zsh | [zinc.zsh](../assets/shell-integration/zsh/zinc.zsh) or the prompt theme | `preexec` with Zinc's script |
| cmd | `PROMPT` | Input cells after Enter |
| cmd with Clink | [zinc.lua](../assets/shell-integration/clink/zinc.lua) | `clink.onendedit` |
| Elvish on Windows | [zinc.elv](../assets/shell-integration/elvish/zinc.elv) | The line returned by the editor |
| fish 4.3 | Built in | `cmdline_url` |
| Nushell 0.116 | Built in | Input cells at C |

### PowerShell

Zinc passes the script as text through `-NoExit -Command` to both `pwsh.exe` and `powershell.exe`. If a profile already uses `-NoExit -Command` to set up a developer shell, Zinc appends its script after that setup. It leaves one-off commands and script files alone.

The prompt wrapper checks for existing OSC 133 marks and preserves `$?`. A successful command gets status 0. On failure the wrapper uses a nonzero `$LASTEXITCODE` if available, otherwise 1.

It matters where B goes. Putting it in the prompt string breaks PSReadLine's redraw after a failed command. Instead, Zinc wraps `PSConsoleHostReadLine`, writes B before reading the line, then sends the line with C. Without PSReadLine the prompt supplies B, but there's no wrapper to send C.

### Bash and OSH

When Zinc launches Git Bash or MSYS2's `bash.exe` directly, it starts `bash --posix` with `ENV` pointing at [startup.bash](../assets/shell-integration/bash/startup.bash). That gives Zinc control over which script runs last. The script leaves POSIX mode and reads the usual startup files.

- Login shells read `/etc/profile` and the first available file from `~/.bash_profile`, `~/.bash_login`, and `~/.profile`.
- Other interactive shells read `/etc/bash.bashrc` and `~/.bashrc` (or the file named by `--rcfile`).

The script fixes up `HISTFILE` and loads `zinc.bash` last. In WSL or behind a launcher, Zinc has to use `PROMPT_COMMAND` to load the script. A startup file that replaces `PROMPT_COMMAND` can drop the integration there.

Bash prints `PS0` just before running a command. It can send C there, but the command text isn't available. Zinc marks continuation prompts with `133;P;k=s` and B around `PS2` so the prompt itself stays out of the captured text.

OSH never prints `PS0`, so it uses the same Enter handling as cmd. The check for existing marks also silences errors from `declare -f`, which needs function names in OSH. Zinc doesn't set up YSH.

### cmd and Clink

Plain cmd has no hook before a command runs. Zinc wraps `PROMPT` to send D without a status, A with `zinc_c=enter`, the folder, and B. The session recognizes that flag (`TerminalSession.COnEnter`) and supplies C at the first line break in the output after you press Enter. That's enough to record `git status`, but plain cmd can't tell Zinc to draw the red line.

Clink can report the result. Zinc puts its Lua script on `CLINK_PATH` and enables it with `ZINC_CMD_PROMPT`. An early filter strips the marks from `PROMPT` to avoid duplicates. `onbeginedit` sends A and the folder. `CLINK_PROMPT_SUFFIX` adds B after all the filters, even if a theme replaced the prompt. `onendedit` sends C with the command text after the line break.

Try running a failing command followed by `echo hello`. The echo succeeds, but `os.geterrorlevel()` still returns the previous error. To avoid marking both commands as failures, `keepsErrorlevel` omits the status on D for empty lines and simple `echo`, `title`, `rem`, and `cls` commands. Lines containing `&` or `|` can run other commands, so they keep the status.

### zsh

Zinc points `ZDOTDIR` at its own [.zshenv](../assets/shell-integration/zsh/.zshenv), which restores the user's setting and loads their startup file. The integration checks for marks and folder reports the prompt already supplies (Powerlevel10k can provide its own).

The script opens `/dev/tty` with `sysopen -o cloexec` so the marks still reach the terminal when a hook redirects stdout. If that fails, it falls back to stdout.

Plugins can also call `precmd` while the line editor is active. That's a redraw. Sending D would finish a command early, so the hook checks `zle` and only puts B back if the theme rebuilt the prompt.

### Elvish

Zinc starts an interactive `elvish.exe` with `-rc` pointing at its script. The script evaluates the user's `$runtime:rc-path` (or a custom rc passed through `ZINC_ELVISH_RC`) and exposes its names with `edit:add-vars`. It sends A before reading input, C with the line afterward, and D after execution. Failures use the external program's exit code when available, otherwise 1. There's no B.

This works when Zinc starts Elvish directly. It can't supply `-rc` to a shell started inside WSL.

### fish and Nushell

Neither needs a Zinc script in the versions we've traced. Here's what to expect when comparing a new trace with those runs.

- **fish 4.3** (Homebrew on Fedora in WSL) sent `A;click_events=1`, B, C with `cmdline_url`, D with a status, and OSC 7 for the folder.
- **Nushell 0.116** redrew `A;k=i;click_events=1`, the right prompt (`P;k=r`), and B on every keystroke. It sent a plain C and a status on D. Reading the cells preserved semicolons and double spaces. Nushell also sent OSC 2 for the title and used OSC 7 on Linux and OSC 9;9 on Windows for the folder. Check `$env.config.shell_integration` for those settings. Its `633;E` command text is specific to VS Code (`TERM_PROGRAM=vscode`).

Zinc skips the Bash and zsh startup variables when it recognizes fish or Nushell. That includes WSL commands like `wsl.exe -- fish` and the equivalent forms with `-e` or `--exec`. Plain `wsl.exe` doesn't reveal the distro's login shell. If that's fish or Nushell, the variables stay in its environment because neither runs the scripts that clean them up.

## When the prompt moves

**Nested shells.** Start zsh inside Bash and the next A belongs to zsh while Bash is still waiting for it to exit. The session compares the options on A, including `aid` when present, to recognize a new shell or a return to an outer one. It tracks up to eight nested levels. Shells with identical marks can be hard to tell apart.

**Clicking in the input.** With `click_events=1`, Zinc sends a press and a release. Nushell ignores later clicks if it only gets the press. With `cl=line` or just a B, Zinc can move the cursor with arrow keys. A click past the text lands at the end of the input. That keeps spaces left by zsh autosuggestions and a distant Powerlevel10k frame out of the way.

**A prompt halfway across a line.** Try a PowerShell `prompt` function that prints with `Write-Host` and returns an empty string. A arrives *after* the visible prompt. By default libghostty starts a fresh line for A or N at that column. ConPTY never sees that cursor move, so everything PSReadLine draws ends up a row too low.

Zinc passes a mid-line A or N to libghostty as P instead. The recorded column is where the mark landed, but prompt jumps, failure bars, and scrollbar ticks only need the row. B still tells Zinc where typing starts.

**Resizing a pane.** Narrow a pane with a full-width Powerlevel10k frame. The old frame wraps onto extra rows. When zsh redraws, it only moves up as many rows as it originally drew. Unless the terminal clears the rewrapped prompt, a copy stays behind.

The libghostty C API assumes the shell won't redraw. Zinc supplies `redraw=1` when the prompt doesn't say. Bash specifies `redraw=last` because Readline redraws only the last line. PowerShell, cmd, and Clink specify `redraw=0`. When checking a libghostty update, make sure wrapped rows still count as continuations. If each row looks like a prompt start, clearing misses the upper rows. See [Resizing the terminal](architecture.md#resizing-the-terminal) for why Zinc waits for a resize to settle.

## Checking a change

Set `ZINC_TRACE` to a file path before starting a [dev build](development.md#running-a-dev-build). Run a successful command and a failing one, then check the raw output for A through D. If C has no text, check where B landed. If the command appears twice, check the theme's hooks for a second set of marks. Traces can include private commands and output, so check the file before sharing it.

[ShellInjectionTests.cs](../tests/Zinc.Tests/ShellInjectionTests.cs) covers startup arguments and environment variables. [ShellIntegrationTests.cs](../tests/Zinc.Tests/ShellIntegrationTests.cs) covers the marks. For prompt behavior, start with [NestedShellTests.cs](../tests/Zinc.Tests/NestedShellTests.cs), [PromptFreshLineTests.cs](../tests/Zinc.Tests/PromptFreshLineTests.cs), and [PromptRedrawTests.cs](../tests/Zinc.Tests/PromptRedrawTests.cs).

## Comparing Zinc with Ghostty

For the version Zinc builds against, see `external/ghostty/src/termio/shell_integration.zig` and `external/ghostty/src/shell-integration/`. The Ghostty app handles some of this work outside libghostty, including clicks at the prompt.

Both use the `--posix` startup trick for Bash and `ZDOTDIR` for zsh. Ghostty's scripts send plain C and use `kitty-shell-cwd://` for raw paths. Its Bash script marks each line of a multi-line `PS1`. Zinc keeps the first row as the prompt start when ConPTY repaints it. Ghostty has no corresponding scripts for PowerShell, cmd, or OSH.

Ghostty loads fish through `vendor_conf.d` and enables click events from fish 4.1. Older fish versions without built-in marks get none in Zinc. Adopting that approach would mean passing `XDG_DATA_DIRS` through `WSLENV` and exporting it from Bash and zsh for child shells, keeping `/usr/local/share:/usr/share` when unset.

Ghostty's Nushell module (`vendor/autoload` plus `--execute 'use ghostty *'`) handles SSH and sudo. Its Elvish integration requires `use ghostty-integration` in `rc.elv`.

| Ghostty feature | Ghostty default | How Zinc handles it |
| --- | --- | --- |
| `cursor` | On | `cursor-style-at-prompt` follows prompt marks and defaults to `same`. A program can override the shape with DECSCUSR. |
| `title` | On | [ShellTitle.cs](../src/Zinc.Core/Terminal/ShellTitle.cs) uses the folder at the prompt and the command while it runs. `shell-titles` defaults to on. A program's own title takes precedence. |
| `path` | On | Zinc appends the folder containing `zn` to `PATH`. In WSL the Bash and zsh scripts use `ZINC_ZN` to define `zn`. |
| `sudo` and `ssh-terminfo` | Off | Zinc has no custom terminfo entry to preserve under sudo or install remotely. |
| `ssh-env` | Off | Zinc leaves `ssh` alone. It doesn't forward `COLORTERM` or `TERM_PROGRAM` to the remote host. |
