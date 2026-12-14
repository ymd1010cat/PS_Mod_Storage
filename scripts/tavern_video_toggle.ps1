# 酒馆环境视频 A/B 开关：把「深空小满：可能很迷醉？」的 ambient.mp4 暂时移开 / 放回。
# 模组自带 Failed() -> Fallback() -> RestoreStill() 兜底，缺视频会退回静态图，不会崩。
# 用法:
#   pwsh -NoProfile -File scripts\tavern_video_toggle.ps1 -Disable   # 移开视频（改名 .bak）
#   pwsh -NoProfile -File scripts\tavern_video_toggle.ps1 -Restore    # 放回
#   pwsh -NoProfile -File scripts\tavern_video_toggle.ps1 -Status     # 看当前状态
param(
    [switch]$Disable,
    [switch]$Restore,
    [switch]$Status,
    [string]$Video = "D:\SteamLibrary\steamapps\workshop\content\4348910\3835383562\Scenes\Tavern\ambient.mp4"
)

$ErrorActionPreference = "Stop"
$bak = $Video + ".bak"

function Show-State {
    $v = Test-Path $Video
    $b = Test-Path $bak
    "video : " + $(if ($v) { "存在（正在使用）" } else { "不在" })
    "backup: " + $(if ($b) { "存在" } else { "不在" })
}

if (Get-Process -Name "Probably Stolen" -ErrorAction SilentlyContinue) {
    throw "游戏正在运行，先退出游戏再改文件"
}

if ($Status -or (-not $Disable -and -not $Restore)) { Show-State; exit 0 }

if ($Disable) {
    if (-not (Test-Path $Video)) { "视频已经不在原位，无需操作"; Show-State; exit 0 }
    if (Test-Path $bak) { throw "备份已存在（$bak），先 -Restore 再试" }
    Move-Item $Video $bak
    "已移开视频 -> " + $bak
    Show-State
    exit 0
}

if ($Restore) {
    if (-not (Test-Path $bak)) { "没有备份，无需还原"; Show-State; exit 0 }
    if (Test-Path $Video) { throw "目标位置已有同名文件，先确认" }
    Move-Item $bak $Video
    "已放回视频 -> " + $Video
    Show-State
    exit 0
}
