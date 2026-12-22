# Releasing Zinc

Pushing a version tag starts the [Release workflow](../.github/workflows/release.yml). Once both builds pass, the workflow publishes the release on GitHub and installed copies can pick it up.

If you just want to try the installers, go to **Actions > Release > Run workflow**. This builds, tests, and packages Zinc for x64 and ARM64. GitHub keeps the files for a week. A manual run skips the tag, version order, and changelog checks, leaves out delta packages, and publishes nothing.

> [!WARNING]
> The installers from a dry run use the same app ID as a regular release. Installing one can take over your Start menu shortcut, sign-in entry, and default terminal registration. Use a VM or [build a test package](#testing-an-installer-locally).

## Preparing a release

Start with a full clone, including tags. Run the commands below in PowerShell from the root of the repository.

1. Check `ZincVersion` in [Directory.Build.props](../Directory.Build.props). Keep it at the stable version you're working toward throughout the previews. For example, `0.1.2-pre.1`, `0.1.2-rc.1`, and `0.1.2` all use `0.1.2`.
2. In [CHANGELOG.md](../CHANGELOG.md), rename `## Unreleased` to `## 0.1.2 (YYYY-MM-DD)` using the actual version and release date. Add an empty `## Unreleased` above it. The same entry goes into the update package and under **What's new** on GitHub. See [Changelog and release notes](writing.md#changelog-and-release-notes).
3. Review the [roadmap](../ROADMAP.md). Remove what just shipped and move anything whose priority has changed.

Check the notes before committing. Use the full version, including any preview suffix, without the leading `v`.

```powershell
$version = '0.1.2'
dotnet run scripts/release/release-notes.cs -- $version --check
```

This prints the release notes and fails if the entry is missing or anything is still under **Unreleased**.

### Choosing a preview number

Each version has to sort above every published version, including previews. For example, you can go from `pre.1` to `pre.2` to `rc.1`, then drop the suffix for the stable release. Once you've shipped `rc.1`, going back to `pre.3` would be a downgrade because the label is compared first.

Never reuse a published version, even if you delete the release. Anyone who already installed it won't get a second build with the same number.

## Publishing

Commit the changes and tag the release commit. Before pushing the tag, check the version the build picked up.

```powershell
git tag "v$version"
dotnet msbuild src/Zinc.Core/Zinc.Core.csproj -nologo -t:ZincGitVersion -getProperty:ZincPackVersion
```

The result should match `$version`. A `-dev` suffix means the build didn't find a matching tag on the current commit. If both a stable tag and a preview tag match, the stable one wins. **Settings > About** and `XTVERSION` also include the short commit hash, like `0.1.2+a1b2c3d`.

Once the release commit is on `main`, push just the release tag.

```powershell
git push origin "v$version"
```

The workflow checks the tag, version order, and changelog, then builds and tests both architectures. It uploads everything to a draft and publishes it last. GitHub marks versions with a suffix as pre-releases.

**If publishing fails**, check [GitHub Releases](https://github.com/zerebos/zinc/releases) first. If the workflow left an unpublished draft for this tag, delete just that draft and keep the tag. Rerun the original tag workflow. Starting a new run by hand would only give you another dry run.

## After publishing

Check the download links and release notes on GitHub. Each architecture has its own update feed and packages.

| Architecture | Installer | Portable zip | Update feed |
| --- | --- | --- | --- |
| x64 | `Zinc-win-Setup.exe` | `Zinc-win-Portable.zip` | `releases.win.json` |
| ARM64 | `Zinc-win-arm64-Setup.exe` | `Zinc-win-arm64-Portable.zip` | `releases.win-arm64.json` |

Installed copies check their own feed daily. Stable builds only get stable releases. Preview builds also get newer previews. Portable users download a new zip.

After a **stable release**, bump `ZincVersion` to the next version and check the [website's Sync Zinc workflow](https://github.com/zerebos/zincterminal.dev/actions/workflows/sync-zinc.yml). It runs daily, or you can run it by hand and leave the tag blank for the latest stable release.

The workflow opens or updates a PR using the release's `zinc-reference.json`, `config.schema.json`, and files from the tag. It takes the writing guides from `main`. Make any edits to the user guide on a separate branch because the next sync replaces `sync/zinc`. Once the site deploys, check the downloads, changelog, and configuration and keyboard references.

## Testing an installer locally

Follow the [build instructions](development.md#what-you-need), including the C++ tools for publishing. Open a fresh PowerShell session so the test settings only apply to programs you start from there. The installer launches Zinc when it finishes, so set the config path before running it.

```powershell
dotnet tool restore
$feed = Join-Path $env:TEMP 'zinc-test-feed'
$env:ZINC_CONFIG = Join-Path $env:TEMP 'zinc-test\config.toml'
$env:ZINC_UPDATE_URL = $feed
& ./scripts/release/release.ps1 -PackId Zinc.Test -Shortcuts '' -Version 0.1.0-test.1 -Out $feed
```

Run the test installer from `$feed` in the same session. To try an update, run the packaging command again with `0.1.0-test.2` and check for updates in **Settings > About**. The version override applies to the package. About still shows the version from Git.

The [packaging script](../scripts/release/release.ps1) writes files locally. It refuses uncommitted changes to tracked files unless you pass `-AllowDirty` for a test build.

- Use `-Arch arm64` after [building the ARM64 native libraries](development.md#building-for-arm64).
- Use `-From` to fetch a previous package and build a delta. Use `-UpdateSource` to set where the installed app checks for updates. Regular builds default to `ZincRepositoryUrl`. Test packages rely on `ZINC_UPDATE_URL` unless you supply a source.
- To change the `README.txt` included in both downloads, edit [package-readme.txt](../scripts/release/package-readme.txt).

After changing project files, check the publish log for `warning IL` and try the packaged app. Publishing trims unused code, so a call that relies on reflection can fail even when it works in a regular build.
