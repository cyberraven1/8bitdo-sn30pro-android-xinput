# Builds the release packages into release\:
#   SN30ProXInput.zip                      standalone exe (includes the .NET runtime) + bundled ViGEmBus installer
#   SN30ProXInput-small-needs-dotnet8.zip  same, but needs the .NET 8 Desktop Runtime installed
#   SN30ProXInput-Setup.exe                installer (only if Inno Setup 6 is installed)
#
#   pwsh tools\build-release.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'release'
$stage = Join-Path $out 'SN30ProXInput'
$proj = Join-Path $root 'SN30ProXInput\SN30ProXInput.csproj'
$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

# the bundled driver must be exactly the official installer
$driver = Join-Path $root 'drivers\ViGEmBus_1.22.0_x64_x86_arm64.exe'
$expected = '89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A'
if ((Get-FileHash $driver -Algorithm SHA256).Hash -ne $expected) { throw "drivers\ViGEmBus installer doesn't match the pinned SHA-256" }

Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null

function Add-Extras($dir) {
    Copy-Item (Join-Path $root 'docs\GUIDE.md') (Join-Path $dir 'README.md')
    Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md') $dir
    New-Item -ItemType Directory -Force (Join-Path $dir 'tools'), (Join-Path $dir 'drivers') | Out-Null
    Copy-Item (Join-Path $root 'tools\fix-bluetooth-power.ps1'), (Join-Path $root 'tools\undo-bluetooth-power-fix.ps1') (Join-Path $dir 'tools')
    Copy-Item $driver, (Join-Path $root 'drivers\ViGEmBus-LICENSE.txt') (Join-Path $dir 'drivers')
}

# ---- standalone ----
dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $stage
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Add-Extras $stage
$zip = Join-Path $out 'SN30ProXInput.zip'
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

# ---- small variant: needs the .NET 8 Desktop Runtime ----
$small = Join-Path $out 'SN30ProXInput-small'
New-Item -ItemType Directory -Force $small | Out-Null
dotnet publish $proj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o $small
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Add-Extras $small
$smallZip = Join-Path $out 'SN30ProXInput-small-needs-dotnet8.zip'
Compress-Archive -Path (Join-Path $small '*') -DestinationPath $smallZip

# ---- installer (optional) ----
$built = @($zip, $smallZip)
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
if ($iscc) {
    & $iscc /Qp "/DAppVersion=$version" "/DSourceDir=$stage" (Join-Path $root 'installer\SN30ProXInput.iss')
    if ($LASTEXITCODE -ne 0) { throw "installer build failed" }
    $built += Join-Path $out 'SN30ProXInput-Setup.exe'
} else {
    Write-Host "Inno Setup 6 not found - skipping the installer (winget install JRSoftware.InnoSetup)" -ForegroundColor Yellow
}

"Version $version"
foreach ($f in $built) {
    "Built {0} ({1:N1} MB)  SHA-256 {2}" -f (Split-Path $f -Leaf), ((Get-Item $f).Length / 1MB), (Get-FileHash $f -Algorithm SHA256).Hash
}
