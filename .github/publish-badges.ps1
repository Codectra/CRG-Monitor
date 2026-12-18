# Puts the badges from a folder into the branch badges and keeps the badges that are already there.
# The branch always has a single commit, and nothing is pushed when no badge changed.
# Two workflows may publish at the same moment: a push replaces only the commit it started from, otherwise it starts again.
param(
    [Parameter(Mandatory)] [string] $Folder,
    [string] $Remote = "https://x-access-token:$env:GH_TOKEN@github.com/$env:GITHUB_REPOSITORY.git",
    [int] $Attempts = 5
)
$ErrorActionPreference = 'Stop'
$Branch = 'badges'

# Never print the address, it holds the token.
function Invoke-Git {
    git -c core.autocrlf=false @args
    if ($LASTEXITCODE) { throw "git $($args -join ' ' -replace [regex]::Escape($Remote), 'the remote') failed with code $LASTEXITCODE." }
}

$Folder = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder)
$names = (Get-ChildItem $Folder -File).Name -join ', '
for ($attempt = 1; ; $attempt++) {
    $work = Join-Path ([IO.Path]::GetTempPath()) "badges-$([guid]::NewGuid().ToString('N'))"
    try {
        $exists = [bool] (Invoke-Git ls-remote --heads $Remote "refs/heads/$Branch")
        if ($exists) { Invoke-Git clone -q --depth 1 --branch $Branch $Remote $work }
        else { New-Item -ItemType Directory $work | Out-Null }
        $base = if ($exists) { Invoke-Git -C $work rev-parse HEAD } else { '' }
        Copy-Item (Join-Path $Folder '*') $work -Force

        if ($exists) {
            Invoke-Git -C $work add -A
            if (-not (Invoke-Git -C $work status --porcelain)) { 'unchanged'; return }
            Remove-Item (Join-Path $work '.git') -Recurse -Force
        }
        Invoke-Git -C $work init -q -b $Branch
        Invoke-Git -C $work add -A
        Invoke-Git -C $work -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" commit -q -m "Update $names"
        # An empty base means the branch must still be missing.
        git -c core.autocrlf=false -C $work push -q "--force-with-lease=refs/heads/${Branch}:$base" $Remote "HEAD:refs/heads/$Branch"
        if (-not $LASTEXITCODE) { "published $names"; return }
        if ($attempt -ge $Attempts) { throw "The branch $Branch kept changing, $Attempts attempts failed." }
        Start-Sleep -Seconds $attempt
    }
    finally {
        if (Test-Path $work) { Remove-Item $work -Recurse -Force }
    }
}
