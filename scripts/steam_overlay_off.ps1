# Steam 覆盖层开关（用于 A/B 测试原生崩溃）
#
# 背景：0.46D 两次原生崩溃都落在 ntdll!RtlDosApplyFileIsolationRedirection_Ustr+0x192
#       （PE 加载器的 SxS/DLL 名称重定向），而 Steam 覆盖层 gameoverlayrenderer64.dll
#       hook 的正是 LoadLibraryEx 这条链。关掉覆盖层是最便宜的排除实验。
#
# 用法（需要先退出游戏）：
#   pwsh -NoProfile -File scripts\steam_overlay_off.ps1 -Status
#   pwsh -NoProfile -File scripts\steam_overlay_off.ps1 -Off      # 重命名 GameOverlayRenderer64.dll
#   pwsh -NoProfile -File scripts\steam_overlay_off.ps1 -On       # 改回来
#
# 注意：-Off 期间所有游戏都没有 Steam 覆盖层；Steam 客户端本身不受影响。
# 更「按游戏」的做法是在 Steam 界面里关：库 -> Probably Stolen -> 属性 -> 通用 -> 取消「在游戏中启用 Steam 界面」。
param(
    [switch]$Off,
    [switch]$On,
    [switch]$Status,
    [string]$SteamDir = "C:\Program Files (x86)\Steam"
)

$ErrorActionPreference = "Stop"
$dll = Join-Path $SteamDir "GameOverlayRenderer64.dll"
$bak = Join-Path $SteamDir "GameOverlayRenderer64.dll.bak"

function Show-State {
    "steam   : " + $SteamDir
    "overlay : " + $(if (Test-Path $dll) { "启用（dll 在位）" } else { "不存在" })
    "backup  : " + $(if (Test-Path $bak) { "存在（说明被本脚本关过）" } else { "不存在" })
}

if ($Status -or (-not $Off -and -not $On)) { Show-State; exit 0 }

if ($Off) {
    if (Get-Process -Name "Probably Stolen" -ErrorAction SilentlyContinue) {
        throw "游戏正在运行，先退出游戏"
    }
    if (-not (Test-Path $dll)) { "覆盖层 dll 已不在原位"; Show-State; exit 0 }
    if (Test-Path $bak) { throw "备份已存在（$bak），先 -On 再试" }
    try {
        Rename-Item -LiteralPath $dll -NewName "GameOverlayRenderer64.dll.bak"
    } catch {
        throw "重命名失败（Steam 可能正在使用它，先完全退出 Steam 再试）：" + $_.Exception.Message
    }
    "已关闭 Steam 覆盖层（全局）"
    Show-State
    exit 0
}

if ($On) {
    if (-not (Test-Path $bak)) { "没有备份，无需恢复"; Show-State; exit 0 }
    if (Test-Path $dll) { throw "目标位置已有 GameOverlayRenderer64.dll，先确认" }
    Rename-Item -LiteralPath $bak -NewName "GameOverlayRenderer64.dll"
    "已恢复 Steam 覆盖层"
    Show-State
    exit 0
}
