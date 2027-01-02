#Requires -Version 7
# Creates update.txt, by which installed copies recognise a newer version. The author runs it after build.ps1.
# Both files then belong to a release with the tag v and the version, for example v1.1.0. The portable version is not signed, it never updates itself.
param(
    [string] $Setup = "$PSScriptRoot\..\artifacts\CrgMonitorSetup.exe",
    [string] $Version,
    [string] $Key = "$HOME\CRG Monitor update key.pem",
    [string] $Source = "$PSScriptRoot\..\src\CrgMonitor.Core\UpdateKey.cs",
    [securestring] $Password
)
$ErrorActionPreference = 'Stop'
$Setup = Resolve-Path $Setup
if (-not $Version) {
    $info = (Get-Item $Setup).VersionInfo
    $Version = "$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"
}
if (-not $Password) { $Password = Read-Host 'Password for the key' -AsSecureString }

$pair = [Security.Cryptography.ECDsa]::Create()
$pair.ImportFromEncryptedPem((Get-Content $Key -Raw), (ConvertFrom-SecureString $Password -AsPlainText))
$point = $pair.ExportParameters($false).Q
if (-not (Get-Content $Source -Raw).Contains("`"$([Convert]::ToBase64String($point.X + $point.Y))`"")) { throw 'The program has another key, so it would refuse this update.' }

# An installer built before the key was created would refuse every update for ever.
if ((Get-Item $Source).LastWriteTime -gt (Get-Item $Setup).LastWriteTime) { throw 'The key is newer than the installer. Run build.ps1 again.' }

$checksum = (Get-FileHash $Setup -Algorithm SHA256).Hash.ToLowerInvariant()
$signature = $pair.SignData([Text.Encoding]::UTF8.GetBytes("CRG Monitor $Version $checksum"), [Security.Cryptography.HashAlgorithmName]::SHA256)
$file = Join-Path (Split-Path $Setup) 'update.txt'
Set-Content $file "version=$Version`nsha256=$checksum`nsignature=$([Convert]::ToBase64String($signature))"
Write-Host "Signed version $Version. The release v$Version needs these two files and the portable CrgMonitorPortable.zip:`n$Setup`n$file"
