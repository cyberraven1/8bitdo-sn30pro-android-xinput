# Builds the standalone release: a single SN30ProXInput.exe that includes the .NET runtime
# (no .NET install needed), plus the user guide, license and Bluetooth power-fix tools, zipped as
# release\SN30ProXInput.zip.
#
#   pwsh tools\build-release.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'release'
$stage = Join-Path $out 'SN30ProXInput'

Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null

dotnet publish (Join-Path $root 'SN30ProXInput\SN30ProXInput.csproj') -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $stage
if ($LASTEXITCODE -ne 0) { throw "build failed" }

Copy-Item (Join-Path $root 'docs\GUIDE.md') (Join-Path $stage 'README.md')
Copy-Item (Join-Path $root 'LICENSE') $stage
Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.md') $stage
New-Item -ItemType Directory -Force (Join-Path $stage 'tools') | Out-Null
Copy-Item (Join-Path $root 'tools\fix-bluetooth-power.ps1'), (Join-Path $root 'tools\undo-bluetooth-power-fix.ps1') (Join-Path $stage 'tools')

$zip = Join-Path $out 'SN30ProXInput.zip'
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip

# small variant: needs the .NET 8 Desktop Runtime installed
$small = Join-Path $out 'SN30ProXInput-small'
New-Item -ItemType Directory -Force $small | Out-Null
dotnet publish (Join-Path $root 'SN30ProXInput\SN30ProXInput.csproj') -c Release -r win-x64 `
    --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o $small
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Get-ChildItem $stage -Exclude 'SN30ProXInput.exe' | Copy-Item -Destination $small -Recurse
$smallZip = Join-Path $out 'SN30ProXInput-small-needs-dotnet8.zip'
Compress-Archive -Path (Join-Path $small '*') -DestinationPath $smallZip

foreach ($z in $zip, $smallZip) {
    "Built {0} ({1:N1} MB)  SHA-256 {2}" -f (Split-Path $z -Leaf), ((Get-Item $z).Length / 1MB), (Get-FileHash $z -Algorithm SHA256).Hash
}
