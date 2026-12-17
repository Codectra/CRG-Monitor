# Runs the tests, compiles both programs and, if Inno Setup 6 is installed or unpacked in tools\inno-setup, builds the installer.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location $PSScriptRoot
dotnet test tests/CrgMonitor.Tests
dotnet publish src/CrgMonitor -c Release -o artifacts/app
dotnet publish src/CrgMonitor.TempService -c Release -o artifacts/service
$iscc = Get-Item "tools\inno-setup\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($iscc) { & $iscc.FullName installer\CrgMonitor.iss } else { Write-Warning 'Inno Setup 6 is not installed, skipping the installer.' }
