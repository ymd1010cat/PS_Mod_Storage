# 安装 BepInEx 5.4（x64）+ ScanGuard 插件到游戏目录。
# 只往游戏根塞 BepInEx 自己的文件（winhttp.dll / doorstop_config.ini / BepInEx\ ），
# 不碰 Probably Stolen_Data\Managed\Assembly-CSharp.dll，也不碰 Mods\。
param(
    [string]$GameDir = $env:PS_GAME_DIR,
    [string]$BepInExVersion = "5.4.23.6",
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$stage = Join-Path $root "scripts\tools\bepinex"
$zip = Join-Path $stage "BepInEx.zip"

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = "D:\SteamLibrary\steamapps\common\Probably Stolen"
    Write-Host "未指定 -GameDir，使用默认: $GameDir" -ForegroundColor Yellow
}
if (-not (Test-Path (Join-Path $GameDir "Probably Stolen.exe"))) {
    throw "找不到 $GameDir\Probably Stolen.exe，请用 -GameDir 指定游戏目录"
}

# ---- 1) 准备 BepInEx staging
New-Item -ItemType Directory -Force -Path $stage | Out-Null
if (-not (Test-Path (Join-Path $stage "BepInEx\core\BepInEx.dll"))) {
    if (-not (Test-Path $zip)) {
        $url = "https://github.com/BepInEx/BepInEx/releases/download/v$BepInExVersion/BepInEx_win_x64_$BepInExVersion.zip"
        Write-Host "下载 $url" -ForegroundColor Cyan
        Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    }
    Expand-Archive -Path $zip -DestinationPath $stage -Force
}

# ---- 2) 拷 BepInEx 运行时到游戏根
foreach ($name in @("winhttp.dll", "doorstop_config.ini", ".doorstop_version")) {
    $src = Join-Path $stage $name
    $dst = Join-Path $GameDir $name
    if (-not (Test-Path $src)) { continue }
    if ((Test-Path $dst) -and -not $Force) {
        Write-Host "已存在，跳过: $name（-Force 覆盖）" -ForegroundColor DarkGray
        continue
    }
    Copy-Item $src $dst -Force
    Write-Host "已放置: $name" -ForegroundColor Green
}

# core 必须整体覆盖（版本要一致）
$coreSrc = Join-Path $stage "BepInEx\core"
$coreDst = Join-Path $GameDir "BepInEx\core"
New-Item -ItemType Directory -Force -Path @($coreDst,
    (Join-Path $GameDir "BepInEx\plugins"),
    (Join-Path $GameDir "BepInEx\config"),
    (Join-Path $GameDir "BepInEx\patchers")) | Out-Null
Copy-Item (Join-Path $coreSrc "*") $coreDst -Recurse -Force
Write-Host "已放置: BepInEx\core ($BepInExVersion)" -ForegroundColor Green

# ---- 3) 编译并安装 ScanGuard 插件
$dotnet = Join-Path $root "scripts\tools\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { throw "找不到 vendored dotnet: $dotnet" }

$env:APPDATA = Join-Path $root ".appdata"
$env:LOCALAPPDATA = Join-Path $root ".appdata-local"
$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".nuget-packages"
$env:TMP = Join-Path $root ".tmp"
$env:TEMP = $env:TMP
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

$proj = Join-Path $root "mods\reflection-unlock\bepinex\ScanGuard\ScanGuard.csproj"
& $dotnet build $proj -c Release -p:GameDir="$GameDir" -p:BepInExCore="$coreDst" -v m
if ($LASTEXITCODE -ne 0) { throw "ScanGuard 编译失败 ($LASTEXITCODE)" }

$dll = Join-Path $root "mods\reflection-unlock\bepinex\ScanGuard\bin\Release\ScanGuard.dll"
$pluginDir = Join-Path $GameDir "BepInEx\plugins\ScanGuard"
New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
Copy-Item $dll $pluginDir -Force
Write-Host "已放置: BepInEx\plugins\ScanGuard\ScanGuard.dll" -ForegroundColor Green

# ---- 4) 修 BepInEx 自带 Harmony(2.9) 与游戏自带 Harmony(Managed\0Harmony.dll, asm 2.4.2) 的版本冲突
#    BepInEx 的 0Harmony 先加载并占住 "0Harmony" 简单名，模组于是绑到 2.9 上，
#    缺 AccessTools.Field(string)/Property(string) → Module Forge 等模组 Init 直接失败。
#    这里给它补回这两个字符串重载（只新增，不改原有内容）。
$shimProj = Join-Path $root "mods\reflection-unlock\tools\HarmonyShim\HarmonyShim.csproj"
& $dotnet build $shimProj -c Release -p:GameDir="$GameDir" -v m
if ($LASTEXITCODE -ne 0) { throw "HarmonyShim 编译失败 ($LASTEXITCODE)" }

$shimWork = Join-Path $root ".tmp\harmony-shim"
New-Item -ItemType Directory -Force -Path $shimWork | Out-Null
$coreHarmony = Join-Path $coreDst "0Harmony.dll"
if (-not (Test-Path (Join-Path $coreDst "0Harmony.dll.bepinex-orig"))) {
    Copy-Item $coreHarmony (Join-Path $coreDst "0Harmony.dll.bepinex-orig") -Force
}
Copy-Item $coreHarmony (Join-Path $shimWork "0Harmony.dll") -Force
& $dotnet (Join-Path $root "mods\reflection-unlock\tools\HarmonyShim\bin\Release\HarmonyShim.dll") `
    --harmony (Join-Path $shimWork "0Harmony.dll") --game-dir "$GameDir"
if ($LASTEXITCODE -ne 0) { throw "HarmonyShim 失败 ($LASTEXITCODE)" }
Copy-Item (Join-Path $shimWork "0Harmony.dll") $coreHarmony -Force
Write-Host "已修复: BepInEx\core\0Harmony.dll（补回 AccessTools.Field(string)/Property(string)）" -ForegroundColor Green

Write-Host ""
Write-Host "完成。启动游戏后检查：" -ForegroundColor Cyan
Write-Host "  $(Join-Path $GameDir 'BepInEx\LogOutput.log')  -> 搜 [ScanGuard]"
Write-Host "  $(Join-Path $GameDir 'BepInEx\config\local.ps.scanguard.cfg')  -> 改能力名单（默认四项全开）"
Write-Host "  Player.log  -> 不应再出现 'scan refused' 和 'Method not found: ... AccessTools.Field(string)'"
