# Runs the tests, compiles both programs, packs the portable version and, if Inno Setup 6 is installed or unpacked in tools\inno-setup, builds the installer.
param([switch] $SkipTests)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path artifacts) { Remove-Item artifacts -Recurse } # so that nothing old gets into the installer

# Windows PowerShell does not stop when a program fails.
function Invoke-Checked([string] $Program, [string[]] $Arguments) {
    & $Program $Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program $Arguments failed with code $LASTEXITCODE." }
}

if ((Get-Content src\CrgMonitor.Core\UpdateKey.cs -Raw) -match 'Public = "";') { Write-Warning 'There is no key for updates yet. A copy built now can never be updated by itself, see installer\new-update-key.ps1.' }
if (-not $SkipTests) { Invoke-Checked dotnet test, tests/CrgMonitor.Tests }
Invoke-Checked dotnet publish, src/CrgMonitor, -c, Release, -o, artifacts/app
Invoke-Checked dotnet publish, src/CrgMonitor.TempService, -c, Release, -o, artifacts/service

# The portable version has the same programs. The name of the first one tells it to keep its data next to itself and to start the other one without a service.
$portable = (New-Item artifacts\portable -ItemType Directory).FullName
$reader = (New-Item "$portable\temperatures" -ItemType Directory).FullName
Copy-Item artifacts\app\CrgMonitor.exe "$portable\CrgMonitorPortable.exe"
Copy-Item LICENSE "$portable\LICENSE.txt"
Copy-Item installer\portable-readme.txt "$portable\README.txt"
Copy-Item artifacts\service\CrgMonitorTemp.exe, artifacts\service\*.bin $reader
Copy-Item third_party\pawnio\README.md "$reader\PawnIO-modules.txt"
Copy-Item third_party\pawnio\COPYING.LGPL-2.1.txt "$reader\PawnIO-modules-LICENSE.txt"
Compress-Archive "$portable\*" artifacts\CrgMonitorPortable.zip

$iscc = Get-Item "tools\inno-setup\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($iscc) { Invoke-Checked $iscc.FullName installer\CrgMonitor.iss } else { Write-Warning 'Inno Setup 6 is not installed, skipping the installer.' }
