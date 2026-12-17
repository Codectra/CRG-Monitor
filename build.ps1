# Runs the tests, compiles both programs and, if Inno Setup 6 is installed or unpacked in tools\inno-setup, builds the installer.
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
$iscc = Get-Item "tools\inno-setup\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($iscc) { Invoke-Checked $iscc.FullName installer\CrgMonitor.iss } else { Write-Warning 'Inno Setup 6 is not installed, skipping the installer.' }
