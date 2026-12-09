#!/usr/bin/env pwsh
# Stages every package in a folder on nuget.org, for .github/workflows/release.yml (see RELEASING.md). Staged packages
# are not public: a maintainer promotes the group on nuget.org.
#
#   pwsh build/stage-packages.ps1 -Packages <folder> [-Group Opervia.ThemeKit] [-DryRun]
#
# Needs the .NET 11 SDK (`dotnet package stage push`) and a key that may stage, in the environment variable the command
# reads, NUGET_API_KEY (in release.yml, the short-lived key from NuGet/login). Each .snupkg next to its
# .nupkg is staged with it. A version already on nuget.org is skipped (stage push has no --skip-duplicate), so a library
# whose version didn't change in a release is left as it is. -DryRun lists what would be staged and stages nothing.

param(
    [Parameter(Mandatory)] [string] $Packages,
    [string] $Group = 'Opervia.ThemeKit',
    [string] $Source = 'https://api.nuget.org/v3/index.json',
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not $DryRun -and -not $env:NUGET_API_KEY) { throw 'NUGET_API_KEY is not set.' }

$files = @(Get-ChildItem $Packages -Filter '*.nupkg' | Where-Object Name -NotLike '*.symbols.nupkg' | Sort-Object Name)
if ($files.Count -eq 0) { throw "No .nupkg files in $Packages." }

$staged = 0
foreach ($file in $files) {
    if ($file.Name -notmatch '^(?<id>.+?)\.(?<version>\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?)\.nupkg$') { throw "Can't read the ID and version from $($file.Name)." }
    $id = $Matches.id
    $version = $Matches.version

    # The flat container lists every version nuget.org has for an ID, in lower case; 404 when it has none.
    $published = @()
    try {
        $published = @((Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/$($id.ToLowerInvariant())/index.json").versions)
    }
    catch {
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { $published = @() } else { throw }
    }

    if ($published -contains $version.ToLowerInvariant()) {
        Write-Host "skip  $id $version (already on nuget.org)"
        continue
    }

    if ($DryRun) {
        Write-Host "would stage  $id $version  (group $Group)"
        $staged++
        continue
    }

    Write-Host "stage $id $version  (group $Group)"
    dotnet package stage push $file.FullName --source $Source --group $Group
    if ($LASTEXITCODE -ne 0) { throw "Staging $($file.Name) failed with exit code $LASTEXITCODE." }
    $staged++
}

Write-Host "$staged package(s) $(if ($DryRun) { 'would be staged' } else { 'staged' }) in group $Group."
