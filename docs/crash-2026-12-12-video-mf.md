# 2026-12-12 13:24 崩溃分析（Probably Stolen 0.46D + BepInEx/ScanGuard）

> **2026-12-12 14:29 更新：结论要修正。** 第二次崩溃（`Probably Stolen.exe.28228.dmp`）与第一次
> **故障地址完全相同**（`ntdll+0x40672`）、寄存器模式相同，但当时玩家**不在酒馆**、`TavernVideoGuard`
> 也没有命中（日志里没有「挡住」）。崩溃时最后加载的是网络栈（`dnsapi` / `dhcpcsvc` / `FWPUCLNT` / `ntmarta`…）。
> 说明 13:24 那次也不是视频本身的问题，「MF 视频栈」只是当时恰好正在被加载的那一批 DLL。
> 真正的共同点是：**托管线程在调用 `LoadLibrary` 时，崩在 PE 加载器的 SxS 名称重定向里**。
> 详见文末「第二次崩溃与修正」。

## 结论速览

| 项 | 值 |
|---|---|
| 时间 | 2026-12-12 13:24:06 |
| 异常 | `0xC0000005` ACCESS_VIOLATION |
| 故障线程 | TID 28948（Mono 管理的线程） |
| 故障地址 | `ntdll.dll+0x40672` |
| 故障指令 | `movaps xmmword ptr [rsp+0x220], xmm6` |
| 写入目标 | `0xEEFEBBDE08`（`RSP=0xEEFEB BDBE8` → `+0x220`） |
| 目标是否已映射 | **是**（同一段 74,776 字节的栈区） |
| 目标是否 16 字节对齐 | **否**（末位 `0x8`） |
| WER 记录 | `P4=ntdll.dll P7=c0000005 P8=40672`，模块列表含 `Scenes\Tavern\ambient.mp4` |
| Dump | `%LOCALAPPDATA%\CrashDumps\Probably Stolen.exe.21204.dmp`（25.7 MB） |

**一句话**：不是托管异常、也不是空指针解引用，而是**原生代码以错位的栈（RSP 未按 x64 ABI 对齐）调进了 ntdll**，
`movaps` 需要 16 字节对齐，于是 CPU 抛 #GP，Windows 记为 0xC0000005 且地址报 `-1`（无地址）。

## 崩溃时进程在干什么：正在拉起 Media Foundation 视频管线

dump 里 120 个模块，**按加载顺序的最后 18 个**正好是 MF 视频解码栈：

```
102 RTWorkQ.dll
103 mfreadwrite.dll          ← SourceReader
104 mf.dll
105 mfcore.dll
106 mfmp4srcsnk.dll          ← MP4 源解析
107 CompPkgSup.DLL
108 Windows.Media.dll
109 Windows.ApplicationModel.dll
110 AppXDeploymentClient.dll
111 Windows.StateRepositoryPS.dll
112 windows.staterepositoryclient.dll
113 windows.staterepositorycore.dll
114 msmpeg2vdec.dll           ← H.264 解码器
115 mfperfhelper.dll
116 msvproc.dll               ← 视频处理器（DXVA）
117 COLORCNV.DLL              ← 色彩转换
118 msdmo.dll
119 avrt.dll
```

也就是说：进程在崩溃前**刚刚**把整套 MF 视频栈加载进来 —— 这正是 `UnityEngine.Video.VideoPlayer`
准备播 `ambient.mp4` 时会做的事。WER 的文件列表里也正好有
`...\4348910\3835383562\Scenes\Tavern\ambient.mp4`。

故障线程栈上还能看到 `gameoverlayrenderer64.dll`（Steam 覆盖层）的多个返回地址，
说明它挂在 DLL 加载 / 文件打开这条链上（覆盖层会 hook `LoadLibraryEx` / `CreateFileW`）。

## 时间线

| 时间 | 事件 |
|---|---|
| 13:23:08 | `[深空环站：交通配额] 已进入 sansm.xiaoman.visitor.tavern`（进入酒馆场景，`XiaomanTavernAmbient` 在该场景启用） |
| 13:23:51 | 最后一条 `GameLog`（`[TarkovTraders] afterhour stash count=0`） |
| 13:24:06 | 崩溃 |

视频文件本身：`ambient.mp4`，3.0 MB，**5.00 秒**循环，**1672×942**，`avc1` **High profile (idc=100) level 4.0**，无音轨；
mod 里还有 `"Unexpected video dimensions"` / `"Video preparation timed out"` 两条兜底文案，说明作者自己也在防这块。

## 为什么基本可以排除本次的 ScanGuard / HarmonyShim

1. `ScanGuard` 只改**模组扫描器的判定**（`Pass::Retiring` 前缀 + `REFUSE_*` 开关），
   不参与场景运行；`HarmonyShim` 只是往 BepInEx 的 HarmonyX 里加了两个 `AccessTools` 字符串重载，静态 IL，不进原生路径。
2. 这台机器**装 BepInEx 之前**就有同代码的原生崩溃：
   - 2026-11-15 16:11 → `UnityPlayer.dll`，`0xC0000005`
   - 2026-12-03 23:58 → `mono-2.0-bdwgc.dll`，`0xC0000005`（dump：`Probably Stolen.exe.10324.dmp`）
3. 崩溃点没有托管栈、`Player.log` 也没写 `Crash!!!`，日志在 13:23:51 直接断掉 —— 原生层直接死。

## 排序后的可疑原因

1. **酒馆环境视频的 MF 初始化/解码**（最可疑）：崩溃前刚好加载完 MF 视频栈，mp4 是打开句柄，场景对得上。
2. **Steam 覆盖层**在同一调用链上（`gameoverlayrenderer64.dll` 多次出现）：覆盖层 hook 了 DLL 加载/文件打开，
   与 MF 初始化撞车是一类已知崩溃。
3. 其它原生互操作（栈错位也符合「某个 delegate/P-Invoke 签名不对或 detour 踩栈」的特征），但目前没有指向具体模组的证据。

## 复现与定位步骤（按成本从低到高）

1. **关掉 Steam 覆盖层**（Steam → 库 → Probably Stolen → 属性 → 通用 → 取消「在游戏中启用 Steam 界面」），再进酒馆。
2. **A/B 关模组**：模组列表里关掉 `深空小满：可能很迷醉？（sansm.xiaoman.visitor）`，再走同一条路线进酒馆。
   不崩 → 锁定在该模组的视频路径。
3. **保留模组、只换视频**（模组自带 `Failed()` → `Fallback()` → `RestoreStill()` 兜底）：
   把 `Scenes\Tavern\ambient.mp4` 改名成 `ambient.mp4.bak`，模组会退回静态图。
4. 想保住视频：把 mp4 重编码成保守参数（`yuv420p`、High/Main@4.0、宽高取 16 的倍数如 1664×944、GOP 30、去掉 B 帧），
   需要 ffmpeg。

## 复现时怎么继续抓证据

`%LOCALAPPDATA%\CrashDumps` 已经开着（这次 dump 就是它给的）。
如果再崩，把新的 `Probably Stolen.exe.<pid>.dmp` 拿来，用同一套脚本（`.tmp/dumptrace2.py`）读：
异常码、故障指令、以及「崩溃前最后加载的模块」——这次就是靠最后 18 个模块认出 MF 视频栈的。

## 第二次崩溃与修正（2026-12-12 14:29）

| 项 | 13:24 那次 | 14:29 那次 |
|---|---|---|
| Dump | `Probably Stolen.exe.21204.dmp` | `Probably Stolen.exe.28228.dmp` |
| 异常 | `0xC0000005` | `0xC0000005`（**地址完全相同**） |
| 故障地址 | `ntdll+0x40672` | `ntdll+0x40672` |
| 指令 | `movaps [rsp+0x220], xmm6` | 同一条 |
| 线程 | TID 28948 | TID 31696 |
| RSP | `0xEEFEB BDBE8`（%16=8） | `0xF5C41DE038`（%16=8） |
| 崩溃前最后加载的模块 | MF 视频栈（`mfmp4srcsnk`/`msmpeg2vdec`/`COLORCNV`…） | 网络栈（`dnsapi`/`dhcpcsvc`/`FWPUCLNT`/`ntmarta`/`cryptsp`…） |
| 玩家在干什么 | 酒馆场景 | 在店里整理库存（`Smart Inventory Arrange`）+ 外出结算 |
| `TavernVideoGuard` 是否命中 | 未装 | **未命中**（日志无「挡住」） |

### 关键：故障函数是 `ntdll!RtlDosApplyFileIsolationRedirection_Ustr+0x192`

按 `ntdll.dll` 导出表二分，`0x40672` 落在 `RtlDosApplyFileIsolationRedirection_Ustr`（`0x404e0`）内部 `+0x192`，
下一个导出是 `RtlFindActivationContextSectionString`（`0x42fe0`）。这个函数属于 **PE 加载器的
SxS / activation context 文件名重定向**，是 `LoadLibrary` 内部的一环。

故障指令 `movaps [rsp+0x220], xmm6` 要求 16 字节对齐，而 `RSP%16 == 8`，目标 `[rsp+0x220]` 也落在 `…8` 上
（两次都一样）。`movaps` 对齐失败会触发 #GP，Windows 记成 `0xC0000005` 且 `ExceptionInformation[1] = -1`
（系统不给出地址）——这正好解释了「地址为 -1」。

**结论：不是野指针，是有人以错位的栈（违反 x64 ABI）调进了加载器。** 两次崩溃都发生在
「托管线程 → `LoadLibrary`」这条路上，且最后加载的 DLL 各不相同 → 触发点不是某个子系统，而是**共用的加载路径**。

### 现在最可疑的：Steam 覆盖层

两次 dump 的故障线程栈上都有 **多个 `gameoverlayrenderer64.dll`** 返回地址
（`+0x13a710`、`+0xb53c8`、`+0xb591d`、`+0xb73a3`、`+0xb78c9`），而 Steam 覆盖层 hook 的正是
`LoadLibraryEx` / `GetProcAddress` / `CreateFileW` 这一层。一个自己写的跳板如果把 `call` 写成 `jmp`、
或序言压栈数量不对，就会让被调用方看到错位 8 字节的栈 —— 与观察到的现象完全吻合。

排除了的因素：
- `HotReload`（`SingularityGroup.HotReload.Runtime`）在日志里 0 次，未激活；
- 装 BepInEx 之前的两次崩溃（11-15 `UnityPlayer.dll`、12-03 `mono-2.0-bdwgc.dll`）说明这台机器
  本来就有原生不稳定，但**故障地址与今天不同**，属于另一类问题。

### 验证方法（唯一变量：覆盖层）

1. Steam → 库 → Probably Stolen → 右键属性 → 通用 → 取消「在游戏中启用 Steam 界面」；
2. 正常进游戏，重复之前会崩的操作；
3. 若不崩 → 覆盖层 hook 的加载路径就是元凶；若还崩 → 下一步查进程内其它原生跳板（BepInEx doorstop / 模组的 native 插件）。

全局关（影响所有游戏，需要先完全退出 Steam）：
```powershell
pwsh -NoProfile -File scripts\steam_overlay_off.ps1 -Off   # 重命名 GameOverlayRenderer64.dll
pwsh -NoProfile -File scripts\steam_overlay_off.ps1 -On    # 恢复
```
（脚本已实测：Steam 正在运行时该 dll 被占用，重命名会失败并提示先退出 Steam。）

## 最终定位与修复（14:50）

用自己写的 x64 展开器（解析 `.pdata`/`.xdata`，脚本在 `.tmp/unwind2.py`）拿到两次崩溃的真实调用栈，**完全一致**：

```
#00 ntdll+0x40672                  RtlDosApplyFileIsolationRedirection_Ustr+0x192  (movaps 栈错位)
#01 ntdll+0x3ff07
#02 ntdll+0xb7520
#03 ntdll+0xb7377
#04 KERNELBASE+0x9f06              LoadLibraryExW
#05..#08 gameoverlayrenderer64.dll  ← Steam 覆盖层（4 帧）
#09 mono-2.0-bdwgc+0x555831        ← 托管线程发起
```

即：**托管线程 → 覆盖层跳板 → kernelbase!LoadLibraryExW → ntdll 加载器 → movaps 崩**。
`gameoverlayrenderer64.dll` 在两份 dump 里都是加载序号 86（紧跟 steam_api64 的 85），
说明是 `SteamAPI_Init` 时才注入的，BepInEx 插件此时早已加载完毕。

### 失败的尝试（记下来免得重走）

- 只在 Steam 界面里关掉该游戏的覆盖层：**没用**。`gameoverlayrenderer64.dll` 仍然被加载
  （改 `localconfig.vdf` 的 `OverlayAppEnable=0` 也确实写进去了，但 hook 照样在）。
- 重命名 `Steam\GameOverlayRenderer64.dll`：需要退出 Steam，且 **Steam 重启后会自己把文件放回来**。
- 从插件里用 `NativeDetour` 直接 patch `kernelbase!LoadLibraryExW`：**把游戏当场打死**
  （改一段正在被 Mono 频繁执行的代码，翻车概率极高；日志当场断在半行）。

### 生效的做法

`mods/overlay-unhook/`：不装 detour，改成**周期性比对 + 还原**——每 2 秒比对
`kernelbase!LoadLibraryExW` 前 16 字节与磁盘上 `kernelbase.dll` 同 RVA 的原始字节，
一旦被改写就 `VirtualProtect` + 写回。

实测：
```
[Info :OverlayUnhook] v1.0.0 已就绪: kernelbase+0x19530（覆盖层挂钩后会自动摘除）
[Info :OverlayUnhook] 覆盖层 hook 已摘除（第 1 次）
```
摘除后持续运行 2.5 分钟、85 个模组正常、无新 dump，且计数保持 1（覆盖层没有反复重挂）。
