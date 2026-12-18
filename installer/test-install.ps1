# Installs, reinstalls and removes the real program, including the PawnIO driver. Made for the clean computers of GitHub Actions.
. "$PSScriptRoot\test-tools.ps1"

function Confirm-Works {
    Confirm-That 'the service is running' { (Get-Service CrgMonitorTemp -ErrorAction SilentlyContinue).Status -eq 'Running' }
    Confirm-That 'the service publishes' { Test-Publishing }
    Confirm-That 'the strip is running' { @(Get-Process CrgMonitor -ErrorAction SilentlyContinue).Count -eq 1 }
    Confirm-That 'the strip starts with Windows' { (Get-ItemProperty $run).CrgMonitor -eq "`"$folder\CrgMonitor.exe`"" }
    Confirm-That 'the language of the installer was used' { (Test-Path "$data\settings.ini") -and (Get-Content "$data\settings.ini") -contains 'language=sk' }
}

Write-Host '== First installation'
Start-Setup $setup '/LANG=sk', '/TASKS=pawnio', '/LOG=artifacts\install.log', '/DIR=C:\Elsewhere'
Confirm-Works
Confirm-That 'the service cannot be put into another folder' { -not (Test-Path C:\Elsewhere) -and (Get-CimInstance Win32_Service -Filter "Name='CrgMonitorTemp'").PathName -eq "`"$folder\CrgMonitorTemp.exe`"" }
Confirm-That 'PawnIO is installed' { Test-Path $pawnIo }
Confirm-That 'the installer remembers that PawnIO came with it' { (Get-ItemProperty $ours -ErrorAction SilentlyContinue).PawnIO -eq 'installed' }
& "$folder\CrgMonitorTemp.exe" --once

Write-Host '== Installation over a running program'
$before = (Get-Process CrgMonitor).Id
Wait-FirstSettings
(Get-Content "$data\settings.ini") -replace '^style=.*', 'style=columns' | Set-Content "$data\settings.ini"
Start-Setup $setup '/LANG=en', '/LOG=artifacts\reinstall.log'
Confirm-Works
Confirm-That 'the strip was started again' { (Get-Process CrgMonitor).Id -ne $before }
Confirm-That 'the settings were kept' { (Get-Content "$data\settings.ini") -contains 'style=columns' }
Confirm-That 'an update still knows where PawnIO came from' { (Get-ItemProperty $ours -ErrorAction SilentlyContinue).PawnIO -eq 'installed' }

Write-Host '== Installation that fails'
$before = (Get-Process CrgMonitor).Id
$locked = [IO.File]::Open("$folder\PawnIO-modules.txt", 'Open', 'Read', 'None')
$process = Start-Process $setup '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/LOG=artifacts\failed.log' -PassThru
if (-not $process.WaitForExit(180000)) { $process.Kill($true); throw 'The setup did not finish.' }
$locked.Dispose()
Confirm-That 'the setup reported a failure' { $process.ExitCode -ne 0 }
Confirm-That 'the strip was started again' { $now = @(Get-Process CrgMonitor -ErrorAction SilentlyContinue); $now.Count -eq 1 -and $now[0].Id -ne $before }
Confirm-Works

Write-Host '== Question for a new version'
Confirm-That 'the program can ask GitHub' { (Start-Process "$folder\CrgMonitor.exe" '--find-update' -PassThru -Wait).ExitCode -eq 0 }

Write-Host '== Half a minute of work'
Start-Sleep 30
$programs = Get-Process CrgMonitor, CrgMonitorTemp
$programs | Format-Table Name, HandleCount, @{ Name = 'Private MB'; Expression = { [math]::Round($_.PrivateMemorySize64 / 1MB, 1) } }, @{ Name = 'CPU s'; Expression = { [math]::Round($_.TotalProcessorTime.TotalSeconds, 2) } } | Out-Host
Confirm-That 'both programs still work' { $programs.Count -eq 2 -and -not ($programs | Where-Object HasExited) -and (Test-Publishing) }
Confirm-That 'both programs stay under 20 MB together' { ($programs | Measure-Object PrivateMemorySize64 -Sum).Sum -lt 20MB }
Confirm-That 'there is no error in the log' { -not (Test-Path "$data\error.log") }
if (Test-Path "$data\error.log") { Get-Content "$data\error.log" }

Write-Host '== Removal together with PawnIO'
Start-Setup "$folder\unins000.exe" '/REMOVEPAWNIO', "/LOG=$PWD\artifacts\uninstall.log"
Confirm-That 'the strip has ended' { -not (Get-Process CrgMonitor -ErrorAction SilentlyContinue) }
Confirm-That 'the service is gone' { -not (Get-Service CrgMonitorTemp -ErrorAction SilentlyContinue) }
Confirm-That 'the files are gone' { -not (Test-Path $folder) }
Confirm-That 'the settings are gone' { -not (Test-Path $data) }
Confirm-That 'nothing starts with Windows' { -not (Get-ItemProperty $run).CrgMonitor }
Confirm-That 'PawnIO is removed when asked' { -not (Test-Path $pawnIo) }
Get-Content artifacts\uninstall.log | Select-String 'PawnIO uninstall' | Out-Host
if (Test-Path $pawnIo) {
    Get-Content artifacts\uninstall.log | Select-String 'PawnIO|rror|Parameter|Command line' | Out-Host
    Get-ChildItem (Split-Path $pawnIo) | Out-Host
    sc.exe query PawnIO | Out-Host
    Get-Process | Where-Object { try { $_.Modules.FileName -match 'PawnIO' } catch { $false } } | Format-Table Id, Name | Out-Host
    $direct = Start-Process "$env:ProgramFiles\PawnIO\uninstall.exe" '-uninstall', '-silent' -PassThru -Wait
    Write-Host "PawnIO uninstall.exe run directly ended with code $($direct.ExitCode), PawnIO is still there: $(Test-Path $pawnIo)"
}
Confirm-That 'nothing is left in the registry' { -not (Test-Path HKLM:\SOFTWARE\Codectra) }

Write-Host '== Removal without a question'
Start-Setup $setup '/TASKS=pawnio', '/LOG=artifacts\again.log'
Confirm-That 'PawnIO is installed again' { (Test-Path $pawnIo) -and (Get-ItemProperty $ours -ErrorAction SilentlyContinue).PawnIO -eq 'installed' }
Start-Setup "$folder\unins000.exe" "/LOG=$PWD\artifacts\uninstall-again.log"
Confirm-That 'the files are gone' { -not (Test-Path $folder) }
Confirm-That 'PawnIO stays for other programs' { Test-Path $pawnIo }
Confirm-That 'nothing is left in the registry' { -not (Test-Path HKLM:\SOFTWARE\Codectra) }

if ($failed) {
    Get-Content artifacts\install.log | Select-String 'PawnIO|sc\.exe|net\.exe|taskkill|rror' | Select-Object -First 60
    throw 'The installer does not work as it should.'
}
exit 0 # not the code of the last program, for example of --once on a computer without sensors
