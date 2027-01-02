# Lets an installed and a portable copy update themselves from a pretend server, with a key made only for this. It changes the source code, so it has to run last.
. "$PSScriptRoot\test-tools.ps1"
$new = '99.0.0'
$web = "$env:RUNNER_TEMP\web"
$key = "$env:RUNNER_TEMP\update-test.pem"
$password = ConvertTo-SecureString 'only for a test' -AsPlainText -Force

function Edit-File([string] $Path, [string] $Pattern, [string] $Value) {
    $text = Get-Content $Path -Raw
    if ($text -notmatch $Pattern) { throw "$Path does not contain $Pattern." }
    Set-Content $Path ($text -replace $Pattern, $Value) -NoNewline
}
function Get-InstalledVersion { (Get-Item "$folder\CrgMonitor.exe").VersionInfo.FileVersion }

Edit-File src\CrgMonitor.Core\UpdateKey.cs 'Public = "[^"]*"' 'Public = ""'
.\installer\new-update-key.ps1 -Key $key -Password $password
Edit-File src\CrgMonitor\Update.cs 'https://github\.com/Codectra/CRG-Monitor/releases/' 'http://127.0.0.1:8765/releases/'
$old = ([xml](Get-Content Directory.Build.props)).SelectSingleNode('//Version').InnerText

Write-Host "== Building $new and $old"
Edit-File Directory.Build.props '<Version>[^<]*' "<Version>$new"
.\build.ps1 -SkipTests | Out-Null
.\installer\sign-update.ps1 -Key $key -Password $password
New-Item "$web\releases\latest\download", "$web\releases\download\v$new" -ItemType Directory | Out-Null
Move-Item artifacts\update.txt "$web\releases\latest\download"
Move-Item $setup, artifacts\CrgMonitorPortable.zip "$web\releases\download\v$new"
Edit-File Directory.Build.props '<Version>[^<]*' "<Version>$old"
.\build.ps1 -SkipTests | Out-Null

Write-Host "== Installing $old"
Start-Setup $setup '/LANG=sk', '/TASKS='
Confirm-That 'the old version runs' { (Get-Process CrgMonitor -ErrorAction SilentlyContinue) -and (Get-InstalledVersion) -like "$old*" }
$before = (Get-Process CrgMonitor).Id
Wait-FirstSettings
# Somebody who did not install it, has their own settings, does not want it to start with Windows and has no PawnIO.
(Get-Content "$data\settings.ini") -replace '^language=.*', 'language=zh' -notmatch '^firstrundone' | Set-Content "$data\settings.ini"
Remove-ItemProperty $run CrgMonitor
if (Test-Path $pawnIo) { Rename-Item $pawnIo 'hidden.dll' }

Write-Host "== Updating to $new"
$server = Start-Process python '-m', 'http.server', '8765', '--bind', '127.0.0.1', '--directory', "`"$web`"" -PassThru -RedirectStandardError artifacts\server.log
Confirm-That 'the server answers' { try { (Invoke-WebRequest http://127.0.0.1:8765/ -TimeoutSec 2).StatusCode -eq 200 } catch { $false } }
Start-Process "$folder\CrgMonitor.exe" '--update'
Confirm-That 'the new version is installed' { (Test-Path "$folder\CrgMonitor.exe") -and (Get-InstalledVersion) -like "$new*" } -Seconds 120
Confirm-That 'the new strip is running, and nothing else' { $now = @(Get-Process CrgMonitor -ErrorAction SilentlyContinue); $now.Count -eq 1 -and $now[0].Id -ne $before } -Seconds 60
Confirm-That 'the service publishes' { Test-Publishing }
Confirm-That 'the setup has ended' { -not (Get-Process CrgMonitorSetup* -ErrorAction SilentlyContinue) } -Seconds 60
Confirm-That 'the language was kept' { (Get-Content "$data\settings.ini") -contains 'language=zh' }
Confirm-That 'it still does not start with Windows' { -not (Get-ItemProperty $run).CrgMonitor }
Confirm-That 'PawnIO was not added' { -not (Test-Path $pawnIo) }
Confirm-That 'the next check removes the installer' { (Start-Process "$folder\CrgMonitor.exe" '--find-update' -PassThru -Wait).ExitCode -eq 0 -and -not (Test-Path "$data\update") }
Confirm-That 'there is no error in the log' { -not (Test-Path "$data\error.log") }
if (Test-Path "$data\error.log") { Get-Content "$data\error.log" }

Write-Host "== Updating the portable version to $new"
Start-Process "$folder\CrgMonitor.exe" '--quit' -Wait
Confirm-That 'the installed strip has ended' { -not (Get-Process CrgMonitor -ErrorAction SilentlyContinue) }
$portable = "$env:RUNNER_TEMP\Portable update"
$program = "$portable\CrgMonitorPortable.exe"
Expand-Archive artifacts\CrgMonitorPortable.zip $portable
Start-Process $program
Confirm-That 'the strip has saved its first settings' { (Test-Path "$portable\data\settings.ini") -and (Get-Content "$portable\data\settings.ini") -contains 'diskoffered=on' }
Confirm-That 'the old version runs' { (Get-Item $program).VersionInfo.FileVersion -like "$old*" } -Seconds 0
(Get-Content "$portable\data\settings.ini") -replace '^style=.*', 'style=columns' | Set-Content "$portable\data\settings.ini"
$before = (Get-Process CrgMonitorPortable).Id
Start-Process $program '--update'
Confirm-That 'the program was replaced' { (Test-Path $program) -and (Get-Item $program).VersionInfo.FileVersion -like "$new*" } -Seconds 60
Confirm-That 'the program for the temperatures too' { (Get-Item "$portable\temperatures\CrgMonitorTemp.exe").VersionInfo.FileVersion -like "$new*" }
Confirm-That 'the new strip is running, and nothing else' { $now = @(Get-Process CrgMonitor* -ErrorAction SilentlyContinue | Where-Object Name -ne CrgMonitorTemp); $now.Count -eq 1 -and $now[0].Id -ne $before -and $now[0].Path -eq $program } -Seconds 60
Confirm-That 'the settings were kept' { (Get-Content "$portable\data\settings.ini") -contains 'style=columns' }
Confirm-That 'the next check removes the old program' { (Start-Process $program '--find-update' -PassThru -Wait).ExitCode -eq 0 -and -not (Test-Path "$portable\data\update") }
Confirm-That 'there is no error in the log' { -not (Test-Path "$portable\data\error.log") }
if (Test-Path "$portable\data\error.log") { Get-Content "$portable\data\error.log" }
Stop-Process $server
Get-Content artifacts\server.log

if ($failed) { throw 'The update does not work as it should.' }
exit 0
