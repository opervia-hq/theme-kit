#!/usr/bin/env pwsh
# Package smoke test: pack the four packages, install opervia-theme and opervia-theme-mcp from them, and use both as
# a newcomer would. Runs in CI on Linux and Windows; needs PowerShell 7 and the .NET 10 SDK.
#
#   pwsh build/smoke-test.ps1 [-Work <folder>]
#
# The tools are installed into <work>/tools from <work>/packages only, so nothing global changes and no package can
# come from nuget.org instead of this build.

param(
    [string] $Work = (Join-Path ([IO.Path]::GetTempPath()) 'opervia-theme-smoke')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = Split-Path -Parent $PSScriptRoot
$packages = Join-Path $Work 'packages'
$tools = Join-Path $Work 'tools'
$theme = Join-Path $Work 'my-theme'

function Invoke-Native([string] $what, [scriptblock] $command) {
    Write-Host "==> $what"
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed with exit code $LASTEXITCODE." }
}

if (Test-Path $Work) { Remove-Item -Recurse -Force $Work }
New-Item -ItemType Directory -Force $packages, $tools | Out-Null

Invoke-Native 'dotnet pack' { dotnet pack (Join-Path $repo 'Opervia.ThemeKit.slnx') -c Release -o $packages --nologo }
$expected = 'Opervia.ThemeKit.Cli', 'Opervia.ThemeKit.Mcp', 'Opervia.ThemeKit.Format', 'Opervia.ThemeKit.Rendering'
foreach ($id in $expected) {
    if (-not (Get-ChildItem $packages -Filter "$id.*.nupkg" | Where-Object Name -NotLike '*.symbols.nupkg')) { throw "dotnet pack wrote no $id package." }
}

# A NuGet config with this build's packages as the only source.
$config = Join-Path $Work 'nuget.config'
Set-Content -Path $config -Encoding utf8 -Value @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$packages" />
  </packageSources>
</configuration>
"@

Invoke-Native 'install opervia-theme' { dotnet tool install Opervia.ThemeKit.Cli --tool-path $tools --configfile $config }
Invoke-Native 'install opervia-theme-mcp' { dotnet tool install Opervia.ThemeKit.Mcp --tool-path $tools --configfile $config }

$suffix = if ($IsWindows) { '.exe' } else { '' }
$cli = Join-Path $tools "opervia-theme$suffix"
$mcp = Join-Path $tools "opervia-theme-mcp$suffix"

Invoke-Native 'opervia-theme init' { & $cli init $theme }
Invoke-Native 'opervia-theme validate' { & $cli validate $theme }
Invoke-Native 'opervia-theme package' { & $cli package $theme --out $Work }
$package = @(Get-ChildItem $Work -Filter '*.optheme')
if ($package.Count -ne 1) { throw "Expected one .optheme in $Work, found $($package.Count)." }
Invoke-Native 'opervia-theme validate <package>' { & $cli validate $package[0].FullName }

# The MCP server: initialize, then call validate_theme once. Messages are JSON, one per line, on stdin and stdout.
Write-Host '==> opervia-theme-mcp: validate_theme'
$start = [Diagnostics.ProcessStartInfo]::new($mcp)
$start.ArgumentList.Add($theme)
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.UseShellExecute = $false
$server = [Diagnostics.Process]::Start($start)
$stderr = $server.StandardError.ReadToEndAsync()

function Send-Message([hashtable] $message) {
    $server.StandardInput.WriteLine(($message | ConvertTo-Json -Depth 10 -Compress))
    $server.StandardInput.Flush()
}

function Receive-Response([int] $id) {
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    while ([DateTime]::UtcNow -lt $deadline) {
        $read = $server.StandardOutput.ReadLineAsync()
        if (-not $read.Wait([TimeSpan]::FromSeconds(60))) { break }
        if ($null -eq $read.Result) { throw "opervia-theme-mcp closed its output. Standard error:`n$($stderr.Result)" }
        $message = $read.Result | ConvertFrom-Json
        if ($message.PSObject.Properties['id'] -and $message.id -eq $id) {
            if ($message.PSObject.Properties['error']) { throw "Request $id failed: $($message.error | ConvertTo-Json -Depth 10 -Compress)" }
            return $message.result
        }
    }
    throw "No response to request $id from opervia-theme-mcp within 60 seconds."
}

try {
    Send-Message @{ jsonrpc = '2.0'; id = 1; method = 'initialize'; params = @{
        protocolVersion = '2025-11-25'; capabilities = @{}; clientInfo = @{ name = 'smoke-test'; version = '1.0.0' } } }
    $init = Receive-Response 1
    Write-Host "    server: $($init.serverInfo.name) $($init.serverInfo.version), protocol $($init.protocolVersion)"
    Send-Message @{ jsonrpc = '2.0'; method = 'notifications/initialized' }

    Send-Message @{ jsonrpc = '2.0'; id = 2; method = 'tools/call'; params = @{ name = 'validate_theme'; arguments = @{} } }
    $result = Receive-Response 2
    if ($result.PSObject.Properties['isError'] -and $result.isError) { throw "validate_theme reported an error: $($result | ConvertTo-Json -Depth 10 -Compress)" }
    $valid = $result.structuredContent.valid
    Write-Host "    validate_theme: valid=$valid, errors=$($result.structuredContent.errors), warnings=$($result.structuredContent.warnings)"
    if ($valid -ne $true) { throw 'validate_theme says the starter theme is not valid.' }
}
finally {
    $server.StandardInput.Close()
    if (-not $server.WaitForExit(10000)) { $server.Kill($true) }
}

Write-Host 'Smoke test passed.'
