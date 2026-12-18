# Puts the badges from a folder into the branch badges and keeps the badges that are already there.
# The branch always has a single commit, and nothing is pushed when no badge changed.
param(
    [Parameter(Mandatory)] [string] $Folder,
    [string] $Remote = "https://x-access-token:$env:GH_TOKEN@github.com/$env:GITHUB_REPOSITORY.git"
)
$ErrorActionPreference = 'Stop'
$Branch = 'badges'

# Never print the address, it holds the token.
function Invoke-Git {
    git -c core.autocrlf=false @args
    if ($LASTEXITCODE) { throw "git $($args[0]) failed with code $LASTEXITCODE." }
}

$Folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder)
$work = Join-Path ([IO.Path]::GetTempPath()) "badges-$([guid]::NewGuid().ToString('N'))"
try {
    $exists = [bool] (Invoke-Git ls-remote --heads $Remote $Branch)
    if ($exists) { Invoke-Git clone -q --depth 1 --branch $Branch $Remote $work 2>$null }
    else { New-Item -ItemType Directory $work | Out-Null }
    Copy-Item (Join-Path $Folder '*') $work -Force

    if ($exists) {
        Invoke-Git -C $work add -A
        if (-not (Invoke-Git -C $work status --porcelain)) { 'unchanged'; return }
        Remove-Item (Join-Path $work '.git') -Recurse -Force
    }
    $names = (Get-ChildItem $Folder -File).Name -join ', '
    Invoke-Git -C $work init -q -b $Branch
    Invoke-Git -C $work add -A
    Invoke-Git -C $work -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" commit -q -m "Update $names"
    Invoke-Git -C $work push -q --force $Remote $Branch
    "published $names"
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force }
}
