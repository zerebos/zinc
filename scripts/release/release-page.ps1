<#
.SYNOPSIS
  Sets up a release's GitHub page for people looking for a download: a download section above the notes, and a
  label on every file.

.DESCRIPTION
  The release workflow runs this on the draft, after every file is uploaded and before the draft is published.

  The notes become a download section, with links to the two installers and the two portable zips, followed by
  -Notes (the changelog's entry) under "What's new". Every file gets a label, which GitHub shows in place of its
  name, so the files for the updater, the website, and editors say what they're for. Download links and Velopack use
  the file names, which don't change.

  A file the download section links to that isn't on the release stops the script, so the workflow stops before it
  publishes.

.EXAMPLE
  pwsh scripts/release/release-page.ps1 -Repo zerebos/zinc -Tag v0.1.0 -Notes dist/notes.md
#>
param(
    # The repository as owner/name.
    [Parameter(Mandatory)] [string]$Repo,
    [Parameter(Mandatory)] [string]$Tag,
    # The changelog's entry for the release, as release-notes.cs writes it.
    [Parameter(Mandatory)] [string]$Notes,
    # The Velopack pack id, which starts every package's file name (tests use Zinc.Test).
    [string]$PackId = 'Zinc'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$assets = @((gh release view $Tag -R $Repo --json assets | ConvertFrom-Json).assets)
$names = @($assets.name)

# ---- the download section ----
$rows = @(
    @{ Machine = 'x64 (most PCs)'; Setup = "$PackId-win-Setup.exe"; Portable = "$PackId-win-Portable.zip" }
    @{ Machine = 'ARM64 (Windows on Arm)'; Setup = "$PackId-win-arm64-Setup.exe"; Portable = "$PackId-win-arm64-Portable.zip" }
)
$missing = $rows | ForEach-Object { $_.Setup, $_.Portable } | Where-Object { $names -notcontains $_ }
if ($missing) { throw "$Tag has no $($missing -join ' or '), which the download section links to." }

function Link([string]$Name) { "[$Name](https://github.com/$Repo/releases/download/$Tag/$Name)" }

$page = @(
    '## Download'
    ''
    '| Your PC | Installer (automatic updates) | Portable zip (manual updates) |'
    '|:--|:--|:--|'
    $rows | ForEach-Object { "| $($_.Machine) | $(Link $_.Setup) | $(Link $_.Portable) |" }
    ''
    '## What''s new'
    ''
    (Get-Content $Notes -Raw).Trim()
) -join "`n"

$pageFile = Join-Path (Split-Path -Parent (Resolve-Path $Notes)) 'release-page.md'
Set-Content -Encoding utf8NoBOM $pageFile $page
gh release edit $Tag -R $Repo --notes-file $pageFile | Out-Null

# ---- the labels ----
function LabelFor([string]$Name) {
    $arch = if ($Name -like '*win-arm64*') { 'ARM64' } else { 'x64' }
    switch -Wildcard ($Name) {
        "$PackId-win*-Setup.exe" { return "Installer ($arch)" }
        "$PackId-win*-Portable.zip" { return "Portable zip ($arch)" }
        '*-full.nupkg' { return "Full update package ($arch)" }
        '*-delta.nupkg' { return "Delta update package ($arch)" }
        'releases.*.json' { return "Update feed ($arch)" }
        'RELEASES' { return 'Legacy update feed (x64)' }
        'zinc-reference.json' { return 'Website reference (settings, actions, and keys)' }
        'config.schema.json' { return 'Editor schema for config.toml' }
    }
    $null
}

foreach ($asset in $assets) {
    $label = LabelFor $asset.name
    if (-not $label) { Write-Warning "$($asset.name) has no label, so the release page shows its file name."; continue }
    if ($asset.label -ne $label) { gh api -X PATCH $asset.apiUrl -f "label=$label" --silent }
}
