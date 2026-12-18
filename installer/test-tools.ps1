# What the tests of the installer have in common.
$ErrorActionPreference = 'Stop'
# A runner of your own is somebody's computer too, only the ones hosted by GitHub are thrown away after every run.
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'This changes the programs and drivers of the computer, so it runs only on computers hosted by GitHub.' }
Set-Location "$PSScriptRoot\.."
$setup = "$PWD\artifacts\CrgMonitorSetup.exe"
$folder = "$env:ProgramFiles\CRG Monitor"
$data = "$env:LOCALAPPDATA\CrgMonitor"
$pawnIo = "$env:ProgramFiles\PawnIO\PawnIOLib.dll"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$ours = 'HKLM:\SOFTWARE\Codectra\CRG Monitor'
$failed = $false

function Confirm-That([string] $What, [scriptblock] $Condition, [int] $Seconds = 20) {
    $end = (Get-Date).AddSeconds($Seconds)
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

# Soon after the very first start the strip saves its settings by itself. An earlier change of the file would be lost.
function Wait-FirstSettings {
    Confirm-That 'the strip has saved its first settings' { (Test-Path "$data\settings.ini") -and (Get-Content "$data\settings.ini") -contains 'diskoffered=on' }
}

# The service writes the time into its shared memory once a second.
function Test-Publishing {
    try { $memory = [IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting('Global\CrgMonitorCpuTemp', 'Read') } catch { return $false }
    $view = $memory.CreateViewAccessor(0, 0, 'Read')
    $age = [Environment]::TickCount64 - $view.ReadInt64(16)
    $view.Dispose(); $memory.Dispose()
    return $age -ge 0 -and $age -lt 5000
}
