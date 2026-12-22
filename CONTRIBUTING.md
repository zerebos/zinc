# Contributing to Zinc

Thank you for helping out with Zinc!

## Before you start

**Bug fixes and small changes** can go straight to a pull request. If nobody's reported the bug yet, a short issue helps too. It gives other people who run into the same problem somewhere to follow the fix.

**For a new feature or a big refactor**, [open an issue](https://github.com/zerebos/zinc/issues/new/choose) or [start a discussion](https://github.com/zerebos/zinc/discussions) first. Tell me what you're trying to do and what's getting in the way. I maintain Zinc on my own, and I'd hate for you to spend a weekend building something I can't merge.

## Reporting a bug

If you've found a security problem, [report it privately](SECURITY.md#reporting-a-problem).

For other bugs, use the [bug report form](https://github.com/zerebos/zinc/issues/new?template=bug_report.yml). Include the steps to reproduce the problem. If it only happens in one shell or with a particular command, that's especially helpful.

You'll find your Zinc version under `Settings > About`. Run `winver` to get your Windows version and build number.

### Including a debug log

1. Turn on **Debug log** under `Settings > Advanced > Troubleshooting`.
2. Reproduce the problem.
3. Go back to Troubleshooting and click **Copy log**. You can turn logging off now.
4. Check the log for anything you'd rather keep private (like folder names or window titles) before pasting it into the report.

**If the pointer flickers or changes to the wrong shape**, turn on logging first. That adds **Trace the pointer (15 s)** to the command palette (`Ctrl+Shift+P`). Run it just before reproducing the problem so you can catch it in those 15 seconds.

## Working on the code

The [development guide](docs/development.md) covers building Zinc, [running it alongside an installed copy](docs/development.md#running-a-dev-build), testing, and [code style](docs/development.md#code-style).

Before changing an area, read the relevant section of the [architecture guide](docs/architecture.md). A lot of the rules in there came from bugs we've already fixed once.

For text in the app or `zn`, follow the [interface writing guide](docs/ux-writing.md). For documentation, release notes, code comments, and commit messages, see [Writing for Zinc](docs/writing.md).

## Opening a pull request

Run both commands before opening a pull request. The tests don't build the app, so they can pass even if Zinc won't compile.

```powershell
dotnet build Zinc.slnx --no-incremental
dotnet test
```

The build should finish with no warnings and all tests should pass. CI checks both.

- Explain what changed and why. Link the issue or discussion for a new feature or big refactor.
- Describe what you tested and anything you couldn't check, like how the pointer behaves on hover. Include a screenshot for visible changes.
- For changes to the layout, tabs, sidebar, or window controls, mention [which settings you tried](docs/development.md#testing).
- If users will notice the change, add a line under [Unreleased](CHANGELOG.md#unreleased).
- Update any affected guides in the same pull request, including the [release guide](docs/releasing.md) if you change packaging or publishing.

## AI use

AI tools are welcome for code and text. If AI wrote or substantially shaped an issue, comment, or pull request, name the tool and say what it did. Review and submit the work yourself. Test any changes before you send them.

Read the [AI policy](AI_POLICY.md) before contributing with AI. Pull requests that ignore it are closed without review.

## Commit messages

You don't have to follow a particular format. I usually use a short, lowercase subject like `fix powerline triangles` and add a body if the reason isn't obvious from the diff. I may reword the message when squashing a pull request.

## License

Zinc is licensed under [Apache-2.0](LICENSE), and contributions come in under the same license (section 5). There's nothing extra to sign.
