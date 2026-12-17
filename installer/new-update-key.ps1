#Requires -Version 7
# Creates the key that signs updates. The author runs it once, before the first release.
# Whoever has the file and its password can send an update to every installed copy. Without them nobody can, so back them up.
param(
    [string] $Key = "$HOME\CRG Monitor update key.pem",
    [string] $Source = "$PSScriptRoot\..\src\CrgMonitor.Core\UpdateKey.cs",
    [securestring] $Password
)
$ErrorActionPreference = 'Stop'
$empty = 'Public = "";'
$code = Get-Content $Source -Raw
if (Test-Path $Key) { throw "$Key already exists." }
if (-not $code.Contains($empty)) { throw 'The program already has a key. Copies with the old one could never be updated again.' }

if (-not $Password) {
    $Password = Read-Host 'New password for the key, at least 12 characters' -AsSecureString
    $again = Read-Host 'The same password again' -AsSecureString
    if ((ConvertFrom-SecureString $Password -AsPlainText) -cne (ConvertFrom-SecureString $again -AsPlainText)) { throw 'The passwords are different.' }
}
$plain = ConvertFrom-SecureString $Password -AsPlainText
if ($plain.Length -lt 12) { throw 'The password is too short.' }

$pair = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$protection = [Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
Set-Content $Key $pair.ExportEncryptedPkcs8PrivateKeyPem($plain, $protection)
$point = $pair.ExportParameters($false).Q
Set-Content $Source $code.Replace($empty, "Public = `"$([Convert]::ToBase64String($point.X + $point.Y))`";") -NoNewline
Write-Host "The key is in $Key. Keep a copy of it and of the password somewhere else too, and never put them on GitHub."
Write-Host 'The public half is now in UpdateKey.cs and belongs to the repository.'
