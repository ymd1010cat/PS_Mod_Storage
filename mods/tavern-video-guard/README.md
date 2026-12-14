# TavernVideoGuard | 酒馆视频守门

BepInEx 5 插件。针对 **0.46D 实测崩溃**：进入 `深空小满：可能很迷醉？`（`sansm.xiaoman.visitor`）的酒馆后
约 1 分钟游戏原生崩溃（`ntdll.dll`，`0xC0000005`，dump 显示崩溃前刚拉起整套 Media Foundation 视频栈）。

分析报告见 [`docs/crash-2026-12-12-video-mf.md`](../../docs/crash-2026-12-12-video-mf.md)。

## 原理

该模组 `XiaomanTavernAmbient.OnEnable()` 的 IL（反编译）：

```csharp
RestoreStill();                                                   // 先摆静态图
if (!ModHelper.ModFileExists(ID, "Scenes/Tavern/ambient.mp4")) return;   // ← 文件不在就跳过视频
player = gameObject.AddComponent<VideoPlayer>();
... player.url = <mod folder>/Scenes/Tavern/ambient.mp4;
player.Prepare();                                                 // ← 这里拉起 MF
```

本插件给 `ModHelper.ModFileExists(string modId, string relativePath)` 挂后缀：
命中配置里的 `模组ID:相对路径` 就把结果改成 `false`。于是模组**走自己写的「文件不存在」分支**——
`VideoPlayer` 根本不会被创建，Media Foundation 不会被拉起，画面保持静态图。

- 不修改任何游戏/模组文件（创意工坊文件一个字节都没动）
- 用的是模组作者自己的兜底逻辑，不是硬改行为
- 删掉配置里那一行 / 关掉 `Enabled` 就完全恢复原状

## 安装与配置

```powershell
& "<仓库根>\scripts\tools\dotnet\dotnet.exe" build `
    "<仓库根>\mods\tavern-video-guard\TavernVideoGuard.csproj" -c Release `
    -p:GameDir="D:\SteamLibrary\steamapps\common\Probably Stolen"
# 产物: BepInEx\plugins\TavernVideoGuard\TavernVideoGuard.dll
```

`BepInEx\config\local.ps.tavernvideoguard.cfg`：

| 键 | 默认 | 说明 |
|---|---|---|
| `1.General.Enabled` | `true` | 总开关 |
| `1.General.BlockedFiles` | `sansm.xiaoman.visitor:Scenes/Tavern/ambient.mp4` | 要挡的条目，`模组ID:相对路径`，可多行 |
| `2.Debug.Verbose` | `false` | 每次命中都打日志（默认只提示一次） |

## 实测

`BepInEx\LogOutput.log`：

```
[Info   :   BepInEx] Loading [TavernVideoGuard 1.0.0]
[Info   :TavernVideoGuard] [TavernVideoGuard] v1.0.0 阻挡清单: sansm.xiaoman.visitor:Scenes/Tavern/ambient.mp4
[Info   :TavernVideoGuard] [TavernVideoGuard] 已挂 ModHelper.ModFileExists 后缀
```

装插件后启动：85 个模组正常加载、`scan refused` 0、`Init failed` 0。

## 想保留动态背景？

崩在 **MF 初始化/DLL 加载**（`ntdll` + `AppXDeploymentClient`/`StateRepository` 刚被拉起，
`mfmp4srcsnk`/`msmpeg2vdec`/`COLORCNV` 刚加载完），不是解码到某一帧才死。所以：

1. 先试**关掉 Steam 覆盖层**（库 → 属性 → 通用 → 取消「在游戏中启用 Steam 界面」）——
   故障线程栈上有 5 个 `gameoverlayrenderer64.dll` 返回地址，它 hook 的正是 `LoadLibraryEx`/`CreateFileW` 这条链；
2. 再关掉本插件（`Enabled=false`）进酒馆验证；
3. 重编码视频是更弱的手段（1672×942 尺寸被模组写死校验，不能改分辨率），只在确认是解码器问题时才有意义。
