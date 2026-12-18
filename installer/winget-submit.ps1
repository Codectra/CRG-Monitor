#Requires -Version 7
# Sends the description written by installer\winget-manifest.ps1 to the winget repository of Microsoft as a pull request.
# Run it only after the release is public. It uses the account that gh is signed in to, and writes only to its own copy of winget-pkgs.
param([string] $Target = "$PSScriptRoot\..\artifacts\winget")
$ErrorActionPreference = 'Stop'
$upstream = 'microsoft/winget-pkgs'
$package = 'manifests/c/Codectra/CRGMonitor'

function Invoke-Gh {
    $output = & gh @args
    if ($LASTEXITCODE -ne 0) { throw "gh $($args -join ' ') failed." }
    $output
}

$folder = @(Get-ChildItem (Join-Path $Target $package) -Directory)
if ($folder.Count -ne 1) { throw 'Run installer\winget-manifest.ps1 first.' }
$version = $folder[0].Name
$files = Get-ChildItem $folder[0].FullName -File
$installer = Get-Content ($files | Where-Object Name -Like '*.installer.yaml').FullName -Raw
$url = [regex]::Match($installer, 'InstallerUrl: (\S+)').Groups[1].Value
$checksum = [regex]::Match($installer, 'InstallerSha256: (\S+)').Groups[1].Value

# winget downloads the installer from the release, so it has to be the very file that was described.
$download = Join-Path ([IO.Path]::GetTempPath()) "CrgMonitorSetup-$version.exe"
Invoke-WebRequest $url -OutFile $download
$actual = (Get-FileHash $download -Algorithm SHA256).Hash
Remove-Item $download
if ($actual -ne $checksum) { throw "The installer in the release has another checksum, $actual. Write the description again from the file in the release." }

$me = Invoke-Gh api user --jq .login
$fork = "$me/winget-pkgs"
& gh api "repos/$upstream/contents/$package" --silent 2>$null
$title = if ($LASTEXITCODE -eq 0) { "New version: Codectra.CRGMonitor version $version" } else { "New package: Codectra.CRGMonitor version $version" }

# The copy is made once. GitHub makes it in the background, so it may take a moment before it can be used.
Invoke-Gh repo fork $upstream --clone=false | Out-Null
for ($attempt = 1; ; $attempt++) {
    & gh api "repos/$fork" --silent 2>$null
    if ($LASTEXITCODE -eq 0) { break }
    if ($attempt -eq 30) { throw "The copy $fork did not appear." }
    Start-Sleep 2
}
Invoke-Gh repo sync $fork --source $upstream --branch master | Out-Null

$branch = "Codectra.CRGMonitor-$version"
$base = Invoke-Gh api "repos/$fork/git/ref/heads/master" --jq .object.sha
Invoke-Gh api "repos/$fork/git/refs" -f "ref=refs/heads/$branch" -f "sha=$base" --silent
foreach ($file in $files) {
    $content = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    Invoke-Gh api -X PUT "repos/$fork/contents/$package/$version/$($file.Name)" -f "message=$title" -f "content=$content" -f "branch=$branch" --silent
}

$body = @"
$title

- The installer is the Inno Setup installer from the release on GitHub: $url
- The manifest was checked with ``winget validate``.
- Every change of the program is installed silently, run, reinstalled and removed on GitHub Actions: https://github.com/Codectra/CRG-Monitor/actions/workflows/tests.yml
- PawnIO is a dependency, so the installer is told not to download it itself.
"@
Invoke-Gh pr create --repo $upstream --base master --head "${me}:$branch" --title $title --body $body
Write-Host 'If a bot asks for the Contributor License Agreement, agree to it in the pull request yourself.'
