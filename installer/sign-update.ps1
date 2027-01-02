#Requires -Version 7
# Creates update.txt, by which installed copies recognise a newer version. The author runs it after build.ps1.
# The files it names then belong to a release with the tag v and the version, for example v1.1.0.
param(
    [string] $Setup = "$PSScriptRoot\..\artifacts\CrgMonitorSetup.exe",
    [string] $Portable = "$PSScriptRoot\..\artifacts\CrgMonitorPortable.zip",
    [string] $Version,
    [string] $Key = "$HOME\CRG Monitor update key.pem",
    [string] $Source = "$PSScriptRoot\..\src\CrgMonitor.Core\UpdateKey.cs",
    [securestring] $Password
)
$ErrorActionPreference = 'Stop'
$Setup = Resolve-Path $Setup
$Portable = Resolve-Path $Portable
function Get-Version([string] $Path) {
    $info = (Get-Item $Path).VersionInfo
    "$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"
}
function Get-PortableVersion {
    $program = New-TemporaryFile
    $zip = [IO.Compression.ZipFile]::OpenRead($Portable)
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('CrgMonitorPortable.exe'), $program, $true)
        Get-Version $program
    }
    finally { $zip.Dispose(); Remove-Item $program }
}
if (-not $Version) {
    $Version = Get-Version $Setup
    if ((Get-PortableVersion) -ne $Version) { throw 'The installer and the portable version are not of the same version. Run build.ps1 again.' }
}
if (-not $Password) { $Password = Read-Host 'Password for the key' -AsSecureString }

$pair = [Security.Cryptography.ECDsa]::Create()
$pair.ImportFromEncryptedPem((Get-Content $Key -Raw), (ConvertFrom-SecureString $Password -AsPlainText))
$point = $pair.ExportParameters($false).Q
if (-not (Get-Content $Source -Raw).Contains("`"$([Convert]::ToBase64String($point.X + $point.Y))`"")) { throw 'The program has another key, so it would refuse this update.' }

# A program built before the key was created would refuse every update for ever.
foreach ($file in $Setup, $Portable) {
    if ((Get-Item $Source).LastWriteTime -gt (Get-Item $file).LastWriteTime) { throw "The key is newer than $file. Run build.ps1 again." }
}

function Get-Checksum([string] $Path) { (Get-FileHash $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Get-Signature([string] $Text) { [Convert]::ToBase64String($pair.SignData([Text.Encoding]::UTF8.GetBytes($Text), [Security.Cryptography.HashAlgorithmName]::SHA256)) }
$checksum = Get-Checksum $Setup
$portableChecksum = Get-Checksum $Portable
$file = Join-Path (Split-Path $Setup) 'update.txt'
# Copies without the portable part, such as version 1.0.0, read only the first three lines.
Set-Content $file (@(
    "version=$Version"
    "sha256=$checksum"
    "signature=$(Get-Signature "CRG Monitor $Version $checksum")"
    "portable-sha256=$portableChecksum"
    "portable-signature=$(Get-Signature "CRG Monitor portable $Version $portableChecksum")"
) -join "`n")
Write-Host "Signed version $Version. The release v$Version needs these files:`n$Setup`n$Portable`n$file"
