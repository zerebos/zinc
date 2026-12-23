# How Zinc works

If you're new to the codebase, start with how a workspace fits together, then follow a key press from the keyboard to the screen. If you're looking for a particular file, skip to [Where things live](#where-things-live).

[Core](#what-goes-in-core) · [Terminal sessions](#terminal-sessions) · [Layout and panes](#layout-and-panes) · [Drawing](#drawing) · [UI thread](#the-ui-thread-and-the-dispatcher) · [WinUI quirks](#winui-quirks) · [Publishing](#the-published-app)

For build instructions, see the [development guide](development.md). For installers and updates, see the [release guide](releasing.md).

## Workspaces, panes, and terminals

Say you're running a build and a dev server in separate tabs on the left, with Git open on the right. That's one workspace, two panes, and three terminals.

```mermaid
flowchart TD
    W[Workspace] --> L[Left pane]
    W --> R[Right pane]
    L --> B[Build tab]
    L --> S[Server tab]
    R --> G[Git tab]
```

In [Workspace.cs](../src/Zinc.Core/Panes/Workspace.cs), each leaf of the `PaneTree` holds a `TabGroup`. That's a pane, even if it has only one tab or the tab strip is hidden. Splitting a pane changes the tree. Opening a tab in an existing pane changes just that group.

Each group remembers which tab it's showing (`TabGroup.Active`). The workspace remembers which pane has focus (`Workspace.ActiveGroup`). Put those together and you have `Workspace.Active`, the terminal that gets keyboard input. In the example above, Git can be visible without having focus.

In the WinUI app, `MainWindow` pairs each workspace with a `WorkspaceTab` and builds the layout from the tree. `GroupView` draws a pane's frame and tab strip. Each `TerminalTab` has its own `TerminalControl`, which manages the lifetime of its `TerminalSession`. Switch to the server tab and the build keeps running. Git stays in view on the right.

## From a key press to the screen

Press the Up Arrow at a PowerShell prompt and you'll usually see the last command you ran. PowerShell knows your command history. Zinc needs to tell it which key you pressed, then draw what it sends back.

```mermaid
sequenceDiagram
    participant UI as UI thread
    participant Session as TerminalSession
    participant PTY as ConPTY
    participant Shell as PowerShell
    UI->>Session: TerminalControl sends Up Arrow
    Session->>PTY: Check console input mode
    PTY-->>Session: Console records or VT input
    Note over Session: Encode the key
    Session->>PTY: Write input
    PTY->>Shell: Deliver key
    Shell->>PTY: Redraw the command line
    PTY->>Session: Read output on the reader thread
    Note over Session: libghostty updates the screen
    UI->>Session: TerminalRenderer updates its render state
    Note over UI: Draw with Win2D
```

A shortcut that Zinc handles stops in the app. For keys headed to the terminal, [KeyDecision.Route](../src/Zinc.Core/Input/KeyDecision.cs) decides whether to wait for Windows to deliver a character or ask libghostty to encode the key. Ordinary text usually takes the character path. For a key like Up Arrow, the bytes depend on the keyboard modes the program has enabled.

- **ConPTY** connects Zinc to the console program. Zinc ships the version from Windows Terminal (`conpty.dll` and `OpenConsole.exe` from `Microsoft.Windows.Console.ConPTY`) and falls back to the Windows version if those files are missing.
- **libghostty-vt** parses the output and keeps track of the screen, scrollback, and selection. It also reflows text on resize and encodes keys, mouse events, and pastes. Zinc calls `ghostty-vt.dll` through P/Invoke.
- **Win2D** draws the backgrounds as a bitmap and the text as a batch of sprites. Zinc caches glyphs in a texture called a glyph atlas, including fallback glyphs from DirectWrite. For box drawing, blocks, Powerline, and Braille, `zinc-sprite.dll` uses Ghostty's rasterizer to fit each glyph to the cell.

The reader can keep processing output while a tab is hidden. When you switch back, the renderer can draw the current screen without replaying everything the program printed.

## What goes in Core

**If you can test a decision without a window, put it in `Zinc.Core` and write a test for it.** The test project loads Core directly. A decision buried in a WinUI event handler is out of reach of those tests.

| Decision in Core | Work in the app |
| --- | --- |
| `KeyDecision` chooses how to handle a key. | `TerminalControl` reads the Windows event and follows that decision. |
| `PaneTree` records how the panes are split. | `MainWindow` builds the nested grids and attaches the pane hosts. |
| `TabGroup` tracks the active terminal. | `GroupView` shows the corresponding tab and terminal. |

Some existing handlers still make decisions themselves. If you're adding a second way to do something, check the first one. For example, a keyboard shortcut and a palette command that select a workspace by number should agree on whether the new-workspace page counts. Put that rule in one place and test it there.

[CoreReferencesTests](../tests/Zinc.Tests/CoreReferencesTests.cs) checks the compiled assembly for references to WinUI (`Microsoft.UI`), Windows UI types (`Windows.UI`), and Win2D (`Microsoft.Graphics.Canvas`). It can't tell whether a decision belongs in Core. That's a code review question.

Core can call Windows APIs. Keep those calls in focused types like `ConPty`, `Keyboard`, and `UserPath`. Key bindings also use `VirtualKey`, and `KittyImages` uses the WinRT image decoder. In the app, keep Windows integrations in their own types too, like `TrayIcon`, `HotkeyListener`, `JumpListWriter`, and `TaskbarProgress`.

## Where things live

### Terminal and application logic

Paths here are relative to [src/Zinc.Core](../src/Zinc.Core).

| Area | Start here |
| --- | --- |
| Workspaces and panes | [Panes/](../src/Zinc.Core/Panes) for the tree, tab groups, initial layout, and workspace appearance. [Session/](../src/Zinc.Core/Session) for `session.json`, restoring layouts, recents, and reopening closed workspaces or windows. |
| Terminal sessions | [Terminal/TerminalSession.cs](../src/Zinc.Core/Terminal/TerminalSession.cs) and its partials own the libghostty terminal, encoders, and `ConPty`. They handle callbacks, schemes, Find, prompt clicks, notifications, and command tracking. |
| Shell integration | `Terminal/ShellIntegration.cs` and `Terminal/ShellMarks.cs` work with the scripts in [assets/shell-integration](../assets/shell-integration). For starting directories, see `ShellDirectory`, `WorkspaceFolder`, and `NewTerminalStart`. |
| Other terminal features | [Terminal/](../src/Zinc.Core/Terminal) also handles Kitty images, links, file drops, and benchmark workloads. |
| Ghostty bindings | [Ghostty/](../src/Zinc.Core/Ghostty) contains `Native.cs`, the version check in `LibraryVersion.cs`, and `Sprites.cs`. Regenerate `GhosttyKey.g.cs` with `scripts/build/gen-keys.ps1`. |
| Windows integration | [Pty/](../src/Zinc.Core/Pty) handles the pseudoconsole, child process, reader thread, environment, default terminal, user `PATH`, and install cleanup. [Shell/](../src/Zinc.Core/Shell) covers Explorer and jump list content. |
| Input and commands | [Input/](../src/Zinc.Core/Input) for key bindings, sequences, and `Actions.cs`. [Commands/](../src/Zinc.Core/Commands) for palette filtering and history. |
| Settings and profiles | `Config.cs` holds resolved settings. `ConfigFile.cs` reads profiles and renamed keys, `ConfigEditor.cs` edits the file in place, `ProfileDiscovery.cs` finds shells, and `ShellResolver.cs` picks one to start. |
| Settings editors | [Settings/](../src/Zinc.Core/Settings) for the catalog, settings writer, shortcut editor, and scheme files. [Shaders/](../src/Zinc.Core/Shaders) for the shader library. |
| App-wide services | Look in the project root for `Log.cs`, `AppFolders.cs`, `FirstRun.cs`, `UpdateFeed.cs`, `ReleaseNotes.cs`, and `ReferenceExport.cs`. |

Two details are easy to miss when changing settings or commands.

- **Reading config files.** An editor may still be saving when Zinc notices a change. `ConfigFile.ReadShared` opens config and scheme files with shared access and retries briefly. If the config still can't be read, Zinc reports the error. Silently loading defaults would make the user's settings appear to vanish.
- **Palette history.** Zinc saves command IDs in `session.json`. Registered actions use `Actions.Format` so different arguments count separately. Profile commands include the profile ID. Give palette-only commands stable IDs. Leave the ID null for transient entries like open tabs and answers to prompts.

### Windows and controls

Paths here are relative to [src/Zinc](../src/Zinc).

| Area | Start here |
| --- | --- |
| Startup and shutdown | `App*.cs` connects services including `TrayIcon.cs`, `Updater.cs`, `CliServer.cs`, and the jump list. |
| Workspaces | `MainWindow*.cs` handles the sidebar, workspace tabs, dragging, menus, palette, start page, quick terminal, and title bar. `GroupView*.cs` handles the individual pane frames. |
| Terminal input | `Terminal/TerminalControl*.cs` manages the session, keyboard, mouse, IME, scrollbar, Find, and menus. |
| Rendering | `Terminal/TerminalRenderer*.cs`, `GlyphAtlas.cs`, `SwapChainSurface.cs`, `GraphicsDevice.cs`, and `ShaderPass.cs`. |
| Settings and welcome | `SettingsWindow*.cs` builds Settings in code. `WelcomeWindow.cs` opens on first run and from the palette. |
| Appearance | `Brand.cs` defines theme colors. `Assets/` holds images. `WindowIcon.cs` selects the right `.ico` frame for the window's DPI because `AppWindow.SetIcon` rescales a single frame and blurs the 16-pixel icon. |

### The CLI, tests, and build

[Zinc.Cli](../src/Zinc.Cli) builds `zn`, the command-line client. The server runs in the app. The client compiles four files from [Zinc.Core/Cli](../src/Zinc.Core/Cli) as linked source (`CliProtocol`, `CliPipe`, `CliCommandLine`, and `CliText`). Keep those files independent of the rest of Core.

- [tests/Zinc.Tests](../tests/Zinc.Tests) includes unit tests, ABI checks against libghostty's type manifest, and session tests that run real shells on ConPTY.
- [Zinc.Native.targets](../src/Zinc.Native.targets) copies the native DLLs and bundled ConPTY into the app and test projects.
- [native-src/](../native-src) contains the C interfaces to Ghostty's sprite code, glslang, and SPIRV-Cross. The build applies the patches in [patches/ghostty/](../patches/ghostty).
- [assets/](../assets) contains the bundled fonts, color schemes, shaders, shell integration scripts, and licenses. See [The scripts](development.md#the-scripts) for build, development, and release tools.

## Terminal sessions

Each running terminal has a [TerminalSession](../src/Zinc.Core/Terminal/TerminalSession.cs). It owns the libghostty terminal that tracks what's on screen and the [ConPty](../src/Zinc.Core/Pty/ConPty.cs) that connects it to the program. The program can keep writing output while another tab has focus.

### Starting a session

Zinc can start a program itself or accept a console from Windows as the default terminal. In both cases, `TerminalSession.Attach` subscribes to output and exit events. The timing differs.

- **New process.** `TerminalSession.Start` builds the child's environment without changing Zinc's own. The `ConPty` constructor launches the program and starts the reader and exit threads before returning. That leaves a window where output or an exit event can arrive before the session subscribes.
- **Console handoff.** The threads wait until `Attach` has subscribed and calls `ConPty.Begin`. Resize the session after handoff so the program learns the pane's dimensions.

A handed-over console uses separate input and output pipes, just like one Zinc creates. Windows Terminal uses a single duplex pipe for handoff. With a synchronous duplex handle, a pending read would block Zinc's first write. If the console was waiting for a reply before sending more output, neither side could proceed.

### Threads and the terminal lock

Each ConPTY has a reader thread. It reads a block of output, passes it to `TerminalSession.OnPtyOutput`, and waits for that call to return before reading again. The UI thread can be drawing a frame or encoding a key at the same time.

**Hold `TerminalSession.Lock` whenever you access a live libghostty terminal.** A read can race the next write, and some values stop being valid as soon as the terminal changes. For example, keep the lock from the moment you resolve a grid reference through the selection gesture and the call that sets `OPT_SELECTION`.

[WriteWithMarks](../src/Zinc.Core/Terminal/TerminalSession.Commands.cs) splits output at shell integration marks. That lets Zinc record where a command starts or ends before later output moves the cursor. See [Shell integration](shell-integration.md) for what each shell sends.

### Callbacks during a write

libghostty can call Zinc in the middle of `vt_write` or a resize, on whichever thread holds the lock. **Don't call back into the terminal from a callback.** For a size query, use the dimensions the session already saved. For a change the UI needs to see, record it and wait for the write to finish.

A program that sets its title on every line is a good example.

1. The title callback sets `_titleDirty`.
2. Once the write finishes, the session checks the flag under the lock. If a title notification is already pending, it doesn't queue another.
3. After releasing the lock, the session raises `TitleChanged` if needed. `TerminalControl` queues work on the UI thread.
4. `TakeTitle` reads the latest title. The next change can now trigger another notification.

### Closing a session

When the **program exits**, `ConPty.WaitForExit` gets the exit code and closes the pseudoconsole. Closing flushes the remaining output and breaks the pipe. The exit thread waits up to two seconds for the reader to finish before raising `Exited`.

When **you close the tab**, `ConPty.Dispose` terminates the process if the console is still open and queues the close on the thread pool. Both paths can reach `Close`, but only the first caller closes the handles.

Never close the pseudoconsole on the reader thread. Windows can wait for that same thread to drain the output pipe. Closing on the UI thread can freeze the window while it waits.

A resize, wheel event, or final block of output can still arrive during teardown. `TerminalSession.Dispose` sets `_disposed` and frees the native terminal under the same lock.

Check `_disposed` **inside** the lock before touching the terminal. If it's closed, return early or give the caller an empty result. Code outside the session checks `IsDisposed` under that lock too. Add new public methods that access the terminal to [ClosedSessionTests](../tests/Zinc.Tests/ClosedSessionTests.cs).

## Keyboard input

Windows can deliver a single keystroke as `KeyDown`, then `WM_CHAR`, then `KeyUp`. If Zinc handles a shortcut or encodes the key on `KeyDown`, forwarding the character as well would send it twice.

[TerminalControl.Keyboard.cs](../src/Zinc/Terminal/TerminalControl.Keyboard.cs) sets `_charHandledByKeyDown` when it handles the key and clears it on release. A character can also arrive on its own, particularly from an on-screen keyboard or automation. Zinc forwards those characters, including control characters.

Windows reports AltGr as Ctrl+Alt. With the Kitty keyboard protocol off, `KeyDecision.Route` lets Windows deliver printable Ctrl+Alt combinations as text. Otherwise, typing a character like `@` on some layouts could send a shortcut to the shell.

### Choosing how to send a key

Press `Shift+Enter` in PowerShell and PSReadLine can start a new line. A carriage return alone loses the Shift key. A Win32 input record (`CSI Vk ; Sc ; Uc ; Kd ; Cs ; Rc _`) carries the virtual key, scan code, character, press or release, modifier state, and repeat count.

Two different modes matter here. ConPTY requests mode 9001 so it can accept records from Zinc. The program inside the console separately decides whether to read records or VT input. WSL and SSH usually read VT input. Sending records for those programs would leave ConPTY to encode the keys again, and its encoder doesn't support modifyOtherKeys or the Kitty keyboard protocol.

[TerminalSession.SendKeyPress](../src/Zinc.Core/Terminal/TerminalSession.cs) handles this in three steps.

1. If the key might need a record, ask conhost how the program reads input **before taking the terminal lock**. A program flooding the output pipe can leave conhost waiting for the reader to drain it. The reader needs that lock to make progress.
2. Under the lock, read the current state of mode 9001 and the Kitty keyboard flags. The reader updates both under this same lock. When mode 9001 is on, the program reads records, and Kitty is off, Zinc passes the Windows key data to libghostty with `GHOSTTY_KEY_ENCODER_OPT_WIN32_INPUT`. Ordinary text can still arrive through `WM_CHAR`.
3. Remember what the release needs, then let go of the lock before writing the bytes to the pipe. A release goes as a record only if the press did and mode 9001 is still on with Kitty off. Kitty releases need the unshifted code point from the press because Windows doesn't supply it on key-up.

### When focus changes mid-keystroke

Press Enter to accept a rename and the text box closes on `KeyDown`. By the time Windows delivers the carriage return, the terminal has focus again. Sending it to the shell could run whatever was sitting at the prompt.

When the terminal gets focus, it records any held Enter, Escape, Tab, or Backspace keys in `_foreignKeys`. It ignores their characters and releases. A fresh `KeyDown` in the terminal clears that key from the set. This also covers the command palette. Posted input leaves keyboard state unchanged, so it doesn't trigger this guard.

## Selecting text

[TerminalControl.Mouse.cs](../src/Zinc/Terminal/TerminalControl.Mouse.cs) captures the pointer when a drag starts. [SelectionGesture](../src/Zinc.Core/Terminal/SelectionGesture.cs) passes Ghostty both the pointer position in pixels and the nearest cell in the viewport. The cell stays inside the grid even when the pointer moves past the pane.

Ghostty remembers where the drag started after you release the mouse button. With an active selection, <kbd>Shift</kbd>+click resumes the drag so a double-click still selects whole words and a triple-click selects whole lines. If you selected a command's output instead, Zinc starts the drag at the first cell of that output.

When you extend a character selection with <kbd>Shift</kbd>, the selection includes the cell under the pointer throughout the drag. When a program tracks the mouse, <kbd>Shift</kbd> bypasses mouse reporting and starts a fresh selection.

Holding <kbd>Alt</kbd> when you press the mouse button starts a rectangle. <kbd>Shift</kbd> keeps an existing rectangle, and <kbd>Alt+Shift</kbd> turns an ordinary selection into one. In a program that tracks the mouse, <kbd>Alt+Shift</kbd> starts a new rectangle.

Zinc uses Ghostty's tracked anchor and the cell under the pointer as opposite corners. Including both cells lets you drag straight down to select a single column. When copying a rectangle, the formatter keeps each visible row on its own line, even if the text wrapped.

At the top or bottom edge, Ghostty asks for autoscroll. Each tick takes a viewport coordinate because Ghostty scrolls one row *before* looking up the cell under the pointer. A grid reference from the previous frame would point at the wrong row.

Dragging farther past the edge sends more ticks per frame. A maximized pane can leave no room to do that, so holding the pointer at the edge also speeds up scrolling after a second.

## ConPTY

### Which ConPTY is running?

The ConPTY package chooses an `OpenConsole.exe` based on `$(Platform)` in its `.props` file, before the project sets its platform. [Zinc.Native.targets](../src/Zinc.Native.targets) sets the `ConptyRequires*Host` properties explicitly. If the matching host is missing from the output (for example, `x64\OpenConsole.exe`), Zinc quietly falls back to the Windows copy. Console handoff and grapheme widths depend on the bundled version.

Both sides need to agree on how many cells a character occupies. Zinc creates the bundled ConPTY with `PSEUDOCONSOLE_GLYPH_WIDTH_GRAPHEMES` and enables grapheme clustering (mode 2027) in libghostty to match. With the Windows fallback, Zinc leaves that mode off by default.

### Win32 input mode

At startup, ConPTY requests Win32 input mode (`CSI ? 9001 h`). This lets Zinc send console key records alongside ordinary VT input. Until ConPTY sees its first record, it can mistake a cursor position report (`CSI row ; col R`) for F3 with modifiers. Both use the same sequence. Zinc sends a key release with no key as soon as the mode turns on.

Conhost doesn't tell Zinc when a program changes how it reads input. [ConsoleInputMode](../src/Zinc.Core/Pty/ConsoleInputMode.cs) briefly attaches Zinc to the console, reads the mode from `CONIN$`, then detaches. A process can attach to only one console at a time, so `ConsoleInputMode.Gate` serializes those reads across panes.

Attaching resets the process's control handlers. Zinc registers its handler for `Ctrl+C` and `Ctrl+Break` immediately after attaching. Closing the console while Zinc is attached could terminate Zinc too. `ConPty` blocks new reads and waits for any read in progress to leave the gate before closing the console.

After that first record, ConPTY can hold back input that looks like the start of an escape sequence. [Win32InputMode](../src/Zinc.Core/Pty/Win32InputMode.cs) handles the exceptions in two places.

| Path | What Zinc sends in Win32 input mode |
| --- | --- |
| `ConPty.InputRecords` | For VT input, a lone Escape and supported Alt combinations go as records so ConPTY forwards them immediately. In this path Alt+Escape becomes two Escape presses because conhost drops an Escape record with Alt held. Other bytes pass through unchanged. |
| `ConPty.WriteReply` | Kitty graphics replies use an APC string, which ConPTY can drop for programs that don't read VT input. Zinc sends a press and release for each character. Other replies go through unchanged. |

ConPTY asks its own questions too, including device attributes at startup and cursor position when it loses track of the cursor. It recognizes the replies in the input stream and consumes them. If Zinc converted those replies to key records, they'd reach the program instead and ConPTY would keep waiting.

### Resizing the terminal

Drag the edge of a window and the text reflows as you go. `TerminalSession.Resize` updates libghostty immediately but waits for 100 ms without another resize before telling ConPTY. Otherwise, a prompt like Powerlevel10k can redraw at every intermediate width and leave old copies behind.

Layout animations can request `atOnce` to skip the delay so the program repaints during the move. Tests that check the child's size need to account for the timer. `PtyResizeSettle` controls the delay.

ConPTY keeps its own screen without scrollback. Zinc disables `ResizePullScrollback` when it creates the terminal so libghostty won't pull old lines back onto the screen when the pane grows taller. That keeps the two screens aligned.

### When output looks slow

Check how much time the reader spends waiting for data before optimizing the renderer. Git Bash and MSYS2 programs can issue a console call per line. Running `seq 1 200000` that way can mean 200,000 tiny writes, with Zinc idle between them. At the other extreme, ConPTY can take in a large write before emitting any of it. That shows up as a pause between batches.

### Mouse reports and inline images

ConPTY passes SGR and SGR-pixel mouse sequences through to WSL unchanged. It also passes Kitty graphics sequences through, but it doesn't account for how placing an image moves the cursor.

Unless the program sends `C=1`, Zinc moves the cursor past the image. ConPTY still thinks it's at the start. A program like PSReadLine that asks the Windows console for the cursor position can then draw over the image until the screen clears. WSL programs that track their own cursor avoid this problem.

## libghostty-vt

### Checking the bindings

[LibraryVersion.EnsureCompatible](../src/Zinc.Core/Ghostty/LibraryVersion.cs) checks `ghostty-vt.dll` before Zinc creates its first terminal. It rejects a different major version or an older minor version than the bindings require. Within 1.x, the C ABI allows new functions, enum values, and fields at the end of sized structs.

A compatible DLL can still corrupt memory if a binding has the wrong layout. Match the C fields and offsets in [Native.cs](../src/Zinc.Core/Ghostty/Native.cs). Map C `bool` to `byte` so the structs stay blittable. For a field that flattens a union, give [AbiTests](../tests/Zinc.Tests/AbiTests.cs) the full path, for example `[AbiField("value.coordinate.x")]`.

The tests compare structs and enums against `ghostty_type_json()` and check that every imported function exists. The manifest can't verify parameter types or order. Read the header comments too, especially when [updating Ghostty](development.md#bumping-ghostty). For example, `GRAPHEMES_BUF` kept its name when its output changed to `GhosttyCodepointBuffer`.

### Setting options and reading values

- Initialize `Size` to the struct's size before passing a sized struct to a getter. Look for `GHOSTTY_INIT_SIZED` in C. Frozen structs like `GhosttyStyle`, grid references, selections, and callback payloads have no size field.
- Pass callbacks and pointers directly to `ghostty_terminal_set`. An extra level of indirection changes the value the library receives.
- Passing `NULL` restores an option's default. For the scrollback byte limit, that restores a cap of 10,000 bytes. Zinc uses `SIZE_MAX` to remove the byte cap so the configured line limit controls history.
- Create the row iterator and cell handles before calling `ghostty_render_state_get(..., ROW_ITERATOR, &iter)` and `row_get(CELLS, &cells)`. Pass the address of each existing handle.
- `ROW_CELLS_DATA_FG_COLOR` and `BG_COLOR` return resolved RGB colors. `NO_VALUE` means to use the default color.

### When a terminal feature doesn't respond

Start with the options in `terminal.h`. A missing callback can look like a bug in the program running inside Zinc.

- Without `OPT_WRITE_PTY`, libghostty can't send query replies. ConPTY can stall waiting for a cursor position report during startup.
- Without `OPT_SIZE`, the terminal loses XTWINOPS reports 14, 16, and 18 and the mode 2048 size report. Programs that ask for cell dimensions then lack the information they need for SGR-pixel mouse input.

### Mouse, paste, and selection

`EncodeMouse` syncs the encoder with the terminal and sets its size before each event. Both operations clear the cell remembered by `TRACK_LAST_CELL`, so Zinc filters duplicate motion reports by comparing them with the last report it sent.

`ghostty_paste_encode` modifies the input buffer in place. Copy the input first if you still need the original bytes.

When copying a selection, hold the terminal lock from reading `TERMINAL_DATA_SELECTION` through formatting with `FORMATTER_OPT_SELECTION`. Check for a null pointer and zero length from `ghostty_formatter_format_alloc` before decoding. For HTML, include the palette in `FORMATTER_OPT_EXTRAS`. Despite the comment in `formatter.h`, the HTML formatter uses it to write the `<style>` block that defines the colors.

## Layout and panes

Move the build tab into another window and the build keeps running. Close the tab and Zinc ends the session. In both cases XAML can raise `Unloaded`, so **never use `Unloaded` to decide when to close a terminal**.

A terminal has several lifetimes to keep track of. A restored tab can have a control and renderer before its shell ever starts. A hidden tab can keep its shell running long after Zinc has freed the buffers it drew into.

### Rebuilding a workspace

[MainWindow](../src/Zinc/MainWindow.xaml.cs) builds nested grids from the workspace's `PaneTree`. Dragging a divider or maximizing a pane changes the existing layout in place. Splitting, moving, or closing a pane can change the shape of the tree, so Zinc rebuilds the grids and reuses the pane hosts.

The order in `RebuildLayout` matters.

1. `UpdateFocusBorders` switches each pane to the terminal it should show while the host is still attached. Removing a terminal after detaching its parent can trigger two `Unloaded` events and [stop a canvas from drawing](#canvas-lifetime).
2. `Dismantle` clears the old grids from the inside out. If a host still has a parent when Zinc adds it to a new grid, XAML can terminate the app with `0x800F1000`. Asking the host for its parent is unreliable here. `FrameworkElement.Parent` can be null for children added to a panel in code.
3. `Build` walks the updated tree and puts the hosts into new grids inside the same workspace container. The workspace tab keeps that container as its content throughout. Replacing the content directly would leave the old elements attached until the next `ContentControl` layout pass.
4. Zinc updates the focus borders and title, then `FocusActive` queues focus at low priority so layout can finish. Every pane can receive `Loaded` again during a rebuild. Letting each one take focus would make the result depend on load order.

### Moving a tab, pane, or workspace

In the window code, `WorkspaceTab` represents an entire workspace, even when it appears in the sidebar. `TerminalTab` represents one terminal inside a pane. That distinction matters when moving things between windows.

| What's moving | What goes with it |
| --- | --- |
| One terminal | `TakeTab` releases the terminal from its view if it's showing, disconnects the old window's handlers, and removes it from the workspace model. The destination reuses the control and session. |
| A pane | The whole `TabGroup` moves, including its inactive tabs. Moving the only pane to a new window moves the workspace with it. |
| A workspace | `DetachWorkspace` calls `ReleaseHost` for each group before dismantling the layout. It disconnects the window's handlers and passes the workspace, ID, title, color, folder, and icon to the new window in a `WorkspaceTransfer`. |

One method name can be misleading here. `Workspace.Close` removes a terminal from the model. `TerminalControl.Close` tears down the terminal itself. A move can call the first one without calling the second.

When changing a move, check both windows. The source needs to let go of the control and its event handlers. The destination needs to attach the control and wire its events to the new owner. Try moving the last tab out of a pane too. An empty pane can disappear before it gets another chance to release its content.

### Swap chains during animations

Maximizing a pane raises it with `Canvas.ZIndex` and expands it over its neighbors using negative margins. XAML can still composite a covered terminal's swap chain on top of the moving pane. Changing opacity or rearranging the tree doesn't reliably fix the order.

During a maximize, restore, or move, [the layout animation](../src/Zinc/MainWindow.LayoutAnimation.cs) calls `TerminalControl.ShowStill` on the covered terminals. Each shows a still image with its shaders applied until the animation finishes. Terminals using `CanvasControl` stay live.

## Drawing

[TerminalControl](../src/Zinc/Terminal/TerminalControl.cs) uses `Surface` and `Redraw()` for both drawing paths. By default, [SwapChainSurface](../src/Zinc/Terminal/SwapChainSurface.cs) presents frames through a `CanvasSwapChain`. With `low-latency-drawing = false`, a `CanvasControl` waits for WinUI's next frame.

### Which device draws a pane?

Open a second pane with low-latency drawing enabled and it can share the first pane's Direct3D device. [GraphicsDevice](../src/Zinc/Terminal/GraphicsDevice.cs) creates up to two devices on demand, one for hardware rendering and one for software rendering (WARP). If the graphics card can't create a device, Zinc falls back to WARP.

On the NVIDIA system we tested, the driver started about 65 worker threads the first time a device drew text. Zinc asks the driver to skip those threads with `D3D11_CREATE_DEVICE_PREVENT_INTERNAL_THREADING_OPTIMIZATIONS`. WARP uses worker threads to draw, so Zinc leaves that flag off for software rendering.

Use `GraphicsDevice.Get` for swap chains. Calling `CanvasDevice.GetSharedDevice` can create a second device and bring those threads back. `CanvasControl` still uses Win2D's shared device and lets Win2D handle device loss.

When `Get` finds a lost device, it installs the replacement before raising `DeviceLost` on the old one. That way every pane that asks again gets the same replacement. Several panes can report the same loss, so `SwapChainSurface.OnDeviceLost` checks that the pane still uses the device that raised the event before rebuilding its resources.

A pane keeps the drawing path it started with even if you change Settings. [GraphicsAdapterReader](../src/Zinc/Terminal/GraphicsAdapterReader.cs) looks for a device already in use so opening a memory report doesn't create another one and inflate the measurement. Before the first pane opens, it uses the current settings to choose a device.

### When to draw

Drawing as soon as the first byte arrives can actually make typing feel slower. PowerShell can answer a single keystroke in several reads. If Zinc presents the first one before the letter arrives, the letter has to wait another refresh.

`Invalidate` queues the first attempt at high priority. `DrawWhenQuiet` gives the rest of the output a chance to arrive by queuing another attempt at normal priority. It stops waiting after half a millisecond of quiet or three milliseconds since the request, whichever comes first. If the surface already presented this refresh, it marks the frame dirty for the next one.

### What happens to a hidden terminal?

A swap chain needs a loaded panel, a visible window, and an allocated chain to draw. Switching tabs can unload the panel. Minimizing a window or hiding the quick terminal can leave it loaded, so `SetWindowHidden` tracks that separately.

- While hidden, skip frame requests. Otherwise a busy shell can keep the UI thread checking for a pause in output for a frame nobody will see.
- If freeing hidden memory is enabled, the surface starts a timer. When it expires, `FreeHidden` checks visibility again before releasing both swap chain buffers and the shader's intermediate images.
- When the panel loads again or `SetWindowHidden(false)` runs, the surface draws immediately. Even if the buffers survived, they can still show the screen from before the tab was hidden.

### Drawing a snapshot

The reader needs to keep processing output while Win2D draws. [TerminalRenderer.Draw](../src/Zinc/Terminal/TerminalRenderer.cs) only holds `TerminalSession.Lock` for the part of the frame that needs the live terminal.

1. Check that the session is still open. Advance any due Kitty animations and update libghostty's render state unless the program is holding the screen.
2. Refresh the image placements and copy any missing or changed pixels while the terminal lock still protects them. The render state contains placements, but the image pixels belong to the terminal.
3. Release the terminal lock, update the bitmap cache, and draw the snapshot. A separate `_stateLock` protects the snapshot because the reader can capture a frame when synchronized output begins.

### Kitty images

An `ImageList` entry describes a rectangle of an image, its position in the viewport, and its layer. libghostty also supplies entries for images placed with Unicode placeholders, so Zinc skips U+10EEEE when drawing text.

Two different changes can invalidate the cached data.

- **An image moved.** Read the placement list again when its generation changes. An image can appear in several places without needing another copy of its pixels.
- **The pixels changed.** Compare each image's generation with the one stored on its bitmap. `TerminalSession.CopyImagePixels` supplies the new pixels. If the dimensions match, reuse the bitmap.

The z-index determines whether the image goes below the cell backgrounds, between backgrounds and text, or above the text. It also orders images within each layer.

libghostty doesn't run an animation timer. `TerminalSession.TickAnimations` advances playing images to the frame due now and returns the next deadline. The control sets a one-shot timer for that deadline, at least 8 ms away. Its only job is to request another frame.

Hiding the window stops the timer. In an inactive tab it can fire once, but the next draw has to schedule it again. That happens when the terminal comes back into view.

### Synchronized output

A program can ask Zinc to keep showing the current frame while it redraws the screen. `CaptureHeldFrame` preserves the text and image placements together. During the hold, Zinc skips animation ticks, render state updates, and pixel copies. The program may already have replaced an image, so fetching its pixels now could put the new image over the old text.

An image without a cached bitmap waits until the hold ends. If the program never ends the hold, the renderer releases it after a second.

### Fonts and the glyph atlas

Building a DirectWrite font set can take tens of milliseconds. Use `SystemFonts.Get()` to share the installed fonts across terminals. `SystemFonts.WarmUp` loads the system and bundled font sets in the background while the window opens. Zinc drops the system cache on `WM_FONTCHANGE` and config reload so newly installed fonts become available.

When a glyph looks wrong, check how Zinc chose the font and how it cached the result.

- **Missing characters.** After the selected font and the fallback families in `[font]`, Zinc uses the bundled Cascadia Mono NF for Private Use Area icons. Other missing characters go through Windows font fallback, except for cell-filling shapes that `DrawBundled` stretches to fit.
- **Emoji.** For fallback glyphs, Zinc uses a color font for a pictograph in a wide cell or a cluster with VS16 (U+FE0F), a zero-width joiner, or a keycap. That keeps a text check mark (U+2714) from turning into an emoji and avoids choosing an emoji font for CJK text.
- **Nerd Font icons.** The NF variants intentionally let icons extend past the cell. [GlyphAtlas](../src/Zinc/Terminal/GlyphAtlas.cs) keeps that overhang. The NFM variants fit the cell.
- **Zooming and resizing.** Clear a new `CanvasRenderTarget` before drawing with normal blending. Recycled GPU memory can still contain glyphs from the previous size. For batched text, round the fractional padding offset to 1/64 of a pixel in the atlas key. Otherwise floating-point noise can allocate a new atlas for every window size.

## The UI thread and the dispatcher

### Handling exceptions

An exception that escapes a `DispatcherQueue` callback or a `DispatcherQueueTimer.Tick` can end the process without reaching `Application.UnhandledException`. Use `SafeEnqueue` for queued work and `OnTick` for timer callbacks. Both go through [Ui.Guard](../src/Zinc/Ui.cs), which logs the exception, shows an error notice, and lets Zinc continue.

Guard the code after an `await` in an `async void` method too. It resumes on the dispatcher after the original call has returned. Native callbacks like the `MessageWindow` window procedure and background entry points like the ConPTY reader and exit threads catch exceptions themselves.

Keep `await` outside unsafe contexts. [ClipboardText.cs](../src/Zinc/Terminal/ClipboardText.cs) and [TerminalControl.Drop.cs](../src/Zinc/Terminal/TerminalControl.Drop.cs) show how to separate asynchronous reads from unsafe code.

Exceptions in XAML event handlers do reach `App.UnhandledException`, which marks them handled and shows the notice. Zinc sends errors from its handlers, including unobserved task exceptions, to `Log.Crash`. It writes `%APPDATA%\Zinc\crash.log` even with debug logging off.

### A frame can start while another frame waits

Suppose the UI thread is waiting for `TerminalSession.Lock` while the reader parses output. During a contended `lock`, `Monitor`, or `System.Threading.Lock` wait, the dispatcher can run high-priority work. That includes the first attempt to draw a frame. Normal-priority work waits, and a `Monitor.TryEnter` spin doesn't dispatch work.

If `Present` runs again on the same surface, opening a second drawing session would fail. `SwapChainSurface` checks `_presenting` and defers the nested request to the next refresh. Assume any new high-priority callback can run partway through another operation.

### Why can't a frame pump messages?

XAML can terminate the process with a FailFast if code pumps messages during a render tick. There's no managed exception to catch or entry in `crash.log`. Look for a crash dump.

One way to trigger this is to draw with a new `CanvasTextFormat` that names a font file, like the bundled Cascadia. The first layout resolves the file through `Windows.Storage`. That COM call can process window messages while it waits.

- Realize the formats in `SetFont` before drawing. Rebuild a terminal's own formats only when the font, size, or scale changes. Leave the shared formats from `GlyphAtlas.PrepareFormat` alive.
- A frame can start partway through `SetFont` for the same reason. The sprite cache records the cell metrics it used so Zinc can discard sprites that no longer fit.

### What keeps a closed window or pane alive?

A button's `Click` handler can refer back to its window and XAML will usually collect both. Other event sources can keep the window alive long after it disappears. Check what still holds the handler or control.

| Owner | What to do on close |
| --- | --- |
| Window | Register close handlers with `OnClosed` so they remove themselves. Use named handlers for `Activated`, `SizeChanged`, and `VisibilityChanged` and remove them on close. See `MainWindow.OnActivated`. Events on `AppWindow` and `XamlRoot` don't have the same retention behavior. |
| Dispatcher timer | Keep a `DispatcherQueueTimer` in a field while you need it. `OnTick` holds the delegate weakly and keeps it alive through the timer. A timer held only in a local variable can stop after garbage collection. For XAML's `DispatcherTimer`, stop the timer and remove the named handler as Zinc does for `OnBlink`. |
| Win2D surface | Remove every handler, even `Loaded` and `SizeChanged`. See `SwapChainSurface.Close` and `TerminalControl.RetireCanvas`. A Win2D element can retain its last parent panel. Clear the panel's children so the scrollbar, input box, and Find handlers don't keep the terminal alive. |
| Workspace tab strip | Clear `TabView.TabItems`. The window holds the tab strip, which holds the tabs, whose content can refer back to the window. |

Queued callbacks can outlive the window too. Check `_windowClosed` before using the window's `AppWindow`, which is null after close.

In `TerminalControl.Close`, cancel pending work and stop timers before disposing resources. Release the selection gesture before the session because it holds references into the terminal. **Always release the renderer and surface**, even for a restored tab that never started a session.

### Checking for retained controls

[WindowHandlerTests](../tests/Zinc.Tests/WindowHandlerTests.cs) scans the source for window and timer subscriptions. It can miss a window accessed through a property, and it can't check Win2D handlers or tab contents. Test those changes in the running app.

With the debug log enabled, close a pane or window and [replay](development.md#replaying-input) `test:gc,ctrl+f24,test:mem` from a surviving window. Both `test:gc` and `test:mem` force a collection. The pause lets the UI thread run between them. WinUI can take both collections to release a control. Check the `memory:` line from [MemoryLog](../src/Zinc/MemoryLog.cs) for closed panes and windows that are still alive.

WinUI can retain the last focused control until another pane gets focus. If closing the last tab also closed its window, that control can keep the window alive until another window opens. The session and GPU resources have already been released. If the count keeps growing across repeated opens and closes, check the subscriptions above and which drawing path is in use.

## Canvas lifetime

This section only applies to `low-latency-drawing = false`. The default swap chain path doesn't use a `CanvasControl`.

### Why would a pane stop drawing?

Win2D counts `Loaded` and `Unloaded` events. A canvas draws only while its load count is positive. If XAML reports one removal twice, the count can go from 1 to −1. Loading the canvas again brings it back to zero. The terminal is visible, but the last frame stays on screen even when you resize it.

That's why [layout rebuilds](#rebuilding-a-workspace) change what each pane shows before detaching the surrounding grids. Other changes can still unbalance the count, like closing the active tab in a restored pane.

`TerminalControl` checks for both ways the canvas can get stuck.

- After `Loaded`, a count of zero or less means Win2D still considers the canvas unloaded.
- After `Unloaded`, Zinc waits for layout to settle. If the canvas is still in the window but its count hasn't recovered, there may never be another `Loaded` to fix it.

In either case `ReplaceCanvas` swaps in a fresh drawing surface and releases the old canvas's device resources. The session and scrollback stay intact. Search the debug log for `left its load count at`. A temporary imbalance can be harmless if the events arrive out of order and the count recovers.

### Why keep a retired canvas alive?

On every `Loaded`, Win2D registers the canvas for `XamlRoot.Changed`. It unregisters only when `Unloaded` brings the count to exactly zero. Destroying the canvas doesn't remove the registration. If the window still has a handler pointing into freed memory, the next minimize, restore, or DPI change can hang Zinc.

[CanvasLifetime](../src/Zinc/Terminal/CanvasLifetime.cs) tracks the load count and the registration separately. Create every fallback canvas with `CanvasLifetime.Create`. Once you've removed your own handlers, call `CanvasLifetime.Retire`. It keeps the canvas alive until Win2D unregisters it.

If that last `Unloaded` never arrives, the reference stays for the rest of the process. This can happen when a window closes with its canvases still loaded. On this drawing path, the retained canvases can keep the closed window and its panes alive too.

## WinUI quirks

### TabView

A workspace can open with a perfectly good tab strip and a blank terminal. Check the height of the `TabView` first. Its default `VerticalAlignment` is `Top`, which can leave the strip with all the available height. With no room for the content, the terminals never start. [MainWindow.xaml](../src/Zinc/MainWindow.xaml) uses `Stretch`.

On a `TabViewItem`, `HorizontalContentAlignment` and `VerticalContentAlignment` affect the header. Setting them to `Stretch` can push the label above the icon without giving the terminal any more room.

A few other symptoms come from the tab template.

- **The icon blinks when focus moves between panes.** Replacing `Header` or `IconSource` replays the slide-in transition and decodes the icon again. [TabHeader](../src/Zinc/TabHeader.cs) updates one `TextBlock` in place and switches between cached profile icons using `Visibility`.
- **A tab slides in after its terminal has already drawn.** `DisableTabAnimations` clears the transitions on the internal list.
- **A new tab color only appears after switching themes.** If the template has already resolved its resources, changing the resource alone may have no visible effect. [MainWindow.TabMenu.cs](../src/Zinc/MainWindow.TabMenu.cs) briefly switches `RequestedTheme` to the other theme and back to force another lookup.

### The title bar

The main window keeps the standard 32-DIP caption buttons. The tabs sit along the bottom of the roughly 41-DIP strip, much like File Explorer. Tall caption buttons would extend over the terminal.

`UpdateCaptionInset` divides `AppWindow.TitleBar.RightInset` by the display scale and adds 48 DIPs for dragging. That minimum width on `DragRegion` keeps the tabs, add button, and profile menu clear of the caption buttons. As space runs out, the tabs shrink and then scroll.

Windows treats the empty part of the strip as the window caption, so a dragged tab gets the unavailable pointer there. Drop targets include the tabs, add button, and profile menu. Clearing the caption region while the title bar is visible only works until WinUI restores it.

That's why [the auto-hidden title bar](../src/Zinc/MainWindow.Chrome.cs) collapses the element before calling `ClearRegionRects`. When the bar slides back into place, call `SetTitleBar` again or the window won't drag from that row.

### Panels and controls

A `Grid` has no `OnPointer*` overrides. Subscribe to `PointerPressed` and the other events directly. A plain grid also lacks an automation peer, so a screen reader won't get its `AutomationProperties.Name`. [SelectableItemPeer](../src/Zinc/SelectableItemPeer.cs) exposes sidebar workspaces as list items and pane tabs as tab items. Selecting one through UI Automation performs the same action as clicking it.

A C# subclass of `SplitButton` can fail with `0x800F1000` because it gets no template, even with `DefaultStyleKey` set. Zinc uses a regular split button and changes the template parts once they exist. If the button starts collapsed, `Loaded` can be too early. See how `LikePlainButton` in [SettingsWindow.SchemesPage.cs](../src/Zinc/SettingsWindow.SchemesPage.cs) also handles the first size change.

When adapting older UWP examples, use the WinUI 3 namespaces for `Microsoft.UI.Text.FontWeights` and `Microsoft.UI.Colors`.

### The terminal scrollbar

On a standalone `ScrollBar`, `IndicatorMode.None` hides the bar. To show it at full width, [TerminalControl.Scrollbar.cs](../src/Zinc/Terminal/TerminalControl.Scrollbar.cs) asks `VisualStateManager.GoToState` for the `Expanded` state, just as `ScrollViewer` does. Wait for the call to succeed before recording the new state. It returns false until the template exists.

[TerminalScrollBar.xaml](../src/Zinc/Terminal/TerminalScrollBar.xaml) adapts WinUI's default template because its sizes use static resources that local overrides can't change.

The bar expands when the pointer comes within 16 DIPs of the terminal's right edge. Listen for handled `PointerMoved` events too, since the bar handles its own input. Once someone grabs the thumb or clicks to page through the output, keep the bar expanded until release or loss of pointer capture, even outside the pane.

### Windows and menus

If an Alt shortcut works but Windows still beeps, check [MenuKeySuppressor](../src/Zinc/MenuKeySuppressor.cs). Handling `KeyDown` leaves Windows free to look for a menu mnemonic. Zinc has no menu bar, so the lookup fails. The suppressor intercepts `WM_SYSCOMMAND` with `SC_KEYMENU` for those shortcuts while leaving Alt+Space and a bare Alt tap alone.

Flyouts and menus have their own popup windows. A capture of the main window won't include them.

### Showing the first frame

Show a window too early and you can see it turn from black to an empty backdrop before the controls appear. [WindowCloak](../src/Zinc/WindowCloak.cs) asks Desktop Window Manager to keep the window off screen while it renders. The timing depends on what draws the content.

| Window | When it appears |
| --- | --- |
| Main window | On the fourth XAML frame after the root loads. Terminals can present at the end of the first frame, but the bare backdrop can still show through for another frame or two. |
| Settings and welcome | On the first frame at least 50 ms after the third frame (`WindowCloak.XamlSettle`). XAML draws all the content in these windows and needs a little longer. |
| Quick terminal | Its own fade handles the transition, so it skips cloaking. |

A window that starts minimized might never draw. A one-second timer starts when the window becomes visible and removes the cloak even if the expected frames never arrive.

The Windows opening animation plays behind the cloak. Hiding and showing the window again to replay it brings back the dark flash. A test script using the Windows PrintWindow API can capture a cloaked window, so a complete screenshot doesn't tell you when the user first saw it.

### Pointer shape

With debug logging on, run **Trace the pointer (15 s)** from the command palette and reproduce the flicker. [PointerTrace](../src/Zinc/PointerTrace.cs) records what set the pointer shape in each window.

A change in another window can prompt Windows to ask for the pointer shape again. WinUI can answer with the arrow until the pointer moves. Clearing the top-level class cursor leaves stale pointers behind and doesn't fix the flicker.

The [quick terminal](../src/Zinc/MainWindow.Quick.cs) sets `IsResizable` before [assigning border regions](../src/Zinc/MainWindow.QuickResize.cs) through `InputNonClientPointerSource`. Doing this in the other order can terminate the process with `0x8000FFFF`.

## The published app

A working `bin/` build can still produce an installer that fails at startup. After changing [Zinc.csproj](../src/Zinc/Zinc.csproj), [test a local package](releasing.md#testing-an-installer-locally) and check the publish log for `warning IL`.

### What changes during publish

Zinc ships with its own .NET runtime and Windows App SDK. The app uses ReadyToRun. The `PublishZn` target publishes the command-line tool separately with Native AOT and puts `zn.exe` in the package's `bin` folder. That's why [publishing needs the C++ build tools](development.md#what-you-need) even though a regular build works without them.

| Setting or target | Why Zinc uses it |
| --- | --- |
| `EnableMsixTooling=true` | Even an unpackaged WinUI app needs `Zinc.pri` and the compiled XAML (`.xbf` files). Without them, startup fails with `0xC000027B`. |
| `PublishTrimmed=true` and `TrimMode=partial` | Trim only assemblies marked as trimmable, including .NET and the Windows SDK projection. Zinc's assemblies stay intact, but reflection over framework types can still break. Check uses of `JsonSerializer` without source generation. |
| `PublishReadyToRun=true` | Trimming removes precompiled code from the assemblies it rewrites. Compiling them again makes the download larger but saves work at startup. |
| `BuiltInComInteropSupport=true` | Trimming disables built-in COM support by default. Zinc needs it for taskbar progress, the folder picker, console handoff, backdrop handling, and Visual Studio discovery. |
| `DropUnusedFromPublish` | Removes debugger support files and WebView2. Revisit this target before adding a tab that displays web content. |

### What affects every build

Zinc references the WinUI, Foundation, and InteractiveExperiences components individually. The `Microsoft.WindowsAppSDK` metapackage also brings in AI, machine learning, search, and widgets packages. When upgrading, use the component versions from the same SDK release. Their version numbers can differ.

A solution build can pass `Platform=AnyCPU` as a global property, which overrides a project's default. The Windows App SDK then needs a runtime identifier to pick the architecture for a self-contained app. Zinc, `zn`, and the tests fall back to `win-x64`. [Zinc.slnx](../Zinc.slnx) maps the projects to x64 so solution and project builds use the same output folders. For ARM64, [build the projects individually](development.md#building-for-arm64).
