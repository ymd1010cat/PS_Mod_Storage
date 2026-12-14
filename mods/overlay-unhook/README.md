# OverlayUnhook | 摘掉 Steam 覆盖层的加载器 hook

BepInEx 5 插件。**修的是 2026-12-12 两次原生崩溃**（`ntdll` `0xC0000005`）。
完整分析见 [`docs/crash-2026-12-12-video-mf.md`](../../docs/crash-2026-12-12-video-mf.md)。

## 证据：崩溃时谁在调用链上

用 dump + 自制 x64 展开器（解析 `.pdata`/`.xdata`）拿到的真实调用栈（两次崩溃一致）：

```
#00 ntdll+0x40672                  RtlDosApplyFileIsolationRedirection_Ustr+0x192  ← movaps 栈错位
#01 ntdll+0x3ff07
#02 ntdll+0xb7520
#03 ntdll+0xb7377
#04 KERNELBASE+0x9f06              LoadLibraryExW
#05 gameoverlayrenderer64+0xb53c8   ← Steam 覆盖层
#06 gameoverlayrenderer64+0xb591d   ←
#07 gameoverlayrenderer64+0xb73a3   ←
#08 gameoverlayrenderer64+0xb78c9   ←
#09 mono-2.0-bdwgc+0x555831         ← 托管线程发起
```

托管线程调 `LoadLibrary` → 覆盖层的跳板 → `kernelbase!LoadLibraryExW` → ntdll 加载器，
在加载器内部因为 `RSP` 没按 16 字节对齐而 `movaps` 崩掉（`ExceptionInformation[1] = -1`
正是"对齐错误、系统不给地址"的写法）。

两份 dump 里 `gameoverlayrenderer64.dll` 都是**加载序号 86**，紧跟 `steam_api64.dll`（85），
说明它是 `SteamAPI_Init` 之后才被拉进来的 —— 那时 BepInEx 插件早就跑完了。

## 做法

不装自己的 detour（试过 `NativeDetour` 直接 patch `LoadLibraryExW`：会在插件加载期和 Mono 抢着改
正在执行的代码，把游戏当场打死），而是**周期性比对 + 还原**：

1. 记下内存里 `kernelbase!LoadLibraryExW` 的地址，从磁盘上的 `kernelbase.dll` 读同一 RVA 的原始字节；
2. 每 2 秒比对前 16 字节；
3. 一旦发现被改写（= 覆盖层挂钩了），`VirtualProtect` 成 RWX、把原始字节写回、恢复保护。

覆盖层若再挂，就再摘。日志里每次都会打 `覆盖层 hook 已摘除（第 N 次）`。

## 实测（0.46D，2026-12-12 14:47）

```
[Info :OverlayUnhook] v1.0.0 已就绪: kernelbase+0x19530（覆盖层挂钩后会自动摘除）
[Info :OverlayUnhook] 覆盖层 hook 已摘除（第 1 次）
```

- 摘除后 2.5 分钟持续运行，`已摘除` 计数保持 1（覆盖层没有反复重挂）；
- 85 个模组正常初始化，没有新的 crash dump；
- `gameoverlayrenderer64.dll` 仍然在进程里（本插件不阻止它加载，只是让它挂在加载器上的跳板失效）。

## 代价

游戏内 Steam 覆盖层不可用（你本来也已经在该游戏的属性里关掉了）。创意工坊、成就、云存档等
其它 Steam 功能不受影响，因为 `SteamAPI_Init` 照常执行。

## 安装 / 卸载

```powershell
& "<仓库根>\scripts\tools\dotnet\dotnet.exe" build `
    "<仓库根>\mods\overlay-unhook\OverlayUnhook.csproj" -c Release `
    -p:GameDir="D:\SteamLibrary\steamapps\common\Probably Stolen"
# 产物: BepInEx\plugins\OverlayUnhook\OverlayUnhook.dll
```

卸载 = 删掉 `BepInEx\plugins\OverlayUnhook\`。配置 `BepInEx\config\local.ps.overlayunhook.cfg` 里
`Enabled=false` 也能停用。

## 如果还崩

把新的 `%LOCALAPPDATA%\CrashDumps\Probably Stolen.exe.<pid>.dmp` 拿来，跑：

```powershell
python scripts\analyze_crash_dump.py "<dump>" --tail 24
```

如果故障地址不再是 `ntdll+0x40672`，说明换成另一条路径；如果仍是它，说明还有别的东西在
`LoadLibraryExW` 之外做了同样的栈错位（例如另一个 hook 挂在 `LdrLoadDll` 上）。
