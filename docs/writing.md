# Writing for Zinc

In the README, show where you can put your workspaces. In the changelog, tell someone who just updated how to move them back to the top.

Use this guide for the README, website, documentation, release notes, code comments, and commits. For text inside Zinc, including `zn` output, follow [the interface guide](ux-writing.md).

Call the app Zinc in prose. Zinc uses libghostty, the same terminal engine that powers Ghostty. Credit Ghostty without implying that Zinc is an official Windows port.

## What to keep when you edit

Keep the details that help someone picture what happens, decide what to do, or understand why you made a choice. A sentence can be short and still leave the reader guessing.

> `Ctrl+L` at the prompt now moves the screen into scrollback, command marks included. Commands that explicitly clear scrollback still clear it.

You could end the second sentence with “still do.” Repeating “clear” makes the exception easier to follow.

> You can mix and match, too. Zinc picks up changes as soon as you save the file. If you change a setting through the UI, Zinc leaves your comments and formatting alone.

The first sentence connects two ways of configuring Zinc. Without it, readers have to work out for themselves whether they can use both.

When you need to cut something, look for the second explanation of the same feature, a list that's already in the reference, or a paragraph about the implementation that doesn't change what the reader needs to do.

## README

Start with what Zinc is. Show how it works with an example someone could try. Switching between PowerShell and WSL in one pane while a dev server stays visible in another explains why each pane gets its own tabs.

There's room for the story behind a decision. Use “I” when the maintainer is speaking from experience. Keep personal details grounded in something they've actually said or written. If you're missing the story, leave it out or ask.

Keep installation instructions easy to scan. Put limitations that might affect someone's decision to install Zinc near the download. Keep prerequisites beside the feature they affect. Link to the guide for the full compatibility list.

## Website

The homepage can lead with a reason to try Zinc. Show what the reader would see in a screenshot or a short example. “The rows get farther apart, but the borders still meet” tells someone what to look for when they change the line height.

## Changelog and release notes

Write one set of notes for the changelog, GitHub release, and website. Keep ordinary patch notes terse. Most changes fit in one sentence of about 10–20 words. A simple fix can take fewer. Give a change more room when readers need to understand a tradeoff, a compatibility issue, or an upgrade step.

For a bug fix, describe the problem someone would recognize. “Fixed” usually tells them enough about the outcome. If the sentence runs together, give the action and its effect a little space.

> Fixed an issue where pressing `Escape` to close "Find" could move focus to another pane.

Keep the words that narrow a claim. In “The diagnostics report now lists the fallback fonts Zinc used,” the last two words tell readers the list only includes fonts that actually rendered a character.

Parentheses work well for a quick example or a sense of scale. Keep a condition readers need to act on in the main sentence.

> Fixed quoted paths (like those copied from File Explorer) causing shells to start in the wrong folder.

Mention new diagnostic capabilities. Leave implementation details and troubleshooting steps in the docs unless they affect what someone needs to do after updating.

A milestone is worth celebrating. “Zinc's first stable release is here!” fits the occasion. A personal thank-you or a quick way to try a feature can follow. Skip the introduction when you have nothing in particular to say.

If people need to take action or a default changed significantly, put **Upgrade notes** first. Say who is affected, what changed, and how to get the previous behavior back when possible. Give the exact settings path. List the change once.

### Release format

Add changes under `## Unreleased` in `CHANGELOG.md`. A dated heading looks like `## 0.1.1 (2026-12-14)`. Keep the parentheses. Put any introduction before the first section. Use hyphen bullets under headings such as `### Upgrade notes`, `### New`, `### Changed`, and `### Fixed`. Omit empty sections. For a patch with just fixes, start with `### Fixed`.

Use backticks for keys, commands, and settings paths. Quote a UI label when it could be mistaken for an ordinary word. Keep the rest plain so it reads well in Zinc. Return the entry without an enclosing code fence.

When editing past releases, preserve version headings and dates exactly. Check migration steps, measurements, compatibility limits, and fixes against the original. Keep the facts true for that release.

## User guides

Choose the style for what the reader is doing. A short example can help in any section. The difference is whether the reader needs to follow along.

### Everyday documentation

Start with the action or answer someone came for. Give separate tasks their own paragraphs so readers can skim. When a feature's usefulness isn't obvious, show how it helps in a familiar situation. The example should still make sense to someone reading on their phone.

> Press `Ctrl+Alt+T` to open the start page. Press `Enter` to open your default profile in its usual folder.
>
> If you're working on a project, pick its folder and a two-pane layout before pressing `Enter`. Both terminals start in that folder, and so will any new tabs you open in the workspace.

Pick examples that show why a distinction matters. If you're explaining how the default profile and profile order work independently, put the default profile second in the list.

Let the example do some of the explaining. Use the surrounding prose or a comment to point out something the reader might miss, like why a Windows path uses single quotes in TOML. You don't need to walk through every line.

### Tutorials

Use a tutorial when the reader wants to learn by trying something, as in Getting Started. Pick a small, useful goal. Establish where the reader starts, then walk through one example in an order they can follow. Let them see the result before explaining why it matters.

> With the default layout, press `Alt+Shift+Plus` to split your workspace. Click the pane on the right and press `Ctrl+Shift+T`.
>
> See where the new tab opened? Each pane has its own tabs. You can switch between shells on the right and still see your dev server on the left.

Write as if you're trying it together. Ask a question when the reader can answer it by looking at Zinc. Give them a moment to experiment where there's something worth discovering. Skip the running commentary on familiar steps.

Pick one way to accomplish the task. Alternate shortcuts and configuration details can usually wait until the reader has finished the exercise.

Reuse a familiar example when it gives the reader a head start. The `zn` walkthrough builds the same workspace as Getting Started, this time from a script. Someone who skipped Getting Started should still be able to follow along.

### Reference

Put the name, shortcut, value, or default where someone can find it quickly. Use a table for comparisons, like which shells report exit codes. Keep exceptions beside the entries they affect.

Someone looking up a shortcut may already know how to change it. Keep the reference easy to scan and link to the guide for instructions. In the guide, show how to change a shortcut and link back to the full list of actions.

### Formatting

Use the names people see on screen. Bold a control they need to click. Use backticks for paths like `Settings > Keyboard`, commands, config keys, and versioned dependencies. Write a shortcut as one chord. Use `<kbd>Ctrl+Shift+T</kbd>` in website MDX and backticks in Markdown.

Save notes and warnings for things someone might regret missing. Undo in Settings can also undo changes made in a text editor. That's worth calling out. A second way to open Settings can usually stay in the paragraph.

## Development and architecture

Put prerequisites before commands. After a build step, explain anything that affects the next run, like when you can skip rebuilding the native DLLs.

When explaining a mechanism, follow the events in order. If an obvious approach fails, explain why. For example, a replaced canvas might still be registered with the window. That detail helps the next developer understand why removing the last reference isn't enough.

## Code comments

Explain the behavior, constraint, or failure someone might miss when reading the code. Use the present tense. A member summary can start with a verb. A fragment is fine for a short inline note. Skip comments that repeat the code and leave the debugging history for the commit.

See [Code style](development.md#code-style) for line width and documentation comments.

## Commit messages

Use a short, lowercase, imperative subject with no trailing period, like `show real status on the error page`. Add a body when the reason would be hard to infer from the diff. [Contributors](../CONTRIBUTING.md) don't have to match this convention.

## Wording and punctuation

- Use contractions when they sound natural. Keep “now,” “still,” and “also” when they connect ideas or distinguish old behavior from new.
- Use “you” for the reader and “Zinc” for the app. “We” works when walking through an example together.
- Use a colon after a genuine lead-in or before a list or code block. If the relationship is cause and effect, write “because” or “so.”
- Use the serial comma. Prefer periods or parentheses to semicolons and em dashes. Avoid trailing possessive apostrophes when there's an easy alternative, like “the Windows default terminal.”
- An aside can earn its place by explaining a real decision. Don't add one just to make a section sound friendly.

Read the surrounding paragraphs once before you finish. If you've been working section by section, read the whole document together, too. Look for repeated explanations, missing transitions, and references to things you moved or removed.
