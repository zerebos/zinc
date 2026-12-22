# Working on Zinc

If you already have Zinc installed, [give the dev build its own config](#running-a-dev-build) before you launch it. Otherwise, you might end up testing your installed copy.

See the [architecture guide](architecture.md) for how Zinc works and the [release guide](releasing.md) for installers, updates, and publishing.

[Building](#building) · [Testing](#testing) · [Troubleshooting](#troubleshooting) · [Code style](#code-style) · [Settings](#adding-a-setting) · [Actions](#adding-an-action) · [Updating Ghostty](#bumping-ghostty)

## What you need

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- The .NET 10 SDK and PowerShell 7.4 or later (`pwsh`)
- Git and [Zig](https://ziglang.org) 0.17.0 on your `PATH`. Ghostty requires this version of Zig.

You can build and run Zinc without Visual Studio. For `dotnet publish`, install Visual Studio Build Tools with the C++ workload. The command-line tool (`zn`) uses Native AOT and needs the MSVC linker. For ARM64 publishing, include **MSVC Build Tools for ARM64/ARM64EC** too.

## Building

Run these commands in PowerShell from the repository root. The solution builds for x64 by default. For ARM64, use the [project commands below](#building-for-arm64).

```powershell
pwsh scripts/build/libghostty.ps1
dotnet build
dotnet test
```

The first command fetches the pinned version of Ghostty, applies Zinc's patches, and builds the three native DLLs in `native/x64`. You can skip it on subsequent builds unless the native sources, patches, Ghostty version, or Zig version change.

The script resets `external/ghostty` each time it runs. Keep any changes you need in `patches/ghostty`. If Zig reports `unable to load '<file>': Unexpected`, give the script a chance to retry. Zig caches the work it finished.

### Building for ARM64

You can cross-compile from x64. Build the projects individually because `Zinc.slnx` only includes x64. Adding ARM64 to the solution would make it the default for `dotnet build`.

```powershell
pwsh scripts/build/libghostty.ps1 -Arch arm64
dotnet build src/Zinc/Zinc.csproj -p:Platform=ARM64
dotnet build tests/Zinc.Tests/Zinc.Tests.csproj -p:Platform=ARM64
```

The DLLs go in `native/arm64`. You'll need an ARM64 machine to run the app and tests. CI runs both architectures.

### Off Windows

Zinc only runs on Windows, but part of it builds on macOS and Linux, which is enough to work on `Zinc.Core` there. `src/Zinc.Platform.props` decides it. On Windows every project targets the Windows SDK, and anywhere else `Zinc.Core` and the tests build for plain .NET.

```sh
scripts/build/macos.sh         # libghostty-vt and the PTY helper, into native/macos-arm64
dotnet test --project tests/Zinc.Tests
```

The tests that need Windows fail there (the registry, `cmd.exe`, and the sprite and shader DLLs, which aren't built for other platforms yet). Compare a run against one from before your change instead of expecting a clean pass.

`scripts/dev/check-windows.sh` compile-checks the Windows build from the same machine: `Zinc.Core` and the tests for the Windows SDK, and the app's C#. It can't run any of it, and it can't see the XAML, so a change still needs a real build and `dotnet test` on Windows before it's done.

[portability.md](portability.md) says what runs off Windows today and what's left.

## Running a dev build

Zinc normally sends a second launch to the copy already using the same session file. Set `ZINC_CONFIG` in a fresh PowerShell session to run your build independently. The file doesn't need to exist yet.

```powershell
$env:ZINC_CONFIG = "$env:TEMP\zinc-dev\config.toml"
dotnet run --project src/Zinc
```

With just `ZINC_CONFIG` set, Zinc skips session restore and saving. You can run several copies side by side. To test restoring a session or handing off a second launch, set `$env:ZINC_SESSION` to a separate file like `"$env:TEMP\zinc-dev\session.json"` before you start Zinc.

The dev build also leaves your jump list, sign-in entry, Explorer menu, `zn` on `PATH`, and default terminal registration alone. For custom color schemes, put a `themes` folder next to the test config.

Zinc bundles the Windows App SDK, so you can also launch the executable directly from the same PowerShell session. Use `-c Release` when building for performance tests.

| Debug build | Executable |
| --- | --- |
| x64 | `src/Zinc/bin/x64/Debug/net10.0-windows10.0.26100.0/win-x64/zinc.exe` |
| ARM64 | `src/Zinc/bin/ARM64/Debug/net10.0-windows10.0.26100.0/win-arm64/zinc.exe` |

### Environment variables

| Variable | What it does |
| --- | --- |
| `ZINC_CONFIG=<file>` | Uses a separate config instead of `%APPDATA%\Zinc\config.toml` and isolates the run as described above. |
| `ZINC_SESSION=<file>` | Restores and saves this session instead of `%APPDATA%\Zinc\session.json`. Launches that share a session go to the same process. |
| `ZINC_SHELL=<command>` | Sets the first tab's shell unless you specify one on the command line. With neither override, Zinc tries the profile's `command`, then pwsh, Windows PowerShell, and cmd in that order. |
| `ZINC_LOG=<file>` | Writes a debug log with short timestamps for scripts. |
| `ZINC_PERF=1` | Adds frame times for each pane to `ZINC_LOG`. |
| `ZINC_TRACE=<file>` | Records the raw bytes from the shell, including escape sequences. |
| `ZINC_CRASH_LOG=<file>` | Overrides `%APPDATA%\Zinc\crash.log`. |
| `ZINC_UPDATE_URL=<address>` | Checks a folder or web address for updates instead of the built-in source. |
| `ZINC_JUMP_LIST=1` | Updates the taskbar jump list even with `ZINC_CONFIG` set. |
| `ZINC_DEFTERM_TEST=1` | Accepts consoles under a test CLSID so the registered default terminal keeps working. |

Zinc sets `ZINC_PIPE`, `ZINC_TERMINAL_ID`, and `ZINC_ZN` for `zn`. It also sets `ZINC_BASH_*`, `ZINC_ZDOTDIR`, `ZINC_CMD_PROMPT`, and `ZINC_ELVISH_RC` for shell integration. Leave those to Zinc.

## Testing

Before opening a pull request, run both commands. The test project doesn't reference the app, so the tests can pass even if `src/Zinc` won't compile. A full rebuild also catches warnings in files an incremental build would skip.

```powershell
dotnet build Zinc.slnx --no-incremental
dotnet test
```

The suite uses xUnit v3 with Microsoft.Testing.Platform, selected in `global.json`. Run it whenever you change the bindings, `TerminalSession`, `ConPty`, or Ghostty.

- `AbiTests` checks the binding structs and enums against Ghostty's `ghostty_type_json()` manifest and checks that each imported function exists.
- The session tests run real shells like `cmd.exe` on ConPTY without opening a window. The output flood test in `KeyRecordTests` runs in a separate copy of `Zinc.Tests.exe` so the runner can stop it if a deadlock blocks both the key press and session cleanup.
- Tests tagged `LocalPrograms` skip programs you don't have installed, like Git Bash, Clink, or a WSL distribution. To skip the whole group, run `dotnet test -- --filter-not-trait "Category=LocalPrograms"`.

[CI](../.github/workflows/ci.yml) runs on pull requests and pushes to `main`. The [shared build workflow](../.github/workflows/build.yml) treats warnings as errors and runs the tests on x64 and ARM64. The x64 runner also builds the file-based scripts and cross-compiles the native DLLs for the ARM64 runner.

### Checking the interface

Try layout and window changes with the defaults first. Your own settings can hide bugs. Include the combinations you tried in the pull request.

- Set `pane-headers` to `auto` and `always`.
- Try `pane-gap` at zero and with space between cards.
- Move workspace tabs between the top and the sidebar.
- Turn tabs inside panes on and off.

Posted `WM_CHAR`, `WM_KEYDOWN`, and `WM_MOUSEWHEEL` messages work, but posting a key doesn't change modifier state. WinUI also reads pointer messages, so posted mouse clicks never reach the controls. Use UI Automation for buttons and give each one an `AutomationProperties.Name` so screen readers and tests can find it.

Check real clicks, modifier shortcuts, hover effects, and pointer shapes by hand. Screenshots leave the pointer out.

### Replaying input

Set `ZINC_TEST_KEYS` before launching a [dev build](#running-a-dev-build). Each window replays one entry per second through the actual key bindings. With the default bindings, `ctrl+f24` gives you a one-second pause.

```powershell
$env:ZINC_TEST_KEYS = 'alt+shift+plus,ctrl+f24,alt+left'
```

- `palette:<exact title>` runs a palette command. Check scripts before renaming a title. If replay can't find it, Zinc logs the miss and continues.
- `menu:Split pane/Split right` follows the workspace context menu.
- Prefix entries with `w1:` or `w2:` to target a window in launch order. For example, use `w1:ctrl+shift+n` to open the second window and `w2:test:pane-window-left:0` to drop its focused pane onto the first window's pane 0. Set `new-workspace-page = false` under `[window]` first.
- [MainWindow.TestKeys.cs](../src/Zinc/MainWindow.TestKeys.cs) lists the `test:` commands for drags, cell clicks, pastes, file drops, garbage collection (`test:gc`), and dispatcher exceptions (`test:throw`).

The update tests drive packaged builds, so these hooks ship in every build. They can change at any time.

| Variable | Effect |
| --- | --- |
| `ZINC_TEST_DETERMINISTIC=1` | Keeps the cursor focused and steady, disables Mica, and stops attention dots from pulsing. |
| `ZINC_TEST_STILL=1` | Stops just the attention dots from pulsing. |
| `ZINC_TEST_APPEARANCE` | Forces `light` or `dark` regardless of Windows and Zinc settings. |
| `ZINC_TEST_CLIPBOARD=<text>` | Supplies text in place of reading your clipboard. |
| `ZINC_TEST_UNFINISHED_SETTINGS=1` | Shows settings marked `Unfinished`. |

## Troubleshooting

### The build fails with MSB3027

Close the copy of Zinc running from `bin/`. It locks the files the build needs to replace. You can leave an installed copy running.

### A new worktree is missing the native DLLs

Git ignores `native/` and `external/`. Run the [native build](#building) in the new worktree, or share the main checkout's `native/` folder if both use the same native code. From the main checkout, create a junction with `cmd /c mklink /J ..\zinc-feature\native native`.

> [!WARNING]
> Before removing the worktree, unlink the junction with `cmd /c rmdir ..\zinc-feature\native`. Otherwise `git worktree remove` can delete files in the original folder through the junction.

### A program looks wrong

If colors are missing, check whether the shell you launched Zinc from sets `NO_COLOR`. Programs inside Zinc inherit it. Clear it before launching again. For unexpected terminal behavior, set `ZINC_TRACE` to a file and check which modes the program enables.

### Debug logs and pointer flicker

Set `ZINC_LOG` for a dev run or turn on the debug log in **Settings > Advanced > Troubleshooting**. The default path is `%APPDATA%\Zinc\logs\zinc.log`. In Core, use `Log.Write` to add a line. A background thread writes the log, so call `Log.Flush` before reading it from code.

With logging enabled, run **Trace the pointer (15 s)** from the command palette and reproduce the flicker. The log shows what set the pointer shape in each window. Windows can ask every window to refresh its pointer when just one changes. WinUI may answer with the arrow until the pointer moves.

### Checking for a memory leak

A closed pane in a `memory:` line might just be waiting for garbage collection. Replay `test:gc,ctrl+f24,test:mem` to collect, pause, then collect again and log what's still around.

With debug logging on, `MemoryLog` writes a sample three seconds after startup, enabling logging, or opening or closing a window, pane, or Settings. It also checks every ten minutes and logs changes of at least 5 MB in private memory since the last sample.

Each sample includes private memory and its change, working set, .NET heap, graphics memory, thread and handle counts, open panes and windows, and closed ones that haven't been collected.

### Crashes

Check `%APPDATA%\Zinc\crash.log` even if debug logging was off. A native WinUI crash can end the process before .NET sees it. If Windows Error Reporting saved a dump in `%LOCALAPPDATA%\CrashDumps`, open it in `cdb` and run `.ecxr; kn`.

## Code style

CI treats warnings as errors. Our `.editorconfig` flags unused private members, parameters, and assignments. Remove them or explain why they're needed.

- Name booleans after the state they report (`IsOpen`, `HasFocus`). For `Config` properties, follow the TOML key instead.
- Use `_name` for private instance and static fields. Name static readonly fields like constants (`TweenLength`).
- Write ESC as `\e` in strings.
- Explain what the code does or prevents in the present tense. Put the history in the commit message. Keep a `<summary>` when it adds information like units, what null means, or when a value changes.
- Wrap multiline comments at about 120 columns. Leave single-line comments alone. There's no hard limit and no need to rewrap code just for width.
- Keep each Markdown paragraph or list item on one line so a small edit doesn't reflow the rest. Leave existing wrapping alone outside the parts you're rewriting.
- Use LF for text files except `.cmd` and `.bat`, which use CRLF. `.gitattributes` handles conversion on checkout and staging.

Follow the [interface writing guide](ux-writing.md) for app text, accessibility labels, and `zn` output. See [Writing for Zinc](writing.md) for documentation, changelogs, comments, and commit messages. Add a line under [Unreleased](../CHANGELOG.md#unreleased) for every user-visible change.

For additional suggestions, run these checks. Keep `--verify-no-changes` or `dotnet format` will edit the files.

```powershell
dotnet format style Zinc.slnx --verify-no-changes --severity info
dotnet format analyzers Zinc.slnx --verify-no-changes --severity info
```

## Adding a setting

The Settings window, website reference, and config schema all read the settings catalog. A setting's page can change without changing its TOML key. For example, **Ask before closing** lives on General and still uses `window.confirm-close`.

1. Add a property to [Config.cs](../src/Zinc.Core/Config.cs) and give it a default in the initializer. Name it after the key, even for booleans (`ConfirmClose` for `confirm-close`).
2. In [Settings](../src/Zinc.Core/Settings), open `SettingsCatalog.<Section>.cs` for the page. Add the group, key, label, description if needed, kind, range or choices, and binding. Follow the [interface writing guide](ux-writing.md) for the text.
3. Use a `Bind` helper where possible (`Bool`, `Number`, `Text`, `Color`, `Enum`, or `Paths`). For `Bind.Custom`, list the documented TOML forms in `Accepts`. The schema flags other spellings even if the reader accepts them.
4. Implement the behavior and add a [changelog entry](../CHANGELOG.md#unreleased) when users can try it. If only the parser and tests are ready, set `Unfinished = true` to keep it out of Settings and the reference. Remove the flag when the setting works.
5. Run `dotnet test`. `SettingsCatalogTests` checks bindings, range endpoints, and coverage of `Config` properties. `ConfigSchemaTests` compares the schema with the reader.

Taplo uses each choice's label and detail for completions. If you leave out the setting description, the schema lists the choices and TOML values in the key's description. A null choice means omitting the key.

### Adding a custom card

Some cards, like **Settings backup**, don't correspond to a single TOML value. They still need catalog entries so Settings can place them and search can find them.

1. Add a `SettingsCardId` and an entry in [SettingsCatalog.Cards.cs](../src/Zinc.Core/Settings/SettingsCatalog.Cards.cs). Choose a page and group, then supply the label and description. A card appears at the end of its group. A null group puts it above the groups.
2. Build the card using `CatalogRow` to read its text. Handle the ID in `BuildCard` in [SettingsWindow.Cards.cs](../src/Zinc/SettingsWindow.Cards.cs). The build catches missing cases.
3. Run `SettingsCatalogTests` to check that the page actually shows the group you chose.

## Adding an action

If someone can bind a shortcut to it, register it in [Actions.cs](../src/Zinc.Core/Input/Actions.cs). Include its name, palette title, description, category, and any argument it accepts. For example, `split right` is the `split` action with a direction.

Handle pane actions in `TerminalControl.RunAction` and window actions in `MainWindow.HandleAction`. The website picks up the new entry from the reference export.

## The reference and the schema

To see what the website will receive, run the exporter from the repository root.

```powershell
dotnet run scripts/dev/export-reference.cs
```

Look in `dist/reference` for two files. Both use LF line endings.

- `zinc-reference.json` contains the settings catalog (including `SettingsCatalog.TopLevel.cs`), actions and arguments from `Actions.cs`, key names from `KeyChord`, and notices from `OpenSourceNotices`.
- `config.schema.json` describes `config.toml` for editors. New configs point to `ConfigSchema.Url` in their first line (`#:schema`). The schema uses that URL as its `$id`.

### Changing the export format

The website rejects an unknown `ReferenceExport.Format`. Adding a field is safe because older readers skip it. If you remove a field, rename it, or change its meaning, increment the format number in the same change. Mention it in the changelog and update the website reader before syncing that release.

### Renaming a config key

Add the old name to `ConfigFile.RenamedKeys` and keep it in the schema as deprecated. Explain that the old name still works. Settings writes the new name the next time someone changes that value.

Keep the schema URL stable as long as Zinc can read older configs. If a change ever breaks compatibility, give the new schema a versioned URL and update `ConfigSchema.Url`. Keep the old schema available for existing `#:schema` lines.

## Bumping Ghostty

Within libghostty-vt 1.x, new functions, enum values, and fields at the end of sized structs are additive. You usually only need new bindings to use new features. Review the full API for a major version change.

### Before changing the pin

Save a baseline with the current DLL.

```powershell
dotnet run scripts/dev/vt-bench.cs -- --save before
```

If you're changing the bindings, keep a copy of the old DLL and build the benchmark now with `dotnet build scripts/dev/vt-bench.cs -c Release -o <folder>`. A benchmark built with the new bindings may no longer load the old DLL.

### Updating the native build

1. Change `$Tag` and `$Commit` together in [libghostty.ps1](../scripts/build/libghostty.ps1). The script checks that the `vt-` tag points to that commit. Raise `LibraryVersion.Minor` if the bindings now require a newer minor release.
2. Review `patches/ghostty`. Each patch header explains how to tell whether Ghostty already includes the fix. Drop those patches and update any that no longer apply.
3. Run `pwsh scripts/build/libghostty.ps1`. If `zinc-sprite.dll` fails to build, check Ghostty's `Face`, canvas, and `Metrics`. The sprite code is outside the public API. `SpriteTests` covers the behavior Zinc depends on.
4. Run `pwsh scripts/build/gen-keys.ps1` to regenerate `GhosttyKey.g.cs` from the new header.

To run a patch's tests from `external/ghostty`, use `zig build test-lib-vt -Dtest-filter=<name>`. The full `zig build test` needs POSIX headers that Windows lacks.

### Checking bindings and licenses

Read the header diff, including the comments. `AbiTests` checks structs, enums, and exports, but the manifest can't tell you whether a function's arguments changed, what a null pointer means, or which type a getter writes.

Update the Ghostty commit in [OpenSourceNotices.cs](../src/Zinc.Core/OpenSourceNotices.cs). Compare the bundled libraries against `external/ghostty/deps/libghostty-vt-third-party.json`. Check versions and license changes, and add new license texts under `assets/licenses`. The sprite DLL pins z2d separately in `native-src/sprite/build.zig.zon`. Match the version in Ghostty's `build.zig.zon`.

Run `dotnet test`, including `OpenSourceNoticesTests`, then compare performance.

```powershell
dotnet run scripts/dev/vt-bench.cs -- --compare before
```

The benchmark generates the same plain text, mixed UTF-8, and styled text from a fixed seed on each run. It warms up each workload and records the best of seven runs in `dist/bench` by Ghostty commit.

Expect about 2% variation on a quiet machine and 5% on a busy one. If a workload slows down by more than 10%, repeat the comparison. To reduce the effect of other activity, alternate between the old and new DLLs with `--dll <path>`. The default is the copy in `native/x64`.

## The scripts

Run the C# scripts with `dotnet run <file>`. They use the .NET SDK and reference `Zinc.Core`. Write new scripts this way unless they mostly run other programs, in which case use PowerShell.

The three native DLLs target `windows-gnu` so Zinc doesn't need to ship a C runtime. Check the imports of any new DLL for dependencies beyond the Universal CRT, kernel32, and ntdll. For example, a `windows-msvc` build can require `vcruntime140.dll`.

| Script | Purpose |
| --- | --- |
| `scripts/build/libghostty.ps1` | Fetches and patches Ghostty, builds `ghostty-vt.dll`, then runs the sprite and shader builds. |
| `scripts/build/sprites.ps1` | Builds `zinc-sprite.dll` from Ghostty's built-in glyphs and the C API in `native-src/sprite`. |
| `scripts/build/shader.ps1` | Builds the GLSL to HLSL translator (`zinc-shader.dll`) from `native-src/shader`, glslang, and SPIRV-Cross. |
| `scripts/build/zig.ps1` | Shares Zig targets and retry logic across the native builds. |
| `scripts/build/gen-keys.ps1` | Regenerates `GhosttyKey.g.cs`. |
| `scripts/build/macos.sh` | Builds libghostty-vt and the PTY helper for macOS, into `native/macos-arm64`. |
| `scripts/dev/check-windows.sh` | Compile-checks the Windows build on macOS or Linux. It runs nothing. |
| `scripts/dev/vt-bench.cs` | Measures terminal parsing speed. |
| `scripts/dev/export-reference.cs` | Exports the website reference and config schema. |
| `scripts/dev/update-themes.ps1` | Refreshes `assets/themes` from iTerm2-Color-Schemes. Review the diff before committing. |
| `scripts/release/release.ps1` | Builds Velopack packages in `dist/release` by default. See [Testing an installer locally](releasing.md#testing-an-installer-locally). |
| `scripts/release/release-notes.cs` | Prints a changelog entry or checks it with `--check`. |
| `scripts/release/release-page.ps1` | Adds download links and labels the files on GitHub before publication. |
| `scripts/release/check-publish.ps1` | Finds required assemblies missing from `zinc.deps.json` after trimming. |

## Forking

If you distribute a fork, give it its own name and icon. Use separate identifiers too, or installing the fork can replace Zinc's shortcuts, sign-in entry, and registry keys.

- The Velopack package ID and title. `release.ps1` defaults to `-PackId Zinc`.
- The default-terminal CLSIDs, `DefaultTerminal.Clsid` and `DefaultTerminal.TestClsid` in `src/Zinc.Core/Pty/DefaultTerminal.cs`.
- The update source, `ZincRepositoryUrl` in `Directory.Build.props`.
- The sign-in entry's name, `Zinc`, in `InstallCleanup.RunValue` (`src/Zinc.Core/Pty/InstallCleanup.cs`) and `LoginStartup.ValueName` (`src/Zinc/LoginStartup.cs`).
- The data folders, `%APPDATA%\Zinc` and `%LOCALAPPDATA%\Zinc`. `AppFolders` names them, but `ConfigFile.cs` and `Cli/CliPipe.cs` build the `%APPDATA%` path themselves. `CliPipe.cs` has to, because `zn` compiles it without the rest of Core.
