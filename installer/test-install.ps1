# Installs, reinstalls and removes the real program, including the PawnIO driver. Made for the clean computers of GitHub Actions.
$ErrorActionPreference = 'Stop'
# A runner of your own is somebody's computer too, only the ones hosted by GitHub are thrown away after every run.
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'This changes the programs and drivers of the computer, so it runs only on computers hosted by GitHub.' }
Set-Location "$PSScriptRoot\.."
$setup = "$PWD\artifacts\CrgMonitorSetup.exe"
$folder = "$env:ProgramFiles\CRG Monitor"
$data = "$env:LOCALAPPDATA\CrgMonitor"
$pawnIo = "$env:ProgramFiles\PawnIO\PawnIOLib.dll"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Confirm-That([string] $What, [scriptblock] $Condition) {
    $end = (Get-Date).AddSeconds(20)
    while (-not (& $Condition)) {
        if ((Get-Date) -gt $end) { Write-Host "FAILED: $What"; $script:failed = $true; return }
        Start-Sleep -Milliseconds 200
    }
    Write-Host "ok: $What"
}

function Start-Setup([string] $Program, [string[]] $Arguments) {
    $process = Start-Process $Program -ArgumentList ($Arguments + '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -PassThru
    if (-not $process.WaitForExit(180000)) { $process.Kill($true); throw "$Program did not finish." }
    Write-Host "$(Split-Path $Program -Leaf) ended with code $($process.ExitCode)."
    if ($process.ExitCode -ne 0) { $script:failed = $true }
}

# The service writes the time into its shared memory once a second.
function Test-Publishing {
    try { $memory = [IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting('Global\CrgMonitorCpuTemp', 'Read') } catch { return $false }
    $view = $memory.CreateViewAccessor(0, 0, 'Read')
    $age = [Environment]::TickCount64 - $view.ReadInt64(16)
    $view.Dispose(); $memory.Dispose()
    return $age -ge 0 -and $age -lt 5000
}

function Confirm-Works {
    Confirm-That 'the service is running' { (Get-Service CrgMonitorTemp -ErrorAction SilentlyContinue).Status -eq 'Running' }
    Confirm-That 'the service publishes' { Test-Publishing }
    Confirm-That 'the strip is running' { @(Get-Process CrgMonitor -ErrorAction SilentlyContinue).Count -eq 1 }
    Confirm-That 'the strip starts with Windows' { (Get-ItemProperty $run).CrgMonitor -eq "`"$folder\CrgMonitor.exe`"" }
    Confirm-That 'the language of the installer was used' { (Test-Path "$data\settings.ini") -and (Get-Content "$data\settings.ini") -contains 'language=sk' }
}

Write-Host '== First installation'
Start-Setup $setup '/LANG=sk', '/TASKS=pawnio', '/LOG=artifacts\install.log'
Confirm-Works
Confirm-That 'PawnIO is installed' { Test-Path $pawnIo }
& "$folder\CrgMonitorTemp.exe" --once

Write-Host '== Installation over a running program'
$before = (Get-Process CrgMonitor).Id
(Get-Content "$data\settings.ini") -replace '^style=.*', 'style=columns' | Set-Content "$data\settings.ini"
Start-Setup $setup '/LANG=en', '/LOG=artifacts\reinstall.log'
Confirm-Works
Confirm-That 'the strip was started again' { (Get-Process CrgMonitor).Id -ne $before }
Confirm-That 'the settings were kept' { (Get-Content "$data\settings.ini") -contains 'style=columns' }

Write-Host '== Half a minute of work'
Start-Sleep 30
$programs = Get-Process CrgMonitor, CrgMonitorTemp
$programs | Format-Table Name, HandleCount, @{ Name = 'Private MB'; Expression = { [math]::Round($_.PrivateMemorySize64 / 1MB, 1) } }, @{ Name = 'CPU s'; Expression = { [math]::Round($_.TotalProcessorTime.TotalSeconds, 2) } } | Out-Host
Confirm-That 'both programs still work' { $programs.Count -eq 2 -and -not ($programs | Where-Object HasExited) -and (Test-Publishing) }
Confirm-That 'both programs stay under 20 MB together' { ($programs | Measure-Object PrivateMemorySize64 -Sum).Sum -lt 20MB }
Confirm-That 'there is no error in the log' { -not (Test-Path "$data\error.log") }
if (Test-Path "$data\error.log") { Get-Content "$data\error.log" }

Write-Host '== Removal'
Start-Setup "$folder\unins000.exe" @()
Confirm-That 'the strip has ended' { -not (Get-Process CrgMonitor -ErrorAction SilentlyContinue) }
Confirm-That 'the service is gone' { -not (Get-Service CrgMonitorTemp -ErrorAction SilentlyContinue) }
Confirm-That 'the files are gone' { -not (Test-Path $folder) }
Confirm-That 'the settings are gone' { -not (Test-Path $data) }
Confirm-That 'nothing starts with Windows' { -not (Get-ItemProperty $run).CrgMonitor }
Confirm-That 'PawnIO stays for other programs' { Test-Path $pawnIo }

if ($failed) {
    Get-Content artifacts\install.log | Select-String 'PawnIO|sc\.exe|net\.exe|taskkill|rror' | Select-Object -First 60
    throw 'The installer does not work as it should.'
}
exit 0 # not the code of the last program, for example of --once on a computer without sensors
