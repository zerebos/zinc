# Writing Zinc's interface

Use this guide for text inside Zinc, including settings, menus, notices, the command palette, and `zn` output. For the README, documentation, release notes, code comments, and commit messages, follow [writing.md](writing.md).

## Start with what's on screen

Read the label, the current value, and the buttons together. What would someone still need to know before they change the setting or click a button?

In the Font group, **Bold weight** and a list of weights are enough. "How heavy bold text is" doesn't help anyone choose. **Size** looks just as straightforward, but "Ctrl+0 returns to this size." tells you something you can't see in the number box.

When you edit existing text, try leaving it alone first. If you can already tell what will happen and there's nothing important missing, keep it.

## Voice

Zinc is calm and precise. Write the way you'd answer someone sitting next to you. Contractions are fine. A useful detail usually does more to make the interface feel friendly than a second sentence reassuring someone how easy it is.

- Address the person as "you" and call the app "Zinc". Most labels need neither. Avoid "we".
- Skip the hype, apologies, and filler like "simply" or "just". "Saved to config.toml and applied" is enough.
- Use familiar terms, including technical ones people look for. "Visual bell" and "Focus follows mouse" are easier to recognize than a description of either feature.
- Use "shortcut" for keyboard shortcuts, including the quick terminal shortcut. Keep exact config keys like `quick-terminal.hotkey`.
- Use sentence case for labels, buttons, headings, and menu items. Window titles follow Windows conventions, as in "Zinc Settings".
- Describe what happens today. Mention a limitation when it affects the task at hand. Leave feature history and plans for the docs and release notes.

## The product's name

- Write "Zinc", capitalized, in all interface text. "zinc" in lowercase is only the wordmark, and it's never "Zinc Terminal".
- Credit Ghostty where people look for credits. The About page says Zinc is "built on libghostty". Elsewhere, name Ghostty only when it affects the person, for example when they import a Ghostty theme file.
- Keep brand language out of settings. That means no phosphor or glow puns, and no "lit cell" metaphors in labels or descriptions. The tagline may appear on the welcome page if it fits the layout, and nowhere else in the interface.

## Settings

### Labels

Give the setting a short, positive name. A noun phrase like "Pane animations" works well for a toggle. An action like "Write to clipboard" can make the direction of a permission clearer.

If several labels repeat the same detail, try putting it in the group heading. Under "Terminal spacing", "Left and right padding" and "Top and bottom padding" make it clear which space you're adjusting. Check that the labels still make sense in search results.

Check what else the label could mean in Zinc. "Session history" sounds like a list of past sessions. If the setting controls how many commands a tab remembers, call it "Command history limit".

- Start experimental labels with "Experimental:".
- Count from 1 wherever a person counts. "Go to workspace 3" means the third one.
- Keep the config key visible. The settings window handles this.

### Descriptions

Leave the description empty if the label and control already tell the whole story. Sometimes the useful detail is why a setting might appear to have no effect. The cursor shape picker shows the available shapes, but it can't tell you that programs like Vim can override your choice.

Leave out background facts that only helped you understand the setting. If the description says programs can tell Zinc their current folder over OSC 7, stop there. You don't need to add that Zinc never sends the folder back. Keep exceptions that affect the decision, like which programs get access to the clipboard.

**Default profile**

> New windows and workspaces use this profile. New tabs inside a pane reuse the current profile.

The second sentence matters because someone might reasonably expect a new tab to use the default too. Keep words like "only", "still", and "instead" when they change the meaning. Repeat a noun if "it" could refer to two things.

**Write to clipboard**

> Allow programs like tmux and Neovim to copy text to your clipboard using OSC 52, even over SSH.

The label gives the direction. The description says who gets access and how far it reaches. Keeping OSC 52 here also lets someone find the setting by protocol.

Settings searches the label, description, config key, page, group, and every choice's label and description. Check what would become harder to find before cutting text. Use `SearchTerms` for alternate names or spellings like "quake" or "OSC52" that people might search for. Leave out words the setting already matches.

Write in the present tense. When the label supplies the subject, start with a verb, as in "Builds the rest of the 256-color palette from the scheme's 16 colors." You can also describe the result directly, as in "Text turns black or white if its contrast falls below this ratio."

Name Zinc when it matters who does what. For example, the description for "Fallback fonts" explains when Windows takes over.

> For missing characters, Zinc tries these fonts in order before asking Windows to pick one. Separate font names with commas.

Keep a short example in parentheses if it helps. Spell out rules and exceptions, including when a change takes effect. Tell people before they make the change, as in "Applies to new windows." or "Restart Zinc to apply."

Quote other settings and choices by their exact labels. For example, *If your shell doesn't support bracketed paste, choose "Always".* For a setting outside Zinc, say where it is, as in *while "Animation effects" is off in Windows Settings*.

### Choices

Keep choice labels short enough to scan, like "Automatic", "Quit", and "Stay in the tray". Show a preview where you can, like a cursor glyph or a scheme in its own colors.

Read the choices side by side. Can you tell when you'd pick one over another? "In the background" and "Unfocused" could mean the same thing. "When another window is active" names the difference. "Always notify" works when the setting already explains which tabs qualify.

Put information that applies to every choice in the setting description. Put an exception for one choice in `SettingChoice.Detail`. For "Automatic", that might be "Zinc stays in the tray if you've set a quick terminal shortcut. Otherwise it quits."

Read the description with each choice selected. Settings shows the selected detail alongside the description. Check that they make sense together and that the description still works on its own in the reference.

### State

- Check what the interface already shows. In the shader library, a ring marks the shader in the preview. Expose "Previewing" to screen readers and keep compiler errors visible so everyone can tell why a preview failed.
- Skip placeholder text that only fills space. A minimum card height keeps shader names and buttons aligned without saying "No description in the file." Keep an empty state when it means something, like a profile that explicitly turns off inherited shaders.
- Show shared information once. A collapsed profile group says "Inherited" or lists the settings changed here. Expand it and the heading links to the source, as in "Inherits from Appearance". Keep the source on individual search results where there's no group heading.
- Mark what's changed, and offer the way back in the same place. The reset arrow sits beside a setting's name and appears only while there's something to reset. After a reset, focus moves to the setting's control.
- When a setting depends on another, disable it instead of hiding it, and say why in its description. Hide only what can't apply on this machine.
- When something can't be used, name the real cause and whose limit it is. Write "SSH hosts are turned off", not "appears to have been uninstalled".
- Show the value on anything collapsed, like a swatch with "#1E1E2E", "8, 8, 8, 8", or "None".

### Order

Put common settings first and technical ones further down. Group related controls under the one they depend on. Destructive actions go last. If there's more than one, group them under "Troubleshooting".

## Actions and undo

Use a command for action descriptions in the palette and key bindings, like "Copy the selection." A button should make sense when a screen reader announces it on its own. Use "Delete profile" or "Open folder" in place of "Yes" or "OK".

Check the same action with its related settings on and off. A profile shortcut can open a tab in the current pane while clicking the profile opens a workspace. Only show the shortcut beside the menu item when they do the same thing.

Keep a command's ID separate from its label. Renaming a command shouldn't clear its history. If people still search for the old name, keep it as a search term.

Settings apply immediately. "Undo N changes" counts what Undo will put back, which can include edits made outside Zinc. There's no Save or Discard step. Say what a reset arrow restores in its tooltip. For a profile override, use the current inherited value, as in "Reset to 11 pt".

## Notices and dialogs

A notice takes space away from the terminal. Try reading just the title and buttons. If the title identifies the update and the buttons say "Restart Zinc" and "Install when I quit", there's no need to explain both options again.

Keep the consequence someone could regret missing. Before a destructive action, identify what's affected and what will be lost. Repeat the action and its object on the confirmation button, like "Delete profile" or "Reset everything".

For a permission, say who's asking and what each grant covers. "Allow once" and "Allow in this tab" sound clear until you realize other programs in the tab can also read your clipboard, even over SSH. Explain that before the person chooses. Keep "Don't allow" as the safe default. The running command gives context, but it doesn't prove which program asked.

## Errors

Say what failed, what's still working if it matters, and what the person can do next. A button can supply the next step. Keep a useful file name, line number, or diagnostic where someone can act on it.

- If Zinc can't register a shortcut, "Another app may be using this shortcut." is as specific as the evidence allows. Name another app only when you know it's involved and that changes what to do.
- Match the action to the failure. "Open shader" helps with a compile error. If the shader file is missing, "Open config" lets someone fix the path.
- If a reload fails, tell someone whether their previous settings are still in effect. Check the startup case separately. There may be no previous settings to keep.

## Command-line help and errors

Use familiar terms like "command", "option" and "argument". Start descriptions with a verb and keep the columns readable in an 80-character terminal.

- `zn --help` gives an overview. Include a few examples someone can run.
- `zn workspace --help` helps someone find the right command. "Set the workspace color" is enough here.
- `zn workspace color --help` shows how to use it. List the colors, show how to clear one, and quote the hex color in the example so the shell passes it through.

For commands used in scripts, explain what they print. Someone using `zn workspace new` needs to know the number they get back is a terminal ID.

When an argument is invalid, explain the restriction it failed. If someone typed `--size 95%`, give the accepted range. They already know how to write a percentage.

Only suggest retrying when it's safe to repeat the command. If the connection closed before Zinc replied, the command may already have run.

## Attention and notifications

The attention dot's color and the words around it say the same thing. Use these words, which match the colors in `src/Zinc/Brand.cs`.

| State | Color in `Brand.cs` | Wording |
|---|---|---|
| Work finished out of view | `AttentionFor` | "Finished", as in "Build finished in workspace 2" |
| A program is waiting for the person | `CautionFor` | "Needs you", as in *ssh needs you in "prod"* |
| A command failed out of view | `ErrorFor` | "Failed", as in "Tests failed (exit 1) in workspace 2" |

Start with the command or program, then say what happened, then where. Include the exit code when something fails, and leave it out when it succeeds. Windows notifications use the same words, without "Zinc" in front, because Windows already shows the app's name.

## Punctuation

- No period on names, labels, buttons, choice labels, or single-phrase tooltips.
- A period on descriptions, and on any text of more than one sentence.
- Use colons to introduce a list or code, separate a label from its value ("Color: automatic", "Inherited: 11 pt"), or lead into a reset arrow's destination ("Back to the default: no shaders"). A colon never stands in for "because" or "so", and text never opens with one.
- No semicolons. Write two sentences instead, as in "Zinc shows a dot on the pane's tab. The taskbar button also flashes if Zinc is in the background."
- A comma before the last item in a list of three or more (the serial comma), as in "Tabs, splits, and folders".
- An ellipsis has three uses, and Windows uses all three. It ends a command that asks for more before it acts ("Browse…", "Set workspace folder…"), it ends a status for work that's still going ("Checking for updates…"), and it shows where text was cut to fit. Never use one as punctuation in a sentence.
- Use straight double quotes for quoting labels and names ("Vintage"), and straight apostrophes (Zinc's). Never use curly quotes, and never use single quotes for quoting. (In this guide, an example that itself contains a quoted label is shown in *italics* instead.)
- Code, keys, paths, and values appear exactly as typed, never recapitalized, like `config.toml`, Ctrl+A > C, and `C:\Users`.
- Settings descriptions can mark code with backticks, as in Markdown, and Settings draws it in a monospace font. The reference passes the backticks on, so the website can style them too. Use them for what someone types in config.toml, like an action, a key chord, a value, or a path: *A key bound to `none` goes to the program instead.* File names and keyboard shortcuts in Windows notation stay plain.
- Everywhere else (the command palette, notices, tooltips, config warnings, and `zn`'s output), text is plain. So when a word someone types in config.toml sits in a sentence where it could read as an ordinary word, put it in double quotes, as in *unknown action "teleport"*. File names, paths, and keyboard shortcuts stay bare, because they can't be misread.
- Keyboard shortcuts use Windows notation, like Ctrl+Shift+T and Win+`.
- No em dashes and no exclamation marks.

## Before you finish

Read the result in context, including the narrow layout and any disabled or error states. Check the wording against what the control actually does. If you removed a sentence, can someone still find the setting, predict the result, and tell how to recover?
