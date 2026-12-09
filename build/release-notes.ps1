#!/usr/bin/env pwsh
# Release check and notes, for .github/workflows/release.yml (see RELEASING.md).
#
#   pwsh build/release-notes.ps1 -Tag v1.0.0 -Out notes.md
#
# Fails unless the tag is v<version>, where <version> is the <Version> of both tools (opervia-theme and
# opervia-theme-mcp), and CHANGELOG.md has a "## [<version>]" section. Writes that section, without its heading, to -Out.

param(
    [Parameter(Mandatory)] [string] $Tag,
    [Parameter(Mandatory)] [string] $Out
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = Split-Path -Parent $PSScriptRoot

if ($Tag -notmatch '^v(\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?)$') { throw "Tag '$Tag' is not v<major>.<minor>.<patch>." }
$version = $Matches[1]

foreach ($project in 'Opervia.ThemeKit.Cli', 'Opervia.ThemeKit.Mcp') {
    $csproj = Get-Content -Raw (Join-Path $repo "src/$project/$project.csproj")
    if ($csproj -notmatch '<Version>([^<]+)</Version>') { throw "$project.csproj has no <Version>." }
    if ($Matches[1] -ne $version) { throw "Tag $Tag doesn't match $project's <Version> $($Matches[1])." }
}

$lines = Get-Content (Join-Path $repo 'CHANGELOG.md')
$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match "^## \[$([regex]::Escape($version))\]") { $start = $i; break }
}
if ($start -lt 0) { throw "CHANGELOG.md has no '## [$version]' section." }

$end = $lines.Count
for ($i = $start + 1; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^## ' -or $lines[$i] -match '^\[[^\]]+\]: ') { $end = $i; break }
}

$notes = if ($end -gt $start + 1) { ($lines[($start + 1)..($end - 1)] -join "`n").Trim() } else { '' }
if (-not $notes) { throw "CHANGELOG.md's '## [$version]' section is empty." }
[IO.File]::WriteAllText($Out, $notes + "`n")
Write-Host "Release $version`: $(($notes -split "`n").Count) lines of notes from CHANGELOG.md."
