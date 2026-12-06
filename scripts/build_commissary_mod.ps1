param(
    [string]$GameDir = $env:PS_GAME_DIR,
    [string]$Configuration = "Release",
    [switch]$SkipDeploy
)
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$project = Join-Path $root "mods\commissary-mixed-pay\CommissaryMixedPay.csproj"
$modRoot = Join-Path $root "mods\commissary-mixed-pay"

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = "D:\SteamLibrary\steamapps\common\Probably Stolen"
    Write-Host "PS_GAME_DIR / -GameDir not set; falling back to: $GameDir" -ForegroundColor Yellow
}
if (-not (Test-Path (Join-Path $GameDir "Probably Stolen_Data\Managed\Assembly-CSharp.dll"))) {
    throw "Invalid game dir (Probably Stolen_Data\Managed\Assembly-CSharp.dll not found): $GameDir"
}

# Reuse the repo's vendored .NET SDK and offline NuGet config.
$env:APPDATA = Join-Path $root ".appdata"
$env:LOCALAPPDATA = Join-Path $root ".appdata-local"
$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".nuget-packages"
$env:TMP = Join-Path $root ".tmp"
$env:TEMP = $env:TMP
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$env:MSBUILDDISABLENODEREUSE = "1"

$nugetCfgDir = Join-Path $env:APPDATA "NuGet"
New-Item -ItemType Directory -Force -Path $nugetCfgDir, $env:TMP, $env:DOTNET_CLI_HOME, $env:NUGET_PACKAGES | Out-Null
if (-not (Test-Path (Join-Path $nugetCfgDir "NuGet.Config"))) {
    @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
  </packageSources>
</configuration>
'@ | Out-File -FilePath (Join-Path $nugetCfgDir "NuGet.Config") -Encoding utf8
}

$dotnet = Join-Path $root "scripts\tools\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    throw "Vendored .NET SDK not found at $dotnet. Run scripts\tools\fetch_dotnet_sdk.py first."
}

Write-Host "== build ==" -ForegroundColor Cyan
& $dotnet build $project -c $Configuration -p:GameDir="$GameDir" -p:SkipInstall=true -v m
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }

$bin = Join-Path $modRoot "bin\$Configuration\CommissaryMixedPay.dll"
if (-not (Test-Path $bin)) { throw "Build output not found: $bin" }

if ($SkipDeploy) {
    Write-Host "OK: compiled (skip deploy) -> $bin" -ForegroundColor Green
    return
}

$install = Join-Path $GameDir "Mods\commissary_mixed_pay"
Write-Host "== deploy to $install ==" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $install | Out-Null
$locked = $false
try {
    Copy-Item $bin $install -Force -ErrorAction Stop
} catch {
    $pending = Join-Path $install "CommissaryMixedPay.dll.new"
    Copy-Item $bin $pending -Force
    $locked = $true
    Write-Host ("DLL is locked (game probably running). New build saved as: " + $pending) -ForegroundColor Yellow
}
# Keep docs/localization in sync even when the DLL cannot be replaced yet.
Copy-Item (Join-Path $modRoot "manifest.xml") $install -Force
Copy-Item (Join-Path $modRoot "README.md") $install -Force
$change = Join-Path $modRoot "CHANGELOG.md"
if (Test-Path $change) { Copy-Item $change $install -Force }
$srcLoc = Join-Path $modRoot "Localization"
if (Test-Path $srcLoc) {
    $dstLoc = Join-Path $install "Localization"
    if (Test-Path $dstLoc) { Remove-Item $dstLoc -Recurse -Force }
    Copy-Item $srcLoc $dstLoc -Recurse -Force
}
if ($locked) {
    throw "DLL is locked by the running game. Exit the game and rerun this script to replace it."
}
Get-ChildItem $install -Recurse -File | Select-Object FullName, Length | Format-Table -AutoSize | Out-String -Width 200
Write-Host "OK: deployed" -ForegroundColor Green
