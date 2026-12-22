# How Zinc works

If you're new to the codebase, start with how a workspace fits together, then follow a key press from the keyboard to the screen. If you're looking for a particular feature, skip to [Where things live](#where-things-live).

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
    UI->>Session: TerminalControl asks to encode Up Arrow
    Session-->>UI: Encoded bytes
    UI->>Session: Send input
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
| Rendering | `Terminal/TerminalRenderer*.cs`, `GlyphAtlas.cs`, `SwapChainSurface.cs`, and `ShaderPass.cs`. |
| Settings and welcome | `SettingsWindow*.cs` builds Settings in code. `WelcomeWindow.cs` opens on first run and from the palette. |
| Appearance | `Brand.cs` defines theme colors. `Assets/` holds images. `WindowIcon.cs` selects the right `.ico` frame for the window's DPI because `AppWindow.SetIcon` rescales a single frame and blurs the 16-pixel icon. |

### The CLI, tests, and build

[Zinc.Cli](../src/Zinc.Cli) builds `zn` with Native AOT. It compiles four files from [Zinc.Core/Cli](../src/Zinc.Core/Cli) as linked source (`CliProtocol`, `CliPipe`, `CliCommandLine`, and `CliText`). Keep those files independent of the rest of Core. The server runs in the app.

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

A resize, wheel event, or final block of output can still arrive during teardown. `TerminalSession.Dispose` sets `_disposed` and frees the native terminal under the same lock. Check `_disposed` **inside** the lock before touching the terminal, then return early or give the caller an empty result if it's closed. Code outside the session checks `IsDisposed` under that lock too. Add new public methods that access the terminal to [ClosedSessionTests](../tests/Zinc.Tests/ClosedSessionTests.cs).

## Keyboard input

Windows can deliver a single keystroke as `KeyDown`, then `WM_CHAR`, then `KeyUp`. If Zinc handles a shortcut or encodes the key on `KeyDown`, forwarding the character as well would send it twice.

[TerminalControl.Keyboard.cs](../src/Zinc/Terminal/TerminalControl.Keyboard.cs) sets `_charHandledByKeyDown` when it handles the key and clears it on release. A character can also arrive on its own, particularly from an on-screen keyboard or automation. Zinc forwards those characters, including control characters.

Windows reports AltGr as Ctrl+Alt. With the Kitty keyboard protocol off, `KeyDecision.Route` lets Windows deliver printable Ctrl+Alt combinations as text. Otherwise, typing a character like `@` on some layouts could send a shortcut to the shell.

### When focus changes mid-keystroke

Press Enter to accept a rename and the text box closes on `KeyDown`. By the time Windows delivers the carriage return, the terminal has focus again. Sending it to the shell could run whatever was sitting at the prompt.

When the terminal gets focus, it records any held Enter, Escape, Tab, or Backspace keys in `_foreignKeys`. It ignores their characters and releases. A fresh `KeyDown` in the terminal clears that key from the set. This also covers the command palette. Posted input leaves keyboard state unchanged, so it doesn't trigger this guard.

## ConPTY

### Which ConPTY is running?

The ConPTY package chooses an `OpenConsole.exe` based on `$(Platform)` in its `.props` file, before the project sets its platform. [Zinc.Native.targets](../src/Zinc.Native.targets) sets the `ConptyRequires*Host` properties explicitly. If the matching host is missing from the output (for example, `x64\OpenConsole.exe`), Zinc quietly falls back to the Windows copy. Console handoff and grapheme widths depend on the bundled version.

Both sides need to agree on how many cells a character occupies. Zinc creates the bundled ConPTY with `PSEUDOCONSOLE_GLYPH_WIDTH_GRAPHEMES` and enables grapheme clustering (mode 2027) in libghostty to match. With the Windows fallback, Zinc leaves that mode off by default.

### Win32 input mode

At startup, ConPTY requests Win32 input mode (`CSI ? 9001 h`). This lets Zinc send console key records alongside ordinary VT input. Until ConPTY sees its first record, it can mistake a cursor position report (`CSI row ; col R`) for F3 with modifiers. Both use the same sequence. Zinc sends a key release with no key as soon as the mode turns on.

After that first record, ConPTY can hold back input that looks like the start of an escape sequence. [Win32InputMode](../src/Zinc.Core/Pty/Win32InputMode.cs) handles the exceptions in two places.

| Path | What Zinc sends in Win32 input mode |
| --- | --- |
| `ConPty.WriteInput` | A lone Escape and supported Alt combinations go as key records so the program gets them immediately. Alt+Escape goes as two Escape presses because the console drops an Escape record with Alt held. Other input keeps its original encoding, including the Kitty keyboard protocol. |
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

## The UI thread and the dispatcher

An exception in a `DispatcherQueue` callback or a `DispatcherQueueTimer.Tick` ends the process on the spot. It never reaches `Application.UnhandledException`, so nothing gets logged either. That's why work is queued with `SafeEnqueue` and ticks are handled with `OnTick` (both in `Ui.cs`). They go through `Ui.Guard`, which records the exception, shows it, and carries on.

The same goes for code after an `await` in an `async void` method, which resumes on the dispatcher without a guard, so guard it too. The native callbacks that can throw, such as the `MessageWindow` window procedure and ConPty's reader and exit threads, catch everything themselves. XAML event handlers are the exception to all this. They do reach `App.UnhandledException`, which marks them handled and shows the error notice.

The exceptions that reach Zinc's handlers (from the UI thread, from background threads, and from unobserved tasks) go to `Log.Crash`, which writes `%APPDATA%\Zinc\crash.log` even with the debug log off.

Two smaller rules come from the same place. Code that can run after a window closes checks `_windowClosed`, because the window's `AppWindow` is null by then. And every `DispatcherQueueTimer` lives in a field, because a timer that only a local variable references gets garbage-collected and silently stops firing. Short test runs often finish before the first collection, so `test:gc` forces one.

### What keeps a closed window or pane alive?

You'd expect a closed window to be collected once nothing refers to it, and for XAML's own elements that's what happens. A button whose `Click` handler refers to the window around it is a loop through native code, and XAML still frees both. But a few things sit outside what XAML tracks. A handler on one of them that refers back to its window or pane keeps both alive for good. Nothing fails and nothing is logged. The window is gone from the screen, but its memory stays until Zinc quits.

These are the ones Zinc runs into, each with what the code does about it.

- **A window's own events** (`Closed`, `Activated`, `SizeChanged`, and `VisibilityChanged`). A close handler is added with `OnClosed` (in `Ui.cs`), which takes the handler off the window when it runs. Any other handler on a window is a named method that the close handler removes, as `MainWindow` does with `OnActivated`. The events of a window's `AppWindow` and of its `XamlRoot` don't hold their handlers this way.
- **A `DispatcherQueueTimer`'s `Tick`.** `OnTick` holds the tick weakly, and keeps the tick alive only while something holds the timer, which is the other reason a timer lives in a field. A XAML `DispatcherTimer` gets a named handler that's removed on close, like the pane's blink timer.
- **Win2D's elements** (`CanvasSwapChainPanel` and `CanvasControl`). A handler on one is never freed, even for XAML's own `Loaded` and `SizeChanged`, so `SwapChainSurface.Close` and `TerminalControl.RetireCanvas` take off every handler they added. A Win2D element also keeps the panel it was last shown in, along with that panel's other children. In a pane, that panel holds the scrollbar, the input box, and the find box, whose handlers refer to the pane, so `TerminalControl.Close` empties the panel.
- **`TabView.TabItems`.** A tab in the list lives as long as the `TabView` does. `MainWindow` holds its `TabView`, and the tabs' content refers to the window, so the window's close handler clears the list.

`WindowHandlerTests` reads the app's source for the first two. It can't see the other two, so a new handler on a Win2D element, or a new place that holds a `TabView`, has to be checked in the running app. With the debug log on, close the window or pane, then replay `test:gc`, a pause, and `test:mem`. The memory line that `test:mem` writes counts the closed panes and windows that haven't been freed (`MemoryLog`). `test:gc` and `test:mem` each run a collection, so that's two collections with a turn of the UI thread between them. One collection isn't enough to tell, because WinUI lets go of some objects only at the second.

Two cases are left as they are. The pane closed last in a window stays until another pane takes focus. That's how WinUI treats a focused control written in C#, and moving focus away first doesn't release it. A window can also close because its last tab closed, as the quick terminal does when its shell exits. Then the pane closed last keeps the closed window alive too, until the next window opens. Either way, it's at most one closed pane per window, or one closed window, and the pane's session and GPU memory are already freed. And with `low-latency-drawing = false`, a closed window that had a pane stays, because `CanvasLifetime` goes on holding its canvases ("Canvas lifetime" below).

### What runs while the UI thread waits on a lock?

More than you'd think. While the UI thread waits on a contended `lock`, `Monitor`, or `System.Threading.Lock`, it runs any High-priority dispatcher work that's queued. Normal-priority work doesn't run, and a `Monitor.TryEnter` spin runs nothing. The usual wait is on `TerminalSession.Lock` while the reader is parsing.

A pane queues its first try at a frame at High priority, so a frame can start inside another frame's lock wait. Each `SwapChainSurface` notices a nested `Present` of its own and puts it off until the next refresh. Any other code that queues High-priority work has to expect to run inside a lock wait on the UI thread too.

### Why can't a frame pump messages?

XAML treats a message pumped inside its render tick as reentrancy and ends the process with a FailFast. There's no managed exception and nothing in `crash.log`, so the only trace is a crash dump.

The usual way to hit this is a COM call that pumps, and one hides in font handling. A Win2D `CanvasTextFormat` that names a font *file* (the bundled Cascadia is one) resolves that file through `Windows.Storage` on its first layout, and that pumps. So the text formats a pane draws with are realized in `SetFont`, never during a frame. The glyph atlas's formats (`GlyphAtlas.PrepareFormat`) are shared and never disposed, and a pane's own formats are rebuilt only when its font, size, or scale changes.

## Drawing

Each pane draws into a `CanvasSwapChain` through `SwapChainSurface`, which presents a frame as soon as the output pauses, at most once per refresh. With `low-latency-drawing = false`, a pane draws into a `CanvasControl` instead, which waits for WinUI's own frame. The pane reaches its surface through the same `Surface` and `Redraw()` in both modes.

- A swap chain pane that can't be seen does not ask for frames. That covers a pane in a hidden tab, one in a hidden or minimized window, and one whose swap chain was freed. When the pane shows again, the panel's `Loaded` event or `SetWindowHidden(false)` draws a frame at once. Anything new that asks for frames has to keep to this, because waiting for quiet output on a pane that never draws keeps the UI thread busy for as long as its program writes.
- `SetFont` does work that pumps messages, so a frame can start partway through it. The sprite cache remembers the cell metrics it was drawn for and is dropped when they change, so a frame never draws sprites at a stale cell size.
- The installed fonts are one font set that every pane shares (`SystemFonts`), because DirectWrite takes tens of milliseconds to build one. Ask `SystemFonts.Get()` for it instead of `CanvasFontSet.GetSystemFontSet()`. The set is dropped when Windows broadcasts `WM_FONTCHANGE` to the message window and when the config reloads, so a font installed since is found. At startup, `SystemFonts.WarmUp` builds the set and the bundled font's sets on background threads, while the UI thread builds the window.
- A new `CanvasRenderTarget` can hold another target's old pixels, because GPU memory gets recycled. Clear it before drawing into it with normal blending. Otherwise, the glyph atlas can show the previous size's glyphs after a zoom.
- When glyphs are drawn in one sprite batch, the padding's sub-pixel offset is rounded to 1/64 of a pixel before it becomes part of the atlas key. Without that, floating-point noise makes a new atlas for every window size.
- A character the font lacks is drawn from a color font only when it's an emoji, meaning a pictograph in a wide cell, or a cluster with VS16 (U+FE0F), a zero-width joiner, or a keycap. Otherwise a text-style symbol like ✔ (U+2714) would turn into an emoji, and CJK would come out in an emoji font.
- Nerd Font icons from an "NF" font overflow their cell on purpose, as they do in Windows Terminal, and the atlas keeps the overhang. The "NFM" variants don't overflow.
- A character in a Private Use Area, where Nerd Fonts put their icons, comes from the bundled Cascadia Mono NF when neither the font nor a `[font] fallback` family has it, because no font that ships with Windows has the icons. Everything else the font lacks goes to Windows' font fallback, except the cell-filling shapes, which also come from the bundled font, stretched to the cell (`DrawBundled`).

### Kitty images

libghostty works out which Kitty images to draw during each render state update, including images that a program shows with Unicode placeholder cells, and `ImageList` reads that list. Each entry is one rectangle of one image, with its place in the viewport, its size, and its layer.

- The list is read again only when the render state's placements generation changes, which it doesn't on most frames.
- The render state doesn't copy pixels, so the renderer copies an image's pixels (`TerminalSession.CopyImagePixels`) under the terminal's lock, right after the update. It does that only for an image whose bitmap is missing or out of date. Each image has a generation number that changes when its pixels do, and a bitmap remembers the generation it was made from.
- Images go in three layers: below the cell backgrounds, between the backgrounds and the text, and above the text. A Kitty image's z-index picks its layer, and orders it within the layer.
- While a program holds the screen (synchronized output), the render state isn't updated, so the images drawn are the ones from when the hold began. No pixels are copied during a hold either, because the program may already have replaced an image. An image that has no bitmap yet shows once the hold ends.
- A placeholder cell's character, U+10EEEE, isn't drawn as text, because the image list already has an entry for the image that the cell shows.
- libghostty has no timer for animations. Before each frame's update, the renderer calls `TerminalSession.TickAnimations`, which moves every playing animation to its due frame and says when the next one is due. The pane then sets a one-shot timer for that time, at least 8 ms away, which asks for one more frame. A new animation frame is a new image generation, so the bitmap cache picks it up, and a frame of the same size is written into the existing bitmap.
- The animation timer keeps to the rule above about panes that can't be seen. Hiding a window stops it, and in a hidden tab it fires once, asks for a frame that never comes, and isn't set again until the pane draws. Animations aren't ticked while a program holds the screen, so they wait for the hold to end.

## Canvas lifetime

This applies to the fallback drawing path (`low-latency-drawing = false`), where each pane draws into a Win2D `CanvasControl`. The default swap chain path has no `CanvasControl`.

### Why would a pane stop drawing?

Win2D's `CanvasControl` counts its own `Loaded` and `Unloaded` events, and it draws only while it has seen more loads than unloads. That works until XAML reports one removal twice, which it does when an element is taken out of a subtree that was itself just detached. The count ends up one behind, so a canvas that's back on screen still counts as unloaded and never draws again. Nothing fails and nothing is logged. The pane keeps its last picture, even through a resize.

Zinc guards against it in two ways.

- Code that rearranges panes changes what each one shows before it takes the old layout apart. `RebuildLayout` calls `UpdateFocusBorders` first, which swaps each pane's shown terminal while its host is still in the tree, and only then calls `Dismantle`. `DetachWorkspace` releases each host (`ReleaseHost`) before `Dismantle` for the same reason. The other order is what produces the double removal.
- `TerminalControl` checks the count anyway, because XAML has other ways to unbalance it, such as the shown tab of a restored pane closing. If a `Loaded` leaves the count at zero or below, or a canvas that's still in the window sits at zero after an `Unloaded`, the pane swaps in a fresh canvas. The session, the scrollback, and everything else stay, and only the drawing surface changes.

### Why can't the old canvas just be dropped?

You'd expect a replaced canvas to be collected like anything else, but Win2D may still have it registered with the window. It registers every canvas for its window's `XamlRoot.Changed` event on each `Loaded`, and it unregisters the canvas only when an `Unloaded` brings the count to exactly zero. Nothing unregisters it when the canvas is destroyed. So a canvas freed while its count is off leaves a handler pointing at freed memory, and the window's next minimize, restore, or DPI change can hang Zinc.

`CanvasLifetime` keeps that from happening. Every canvas is created through it, and it mirrors Win2D's count and registration by Win2D's own rules. A retired canvas is held until an `Unloaded` unregisters it, or for good if that never happens. That's a small leak, because the pane's handlers come off the canvas first, and a replaced canvas also releases its device resources. While a window stays open, it's also a rare one. But when a window closes, its panes' canvases are retired while they're still loaded, and no `Unloaded` follows. So the closed window and its panes stay alive along with the held canvases.

So, for any code that touches a pane's canvas:

- Create every `CanvasControl` with `CanvasLifetime.Create`, and hand it to `CanvasLifetime.Retire` once your own handlers are off it. Never let one go to the garbage collector any other way.
- Change what a pane shows before you detach the layout around it.

With the debug log on, a count outside 0 and 1 is logged as "left its load count at", which tells you which path unbalanced it. Pairs that only arrive out of order, like a moved pane's `Unloaded` coming after its new `Loaded`, are harmless.

## Layout and panes

A workspace's panes are a tree (`PaneTree` in Core), and `MainWindow` builds nested `Grid`s from it. Splitting, closing, or moving a pane rebuilds that workspace's layout, reusing each pane's host element. Dragging a divider and maximizing a pane change the layout in place instead.

Before building the new layout, `Dismantle` takes the old one apart, clearing every old `Grid`. Hosts are reused, and a XAML element can't have two parents, so adding one that still has a parent fails fast deep inside XAML with `0x800F1000`. You can't detach a host by asking for its parent, either, because `FrameworkElement.Parent` is null for children added to a `Panel` in code.

A tab's content is set once, and the layout is rebuilt inside it. A `ContentControl` doesn't detach its old content until its next layout pass, so swapping content and reusing the old element right away runs into the same two-parents failure.

A pane's lifetime is explicit. TabView unloads a hidden tab's content and loads it again when the tab is shown, and rebuilds move panes between parents, so `Unloaded` never ends a session. Panes are closed by their window (`CloseWorkspace`, `Closed`), and `Loaded` handlers have to cope with running more than once.

Focus is the window's job. `FocusActive` moves focus at low priority, after layout. A pane never takes focus on `Loaded`, because every rebuild loads every pane again.

### Swap chains during animations

XAML doesn't reliably order swap chains against each other. When one pane is drawn over others (the maximize animation raises it with `Canvas.ZIndex` and grows it with negative margins), some of the covered panes' terminals can still be composited on top of it, whatever the z-index and the tree order say. Opacity tricks don't help. So the animations that draw one pane over others, maximize and restore and moving a pane, show the covered terminals as still pictures while they run (`TerminalControl.ShowStill`), drawn through their shaders. This affects swap chain panes only, so a `CanvasControl` pane stays live.

## WinUI quirks

WinUI 3 has a lot of behavior you only find by running into it. These are the cases Zinc works around, grouped by where they bite.

### TabView

- Its style defaults to `VerticalAlignment=Top`. Without `Stretch`, a TabView is only as tall as its tab strip, so the tab's content gets 0 pixels and its panes never start their sessions.
- A TabViewItem applies `HorizontalContentAlignment` and `VerticalContentAlignment` to its header, not its content. `Stretch` there pushes the label above the icon.
- Setting a TabViewItem's `Header` or `IconSource` replays the header's content transition, so the label slides in again, and decodes the icon again. So each tab has one `TabHeader` for good, with one `TextBlock` and a decoded icon per profile, shown and hidden through `Visibility`.
- The inner list has entrance transitions, which make new tabs slide in after their terminal had already drawn. `DisableTabAnimations` clears them.
- Lightweight styling set after the template has applied, like a tab's color, doesn't take until the item's `RequestedTheme` flips to the other theme and back, which makes it resolve its theme resources again.

### The title bar

Zinc keeps the standard caption buttons (`TitleBarHeightOption.Standard`, 32 pixels) with TabView's own strip of about 41 pixels, so the buttons are short and the tabs sit on the strip's bottom edge, as in File Explorer. Tall caption buttons would hang over the terminal.

The tab strip's `DragRegion` needs a `MinWidth` of at least the caption buttons' width (`AppWindow.TitleBar.RightInset` divided by the scale). Otherwise the tabs and the + and ▾ buttons slide under the caption buttons instead of shrinking and then scrolling.

The empty part of the title bar refuses drops, because it's caption area to Windows, which shows the "not allowed" pointer over it. WinUI keeps putting the caption region back however you clear it, so tab drops are accepted over the tabs and the + and ▾ buttons only. The one way out is collapsing the title bar element, after which WinUI stops putting the region back. The auto-hidden title bar uses that to free the area with `ClearRegionRects`. After the title bar shows again, call `SetTitleBar` once it's in place, or the row isn't draggable.

### Panels and controls

- Panels like `Grid` have no `OnPointer*` overrides, so subscribe to `PointerPressed` and the rest instead.
- Panels have no automation peer either, so an `AutomationProperties.Name` on a `Grid` reaches no screen reader. Items built from panels, like the sidebar's workspaces and the pane tabs, use `SelectableItemPeer`, which shows them as list items or tab items, where selecting one is a click.
- A C# subclass of `SplitButton` gets no template and throws `0x800F1000`, even with `DefaultStyleKey` set. Change template parts from outside once they exist instead. An element that starts collapsed has no template at `Loaded`, but its first `SizeChanged` comes right after the template is built (`LikePlainButton` in `SettingsWindow.SchemesPage.cs`).
- A standalone `ScrollBar` with `IndicatorMode.None` is hidden, not shown in full. Widen it with `VisualStateManager.GoToState(bar, "Expanded")`, as `ScrollViewer` does, which returns false until the template has applied. Zinc's bar (`Terminal/TerminalScrollBar.xaml`) is a copy of WinUI's default style with a few changes, because the default style's sizes are `StaticResource`s, which a bar's own resources can't override. The bar expands while the pointer is in a zone along the pane's right edge as wide as the expanded bar (16 DIPs, Windows Terminal's size), tracked by a `PointerMoved` handler that sees handled events too, because the bar handles its own pointer events. While the thumb is dragged or the bar is paging, it stays expanded until the button is released, even with the pointer off the pane.
- `FontWeights` is `Microsoft.UI.Text.FontWeights`, and `Colors` is `Microsoft.UI.Colors`, not the UWP namespaces most examples online use.
- C# doesn't allow `await` inside unsafe code, so async code that would sit next to it lives apart, like the clipboard helpers in `ClipboardText` and the drop reader in `TerminalControl.Drop.cs`.

### Windows and menus

Flyouts and menus are separate popup windows, so a capture of the main window doesn't show them.

Alt plus a character beeps, because handling `KeyDown` doesn't stop the window's default menu-mnemonic lookup, and with no menu bar that lookup beeps. `MenuKeySuppressor` swallows the `WM_SYSCOMMAND` with `SC_KEYMENU` that starts it. Alt+Space (the system menu) and a bare Alt tap still pass through.

A new main window, the Settings window, and the welcome window start cloaked (`WindowCloak.cs`). DWM keeps a cloaked window off the screen while the window still renders, so the window shows up whole. Shown at once, the window would be black until its backdrop came up, and then show the bare backdrop while the first frame laid out its content. The main window uncloaks on the fourth XAML frame after its root's `Loaded`. The panes load during the first frame's layout and present their own pictures at that frame's end, but the backdrop can still show bare for a frame or two after that. The Settings and welcome windows are drawn by XAML alone, which builds them over a few frames that reach the screen a little later, so they uncloak at the first frame that comes at least 50 ms after the third (`WindowCloak.XamlSettle`). If a window hasn't drawn a second after it was shown, a timer uncloaks it anyway. Windows' open animation plays while the window is cloaked, so the window appears without the animation. Hiding the window and showing it again to replay the animation doesn't work, because the window then redraws its backdrop and flashes dark. The quick terminal isn't cloaked, because it fades in. Captures with PrintWindow see a cloaked window's content, so a script that waits for a window can't tell it's still hidden.

## Pointer shape

**A pointer that flickers back to the arrow is almost never Zinc's doing.** When any window changes anywhere, Windows asks windows for their pointer again, and every WinUI 3 window answers with the arrow until the pointer moves. Clearing WinUI's top-level class cursor doesn't stop the flicker, and it leaves stale pointers behind, so don't. With the debug log on, the palette's "Trace the pointer (15 s)" logs what set the shape in every window.

`InputNonClientPointerSource` border regions, which the quick terminal uses for its own resize edges, end the process on a window that isn't resizable (a FailFast with `0x8000FFFF`). The quick terminal turns `IsResizable` on before it sets them.

## The published app

A release is a self-contained, trimmed publish. The first five of these settings in `src/Zinc/Zinc.csproj` matter only to a publish, so a `bin/` build never shows what goes wrong without them. Test a publish after changing them.

- **`EnableMsixTooling=true`.** Without it, `dotnet publish` of an unpackaged WinUI app leaves out `Zinc.pri` and the `.xbf` files, and the published exe dies at startup with `0xC000027B`.
- **`TrimMode=partial`.** Only assemblies marked trimmable are trimmed (.NET and the Windows SDK projection), and everything else, Zinc's own assemblies included, stays whole. Reflection over framework types, such as `JsonSerializer` without source generation, can still break in a publish only, so check the publish log for `warning IL`.
- **`PublishReadyToRun=true`.** Trimming rewrites the assemblies it trims and drops their precompiled ReadyToRun code. Without this setting, a publish JIT-compiles everything it runs at startup, the framework included, so it starts slower than a `bin/` build. With the setting, the publish compiles every assembly ahead of time again, which makes the download about a fifth bigger and shows the first window about a third sooner.
- **`BuiltInComInteropSupport=true`.** Trimming turns built-in COM off, and the `[ComImport]` interfaces (such as the taskbar progress, the folder picker, console handoff, and the search for Visual Studio installs) then throw when they're used.
- **The `DropUnusedFromPublish` target** leaves out the .NET debugger's files and WebView2, which Zinc doesn't use. Bring WebView2 back if a tab ever shows web content.

Two more choices affect every build.

- The Windows App SDK comes as its component packages (WinUI, Foundation, InteractiveExperiences), not the `Microsoft.WindowsAppSDK` metapackage. The metapackage adds AI, ML, search, and widgets packages, which made the published app much bigger. Keep the component versions in step with the metapackage release they came from.
- Solution builds can pass `Platform=AnyCPU` as a global property, which a project's own default can't override. A self-contained WinUI build then fails with "requires a supported Windows architecture", so the projects that run (the app, `zn`, and the tests) fall back to the `win-x64` runtime identifier. `Zinc.slnx` also maps every project to x64 explicitly, so that solution builds and project builds use the same output folder.
