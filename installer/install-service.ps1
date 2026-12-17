# Installs the temperature service from artifacts\service without the installer, for development.
# It first checks that the CPU temperature can be read and changes something only after that.
$ErrorActionPreference = 'Stop'
$name = 'CrgMonitorTemp'
$source = Join-Path $PSScriptRoot '..\artifacts\service'
$target = Join-Path $env:ProgramFiles 'CRG Monitor'

$user = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Run this script as administrator. Nothing was changed.' -ForegroundColor Red
    return
}

Write-Host 'Reading the temperatures:'
& (Join-Path $source 'CrgMonitorTemp.exe') --once
if ($LASTEXITCODE -ne 0) {
    Write-Host 'The CPU temperature cannot be read. Nothing was changed.' -ForegroundColor Red
    return
}

if (Get-Service $name -ErrorAction SilentlyContinue) {
    Stop-Service $name
    sc.exe delete $name | Out-Null
    Start-Sleep 2
}
New-Item -ItemType Directory -Force $target | Out-Null
'CrgMonitorTemp.exe', 'AMDFamily17.bin', 'SmbusPIIX4.bin', 'LpcIO.bin' | ForEach-Object { Copy-Item (Join-Path $source $_) $target -Force }
$command = '"{0}"' -f (Join-Path $target 'CrgMonitorTemp.exe')
New-Service -Name $name -BinaryPathName $command -DisplayName 'CRG Monitor temperatures' -StartupType Automatic | Out-Null
sc.exe failure $name reset= 86400 actions= restart/5000/restart/30000/restart/60000 | Out-Null
sc.exe failureflag $name 1 | Out-Null
Start-Service $name
Start-Sleep 2

$state = (Get-Service $name).Status
if ($state -eq 'Running') {
    Write-Host 'Done, the service is running.' -ForegroundColor Green
} else {
    Write-Host "The service did not start, state: $state" -ForegroundColor Red
}
