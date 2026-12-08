# Publishes a new release to GitHub in one step:
#   1. checks the code is committed and up to date with GitHub
#   2. sets the version in SN30ProXInput.csproj, commits it and tags it (vX.Y.Z)
#   3. builds both release zips (tools\build-release.ps1)
#   4. pushes the commit and tag and creates the GitHub release with the zips attached
#
#   pwsh tools\publish-release.ps1 -Version 2.5.0 -Notes "What changed"
#   pwsh tools\publish-release.ps1 -Version 2.5.0 -DryRun      # build and show what would happen, publish nothing
#
# Without -Notes, GitHub writes release notes from the commit messages since the last release.

param(
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+$')] [string]$Version,
    [string]$Notes,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$env:Path += ';C:\Program Files\Git\cmd;C:\Program Files\GitHub CLI'
$tag = "v$Version"
function Step($m) { Write-Host "==> $m" -ForegroundColor Cyan }
function Run([string]$what, [scriptblock]$action) {
    if ($DryRun) { Write-Host "    (dry run) would $what" -ForegroundColor Yellow }
    else { & $action; if ($LASTEXITCODE -ne 0) { throw "failed: $what" } }
}

# ---- 1) sanity checks ----
Step "Checking the repository"
if (git status --porcelain) { throw "There are uncommitted changes. Commit them first (or stash them)." }
if ((git branch --show-current) -ne 'main') { throw "Switch to the main branch first." }
git fetch --tags -q origin
if ((git rev-list HEAD..origin/main --count) -ne '0') { throw "GitHub has commits you don't have locally. Pull first." }
if (git tag -l $tag) { throw "$tag already exists. Pick a higher version." }
gh auth status *> $null
if ($LASTEXITCODE -ne 0) { throw "Not signed in to GitHub. Run: gh auth login" }

$last = git describe --tags --abbrev=0 2>$null
$changes = if ($last) { git log --oneline "$last..HEAD" } else { git log --oneline }
Write-Host "    Changes since ${last}:"; $changes | ForEach-Object { Write-Host "      $_" }
if (-not $changes) { Write-Host "    (none - this release would only change the version number)" -ForegroundColor Yellow }

# ---- 2) version ----
Step "Setting version $Version"
$proj = 'SN30ProXInput\SN30ProXInput.csproj'
$xml = Get-Content $proj -Raw
$updated = $xml -replace '<Version>[^<]*</Version>', "<Version>$Version</Version>"
if (-not $DryRun) { [IO.File]::WriteAllText((Resolve-Path $proj), $updated) }

# ---- 3) build ----
Step "Building release zips"
& (Join-Path $PSScriptRoot 'build-release.ps1')
if ($DryRun) { $xml | Set-Content $proj -NoNewline }   # put the version back
$zips = Get-ChildItem (Join-Path $root 'release') -File | Where-Object { $_.Extension -in '.zip', '.exe' } | ForEach-Object FullName

# ---- 4) publish ----
Step "Publishing $tag"
Run "commit the version change" { git commit -q -am "Release $tag" }
Run "tag $tag" { git tag -a $tag -m "SN30ProXInput $Version" }
Run "push the commit and tag to GitHub" { git push -q origin main $tag }
$noteArgs = if ($Notes) { @('--notes', $Notes) } else { @('--generate-notes') }
Run "create the GitHub release $tag with $($zips.Count) file(s)" { gh release create $tag @zips --title "SN30ProXInput $Version" @noteArgs }

if ($DryRun) { Step "Dry run finished - nothing was committed, pushed or published." }
else { Step "Done: $(gh release view $tag --json url --jq .url)" }
