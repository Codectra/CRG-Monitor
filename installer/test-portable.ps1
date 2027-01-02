# Unpacks the .zip and runs the portable version, to see that it keeps everything in its own folder.
# It runs after test-install.ps1, which leaves nothing of the installed version behind.
. "$PSScriptRoot\test-tools.ps1"
$portable = "$env:RUNNER_TEMP\Portable version"
$program = "$portable\CrgMonitorPortable.exe"
$shortcut = "$([Environment]::GetFolderPath('Startup'))\CRG Monitor Portable.lnk"

function Get-Portable { @(Get-Process CrgMonitorPortable -ErrorAction SilentlyContinue) }
# A message is the only window that a program without a strip can have.
function Test-Message($Process) { $Process.Refresh(); -not $Process.HasExited -and $Process.MainWindowTitle -eq 'CRG Monitor' }
function Confirm-NothingElsewhere {
    Confirm-That 'there are no settings in the profile of the user' { -not (Test-Path $data) } -Seconds 0
    Confirm-That 'nothing starts with Windows' { -not (Get-ItemProperty $run).CrgMonitor -and -not (Test-Path $shortcut) } -Seconds 0
}

Write-Host '== First start'
Expand-Archive artifacts\CrgMonitorPortable.zip $portable
Confirm-That 'the .zip holds the program, its license and a readme' { "$((Get-ChildItem $portable -Recurse).Name | Sort-Object)" -eq 'CrgMonitorPortable.exe LICENSE.txt README.txt' } -Seconds 0
Confirm-That 'it is the same program as the installed one' { (Get-FileHash $program).Hash -eq (Get-FileHash artifacts\app\CrgMonitor.exe).Hash } -Seconds 0
Start-Process $program
Confirm-That 'the settings are next to the program' { (Test-Path "$portable\data\settings.ini") -and (Get-Content "$portable\data\settings.ini") -contains 'diskoffered=on' }
Confirm-That 'the strip is running' { (Get-Portable).Count -eq 1 }
Confirm-NothingElsewhere

Write-Host '== Second start'
$first = (Get-Portable).Id
$second = Start-Process $program -PassThru
Confirm-That 'it says that a strip is already there' { Test-Message $second }
$second.CloseMainWindow() | Out-Null
Confirm-That 'only the first strip is left' { $now = Get-Portable; $now.Count -eq 1 -and $now[0].Id -eq $first }

Write-Host '== Question for a new version'
Confirm-That 'the program can ask GitHub' { (Start-Process $program '--find-update' -PassThru -Wait).ExitCode -eq 0 }
Confirm-That 'the answer is next to the program' { Test-Path "$portable\data\update.txt" } -Seconds 0

Write-Host '== End'
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$link.TargetPath = $program
$link.Save()
Start-Process $program '--uninstall' -Wait
Confirm-That 'the strip has ended' { (Get-Portable).Count -eq 0 }
Confirm-NothingElsewhere
Confirm-That 'there is no error in the log' { -not (Test-Path "$portable\data\error.log") } -Seconds 0
if (Test-Path "$portable\data\error.log") { Get-Content "$portable\data\error.log" }

Write-Host '== Folder that is read-only'
Remove-Item "$portable\data" -Recurse
icacls $portable /deny "${env:USERNAME}:(OI)(CI)(WD,AD)" | Out-Null
if ($LASTEXITCODE) { throw 'The folder cannot be made read-only.' }
$strip = Start-Process $program -PassThru
Confirm-That 'it says that the settings will not be kept' { Test-Message $strip }
$strip.CloseMainWindow() | Out-Null
Start-Sleep 5
Confirm-That 'the strip runs anyway' { -not $strip.HasExited } -Seconds 0
Confirm-That 'nothing was written' { -not (Test-Path "$portable\data") } -Seconds 0
Confirm-NothingElsewhere
Start-Process $program '--quit' -Wait
Confirm-That 'the strip has ended' { (Get-Portable).Count -eq 0 }

if ($failed) { throw 'The portable version does not work as it should.' }
exit 0
