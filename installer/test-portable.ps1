# Unpacks the .zip and runs the portable version, to see that it keeps everything in its own folder.
# It runs after test-install.ps1, which leaves nothing of the installed version behind.
. "$PSScriptRoot\test-tools.ps1"
$portable = "$env:RUNNER_TEMP\Portable version"
$program = "$portable\CrgMonitorPortable.exe"
$shortcut = "$([Environment]::GetFolderPath('Startup'))\CRG Monitor Portable.lnk"

function Get-Portable { @(Get-Process CrgMonitorPortable -ErrorAction SilentlyContinue) }
# A message is the only window that a program without a strip can have.
function Test-Message($Process) { $Process.Refresh(); -not $Process.HasExited -and $Process.MainWindowTitle -eq 'CRG Monitor' }
Add-Type -Name Window -Namespace Native -MemberDefinition '[DllImport("user32")] public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);'
$command = 0x111; $yes = 6; $no = 7
function Get-Question { Get-Portable | Where-Object { Test-Message $_ } | Select-Object -First 1 }
function Send-Answer([int] $Button) { [Native.Window]::PostMessageW((Get-Question).MainWindowHandle, $command, $Button, 0) | Out-Null }
function Get-Reader { @(Get-Process CrgMonitorTemp -ErrorAction SilentlyContinue) }
function Test-Setting([string] $Value) { (Get-Content "$portable\data\settings.ini") -contains "admintemperatures=$Value" }
function Remove-PawnIo {
    if (Test-Path $pawnIo) { Start-Process "$env:ProgramFiles\PawnIO\uninstall.exe" '-uninstall', '-silent' -WorkingDirectory $env:SystemRoot -Wait }
    Confirm-That 'there is no PawnIO' { -not (Test-Path $pawnIo) }
}
# Like a click in the menu, only that the strip has to be started again to notice it.
function Restart-Strip([string] $Temperatures) {
    Start-Process $program '--quit' -Wait
    Confirm-That 'the strip has ended' { (Get-Portable).Count -eq 0 }
    (Get-Content "$portable\data\settings.ini") -replace '^admintemperatures=.*', "admintemperatures=$Temperatures" | Set-Content "$portable\data\settings.ini"
    Start-Process $program
}
function Confirm-NothingElsewhere {
    Confirm-That 'there are no settings in the profile of the user' { -not (Test-Path $data) } -Seconds 0
    Confirm-That 'nothing starts with Windows' { -not (Get-ItemProperty $run).CrgMonitor -and -not (Test-Path $shortcut) } -Seconds 0
}

Write-Host '== First start'
Expand-Archive artifacts\CrgMonitorPortable.zip $portable
Confirm-That 'the .zip holds the program, its license, a readme and a folder' { "$((Get-ChildItem $portable).Name | Sort-Object)" -eq 'CrgMonitorPortable.exe LICENSE.txt README.txt temperatures' } -Seconds 0
Confirm-That 'it is the same program as the installed one' { (Get-FileHash $program).Hash -eq (Get-FileHash artifacts\app\CrgMonitor.exe).Hash } -Seconds 0
Confirm-That 'the folder has what the service has' { $there = (Get-ChildItem "$portable\temperatures").Name; -not (Get-ChildItem artifacts\service -Include *.exe, *.bin -Recurse | Where-Object Name -notin $there) } -Seconds 0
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

Write-Host '== Temperatures that need administrator rights'
Confirm-That 'nothing with such rights runs by itself' { (Get-Reader).Count -eq 0 -and (Test-Setting 'off') } -Seconds 0
Remove-PawnIo # test-install.ps1 leaves it there
Restart-Strip 'on'
Confirm-That 'it asks for the driver' { Get-Question }
Send-Answer $no
Confirm-That 'without the driver it turns itself off' { Test-Setting 'off' }
Confirm-That 'nothing was installed' { -not (Test-Path $pawnIo) -and (Get-Reader).Count -eq 0 } -Seconds 0
Restart-Strip 'on'
Confirm-That 'it asks again' { Get-Question }
Send-Answer $yes
Confirm-That 'the driver is installed' { Test-Path $pawnIo } -Seconds 120
Confirm-That 'the reader publishes' { (Get-Reader).Count -eq 1 -and (Test-Publishing) } -Seconds 60
Confirm-That 'there is still no service' { -not (Get-Service CrgMonitorTemp -ErrorAction SilentlyContinue) } -Seconds 0
Confirm-That 'it stays turned on' { Test-Setting 'on' } -Seconds 0
$reader = (Get-Reader).Id
Restart-Strip 'on'
Confirm-That 'the next strip has a reader of its own and does not ask' { $now = Get-Reader; $now.Count -eq 1 -and $now[0].Id -ne $reader -and (Test-Publishing) -and -not (Get-Question) }
Stop-Process (Get-Portable).Id -Force
Confirm-That 'the reader ends also with a strip that was killed' { (Get-Reader).Count -eq 0 }
Remove-PawnIo
Restart-Strip 'off'
Confirm-That 'the strip is running' { (Get-Portable).Count -eq 1 }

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
