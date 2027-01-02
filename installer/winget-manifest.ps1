# Writes the description of a release for winget into artifacts\winget, from the installer that belongs to the release.
# installer\winget-submit.ps1 then sends it to Microsoft. The installer itself stays in the release on GitHub.
param(
    [string] $Setup = "$PSScriptRoot\..\artifacts\CrgMonitorSetup.exe",
    [string] $Target = "$PSScriptRoot\..\artifacts\winget"
)
$ErrorActionPreference = 'Stop'
$id = 'Codectra.CRGMonitor'
$schema = '1.12.0'
$repository = 'https://github.com/Codectra/CRG-Monitor'

$info = (Get-Item $Setup).VersionInfo
$version = "$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"
$checksum = (Get-FileHash $Setup -Algorithm SHA256).Hash
$folder = Join-Path $Target "manifests\c\Codectra\CRGMonitor\$version"
if (Test-Path $Target) { Remove-Item $Target -Recurse }
New-Item $folder -ItemType Directory | Out-Null

function Write-Manifest([string] $Kind, [string] $Suffix, [string] $Body) {
    $header = "# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$Kind.$schema.schema.json`n`nPackageIdentifier: $id`nPackageVersion: $version`n"
    $footer = "ManifestType: $Kind`nManifestVersion: $schema`n"
    # winget wants UTF-8 without a byte order mark and the same line ends everywhere.
    [IO.File]::WriteAllText((Join-Path $folder "$id$Suffix.yaml"), $header + $Body.Trim().Replace("`r`n", "`n") + "`n" + $footer)
}

Write-Manifest 'version' '' 'DefaultLocale: en-US'

# PawnIO comes from its own package in winget, so the installer never downloads it.
Write-Manifest 'installer' '.installer' @"
Platform:
- Windows.Desktop
MinimumOSVersion: 10.0.19044.0
InstallerType: inno
Scope: machine
InstallModes:
- interactive
- silent
- silentWithProgress
InstallerSwitches:
  Custom: /MERGETASKS=!pawnio
UpgradeBehavior: install
ElevationRequirement: elevatesSelf
Dependencies:
  PackageDependencies:
  - PackageIdentifier: namazso.PawnIO
ProductCode: '{6E0B6C0E-6B0B-4B57-9C39-6B8E2F0C51D7}_is1'
Installers:
- Architecture: x64
  InstallerUrl: $repository/releases/download/v$version/CrgMonitorSetup.exe
  InstallerSha256: $checksum
"@

Write-Manifest 'defaultLocale' '.locale.en-US' @"
PackageLocale: en-US
Publisher: Codectra
PublisherUrl: https://github.com/Codectra
PublisherSupportUrl: $repository/issues
Author: Codectra
PackageName: CRG Monitor
PackageUrl: $repository
License: MIT
LicenseUrl: $repository/blob/main/LICENSE
Copyright: Copyright (c) 2026 Codectra
ShortDescription: A small, light monitor of CPU, GPU and RAM load and temperature right on the taskbar.
Description: |-
  CRG Monitor shows the load and temperature of the CPU, GPU and RAM and the temperature of your drive on the taskbar, or in a strip that floats anywhere on a screen.
  You can add motherboard sensors, NVMe drives or single memory modules, and choose from five looks, five graph types and five color sets.
  CPU, memory and motherboard temperatures need the free PawnIO driver, which winget installs with it.
Moniker: crg-monitor
Tags:
- cpu
- gpu
- hardware-monitor
- ram
- system-monitor
- taskbar
- temperature
ReleaseNotesUrl: $repository/releases/tag/v$version
"@

Write-Host "The description of version $version is in $folder"
if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    Write-Warning 'winget is not installed here, so the description was not checked.'
    return
}
# winget knows the descriptions up to its own version. Windows Server, for example on GitHub Actions, keeps the one it came with.
$winget = [version](winget --version).Trim().TrimStart('v')
Write-Host "winget $winget"
if ($winget -lt [version]$schema) {
    Write-Warning "winget $winget is older than the description $schema, so it cannot check it."
    return
}
winget validate --manifest $folder --disable-interactivity
if ($LASTEXITCODE -ne 0) { throw 'winget does not accept the description.' }
