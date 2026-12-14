# 反射解锁 | Reflection Unlock

针对《深空当铺：可能是偷的》（Probably Stolen）**0.46D**：游戏更新后，自带 ModLoader 的扫描器把
「模组通过反射访问系统/引擎内部实现」（capability `reflection-external`）从「声明即可」改成了
**一律硬拒**，凡是反射到 `UnityEngine.*` / `System.*` / `Mono.*` / `Steamworks.*` 的模组都会被拒绝加载
（`Player.log` 里表现为 `Changed: scan refused (rescan under scanner 5) (reflection-external: ...)`）。

三种解法，按推荐顺序：

| 方案 | 位置 | 是否改游戏文件 | 游戏更新后 |
|---|---|---|---|
| **① BepInEx 插件 ScanGuard**（推荐） | [`bepinex/ScanGuard/`](bepinex/ScanGuard/) | 不改，只在运行时 patch 内存里的扫描器 | **无需维护**（按字符串常量定位，方法改名也不影响） |
| ② 离线 IL 补丁工具 | [`tools/ReflectionUnlock.Patcher/`](tools/ReflectionUnlock.Patcher/) | 改 `Assembly-CSharp.dll`（自动备份） | 需重跑一次 |
| ③ 游戏内 `IMod` 探针模组 | [`src/`](src/) | 不改 | —— 只做验证与反射访问层，不解锁 |

---

## 1. 这条权限是怎么被禁掉的

全部逻辑都在 `Probably Stolen_Data/Managed/Assembly-CSharp.dll` 里，链路如下：

```
ModScanner.Scan(...)                    // 每个 mod 的 DLL 都被 Cecil 静态扫一遍
  └─ Pass::ClassifyTypeReference(...)   // 反射目标类型落在"外部作用域"才算 reflection-external
       └─ Pass::ReflectionExternal(kind="reflection-external", location, target, allowCapability)
            └─ Pass::Retiring(kind, location, target, newRule=false, allowCapability)   ← 共用判定门
                 ├─ if (ModCapability.Retiring.Contains(kind) && ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES)
                 │       Pass::Hard(...)        → ModScanResult.HardFlags.Add(...)
                 ├─ else if (retiring && newRule)  Pass::Pending(...)
                 ├─ else if (retiring || allowCapability)  Pass::Capability(...)
                 └─ else Pass::Hard(...)

ModScanResult.Refused == (Error != null || HardFlags.Count > 0)
  └─ ModLoader/TrustGate: Refused → State=Refused，模组不加载
```

关键常量（从 IL 里读出来的）：

| 名称 | 值 |
|---|---|
| `ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES` | `.cctor` 里硬编码 `true` |
| `ModCapability.Unscannable` | `reflection-external`, `native`, `dynamic-code` |
| `ModCapability.Retiring` | `reflection-external`, `native`, `dynamic-code`, `threads` |
| `ModScanner.ReflectionAllowedExternalPrefixes` | `UnityEngine.UI.`, `TMPro.`, `UnityEngine.EventSystems.`, `Febucci.`, `DG.Tweening.`, `DG.DemiLib.` |
| `ModScanner.GuardTypes` | `ModLoader`, `ModTrust`, `ModTrustRecord`, `ModFingerprint`, `ModTrustList`, `ModScanner`, `ModCapability`, `ModSecurityDebug`, `ModSteamRules`, `ModSteamGuard`, `ModSteamAuth`, `ModWorkshop`, `SteamManager`, `PaperBookRegistry`, `ModReflect`, `ModWindowControl`, `GunModPlacements` |

两个要点：

1. **在 `manifest.xml` 里声明 `<Capability>reflection-external</Capability>` 已经没用了**。`Retiring` 的第一个分支
   （`retiring && REFUSE_UNSCANNABLE_CAPABILITIES`）在检查"是否已声明"之前就直接判 Hard。
   证据：创意工坊 Water Tower 1.0.3 声明了该 capability，0.46D 下照样被拒。
2. **不能用游戏内模组去 patch 扫描器**。`GuardTypes` 里的名字一旦出现在 mod 的元数据里（直接引用、或字面量
   `Type.GetType("ModScanner")`），就会被判 `loader-target`（同样是 Hard）。而 **BepInEx 插件根本不在扫描范围里**
   —— 扫描器只看 `Mods\` 和创意工坊目录，`BepInEx\plugins\` 它不看。这就是方案 ① 成立的根本原因。

另外：扫描只在**加载时**做，运行期没有任何反射拦截（`Assembly-CSharp` 里不存在运行期反射守卫类型）。

---

## 2. 方案 ①：BepInEx 插件 ScanGuard（推荐）

### 原理

BepInEx 的 Chainloader 在**第一个场景加载之前**就执行完插件 `Awake`，而游戏的 `ModScanner` 是场景里的
MonoBehaviour，扫描发生在之后——所以运行时 patch 一定赶在判定之前。

插件**不引用任何游戏类型、不写死任何方法名**，靠两层指纹定位：

1. **能力发射点**：方法体以 `ldarg.0 + ldstr "<能力名>"` 开头、返回 `void`、不是构造函数。
   0.46D 里命中 `Pass::ReflectionExternal` / `Pass::Native` / `Pass::DynamicCode`，而 `ModScanner::.cctor`
   （`ldc.i4.s 10; newarr; ...`）和 `ModScanResult::get_UsesDeprecatedReflection`（`ldarg.0; ldfld`）不会误伤。
2. **共用判定门**：取发射点尾部 `call` 的目标——所有发射点都汇聚到同一个 5 参数方法
   （0.46D 里是 `ModScanner/Pass::Retiring(string kind, string location, string target, bool, bool)`）。
   给这个门挂 Harmony 前缀，`__args[0]`（能力名）命中配置名单就跳过原方法体。

这样做的好处在 0.46D 已经验证过：`threads` 没有独立发射点（它的判定内联在分类函数里），
但因为共用门被拦下，只要配置里写上 `threads` 它同样会被中和。

**两个独立的关卡，都要处理**（这是本次更新的完整封锁面）：

| 关卡 | 位置 | 作用 | 插件怎么处理 |
|---|---|---|---|
| ① 扫描判定 | `Pass::Retiring` → `Pass::Hard` → `ModScanResult.HardFlags` → `Refused` | 拒绝**加载** | 给 `Retiring` 挂前缀，按 `kind` 跳过 |
| ② 模组菜单拦截 | `ModLoader/ModEnableCheck` → `ModCapability.IsRefused(string)` | 声明了退休能力的模组在菜单里显示「declares capabilities mods can no longer use」且**无法启用** | 把静态开关 `ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES` 置 `false`（`IsRefused` 直接返回这个字段）；字段找不到时兜底 patch `static bool IsRefused(string)` |

版本更新后最坏情况：作者把能力名常量改了（manifest 协议会一起变），或者把共用门拆成多个。
前者会在日志里报「没找到 xx 的发射点」，后者会退回逐个 patch 发射点。

### 决定会被缓存，这是好消息

实测发现：**一次「干净」的扫描结果会被写进信任记录**（`mod-audit.log` 里 `trust=Match`），
只要模组的文件哈希和扫描器版本不变，后续启动就直接沿用、不再重扫。
所以插件只需要在「游戏更新后的第一次扫描」或「模组更新后的第一次扫描」时在场——
那一次被中和的扫描，就是永久放行这个构建版本的那一次。

反过来也意味着：**下次游戏或模组更新时必须让插件在场**，否则重新扫描又会按原版规则拒掉。

### 安装

```powershell
pwsh -NoProfile -File scripts\install_bepinex_scanguard.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Probably Stolen"
```

脚本会：下载/解压 BepInEx 5.4.23.6 x64 到 `scripts/tools/bepinex/`；把 `winhttp.dll`、`doorstop_config.ini`、
`.doorstop_version`、`BepInEx\core\` 放进游戏根（已存在的文件默认跳过，`-Force` 覆盖）；编译并放置
`BepInEx\plugins\ScanGuard\ScanGuard.dll`。

**它不碰** `Probably Stolen_Data\Managed\Assembly-CSharp.dll`，也不碰 `Mods\`。

### 配置

`<游戏目录>\BepInEx\config\local.ps.scanguard.cfg`：

| 键 | 默认 | 说明 |
|---|---|---|
| `1.General.NeutralizeCapabilities` | `reflection-external, native, dynamic-code, threads` | 要中和的能力，逗号分隔。默认就是 `ModCapability.Retiring` 的全集（本次更新退休的四项）。想收回某几项就从这里删 |
| `1.General.ClearUnscannableSwitch` | `true` | 把名字含 `REFUSE` 的静态 bool 开关置 `false`。**不要关**：它同时决定模组菜单里那个「声明了不能再用的能力」的拦截 |
| `1.General.ForceRefusedFalse` | `false` | 暴力模式：`Refused` 恒为 false，会连 `stealer-strings` / `loader-target` 一起放过，只用于排查 |
| `2.Debug.Verbose` | `false` | 打印发现过程（发射点 → 判定门） |

想回到最小改动（只放开反射）：`NeutralizeCapabilities = reflection-external`。

### 0.46D 实测结果（本机，2026-12-12）

`BepInEx\LogOutput.log`（默认配置 = 四项全开）：

```
[Info   :   BepInEx] Running under Unity v2021.3.45.8976527
[Info   : ScanGuard] [ScanGuard] v1.0.0 启动，目标能力: reflection-external, native, dynamic-code, threads
[Info   : ScanGuard] [ScanGuard] 已挂判定门前缀: ModScanner+Pass::Retiring(String,String,String,Boolean,Boolean)（跳过: reflection-external, native, dynamic-code, threads）
[Info   : ScanGuard] [ScanGuard] 开关置 false: ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES
[Info   : ScanGuard] [ScanGuard] (Awake) 中和 1 处（共用判定门 ModScanner+Pass::Retiring(String,String,String,Boolean,Boolean)），置 false 的开关 1 个
[Message:   BepInEx] Chainloader startup complete
```

`Player.log`：`scan refused` 计数 **3 → 0**，`[ModLoader] Initialized:` 85 个。

| 模组 | 之前 | 之后 |
|---|---|---|
| Water Tower 1.0.3 | `scan refused (reflection-external: Assembly.GetType with a computed name ...)` | `[ModLoader] Initialized: Water Tower v1.0.3` ✅ |
| 多吉改键器 v1.2.3 | `scan refused (reflection-external: [HarmonyPatch] on UnityEngine.Input ...)` | 3/3 按键观测补丁已挂 ✅ |
| 深空音乐：可能是抑云 1.0.0 | `scan refused (threads: DangoMusic.KugouLogin.Start -> Thread..ctor)` | `[ModLoader] Initialized: 深空音乐：可能是抑云 v1.0.0` ✅ |

`mod-audit.log` 里同一条模组记录的前后对比（这是判定被持久化的直接证据）：

```
2026-12-11T16:22:45Z audit: watertower v1.0.3 ... trust=Changed note="游戏更新后的模组扫描检查未通过"
2026-12-12T04:02:18Z audit: watertower v1.0.3 ... running=True trust=Match
```

> 0.46D 里没有任何模组声明 `native` / `dynamic-code`，所以这两项在本机没有直接样本；
> 但四项走的是同一个判定门，`threads` 这一项实测通过即可覆盖。

### BepInEx 自带 Harmony 的版本冲突（装完必看）

装上 BepInEx 后，部分模组会在游戏里报：

```
[深空工业：模组拓展 | Module Forge : Maybe NVIDIA] Error:
MissingMethodException: Method not found: System.Reflection.FieldInfo HarmonyLib.AccessTools.Field(string)
[ModLoader]   Init failed: 深空工业：模组拓展 | Module Forge : Maybe NVIDIA v0.23.8
```

**这不是扫描器的问题，是两份 Harmony 抢同一个程序集名。**

| | 版本 | `AccessTools` 方法数 | `Field(string)` / `Property(string)` | `HarmonyLib.Tools.Logger` |
|---|---|---|---|---|
| 游戏自带 `Probably Stolen_Data\Managed\0Harmony.dll` | asm **2.4.2.0**（代码更新） | 123 | **有** | 无 |
| BepInEx `BepInEx\core\0Harmony.dll` | **2.9.0.0** | 90 | **没有** | 有 |

模组是照着游戏自带那份编译的；BepInEx 的 preloader 会先把自己的 `0Harmony` 加载进来，
占住 `0Harmony` 这个简单名（版本号不参与 Mono 的绑定判断），模组于是绑到 2.9 上，
调 `AccessTools.Field("Type:member")` 就找不到方法。

反证（都实测过）：

- 把 ScanGuard 插件停掉再启动，报错**照样出现**（5 次）→ 不是我们的插件引起的；
- 装 BepInEx 之前的 `GameLog_2026-12-0*.txt`（12-03 ~ 12-09）里这个报错**一次都没有** → 是装 BepInEx 引进来的。

为什么不能直接把 `core\0Harmony.dll` 换成游戏那份 2.4.2：它没有 `HarmonyLib.Tools.Logger`，
而 `BepInEx.dll` 引用着它，换过去有把 BepInEx 自己搞崩的风险。

所以用 [`tools/HarmonyShim/`](tools/HarmonyShim/) 往 2.9 里**新增**这两个字符串重载（不删不改原有内容）：

```powershell
HarmonyShim.dll --game-dir "<游戏目录>"            # 打补丁（自动备份 .orig-<时间戳>）
HarmonyShim.dll --game-dir "<游戏目录>" --verify    # 只读检查
HarmonyShim.dll --game-dir "<游戏目录>" --self-test # 加载补丁后的程序集，实测调用新方法
HarmonyShim.dll --game-dir "<游戏目录>" --restore   # 还原
```

语义：`"Namespace.Type:member"`，没有冒号时退回最后一个 `.` 当分隔符；
实现只调用 2.9 已有的 `TypeByName` + `Field(Type,string)` / `Property(Type,string)`。

`scripts/install_bepinex_scanguard.ps1` 已经把这步串进去了，重装时会自动重打。
（0.46D 实测：修完 `AccessTools.Field(string)` 报错 0 次，Module Forge `Initialized v0.23.8`。）

### 编译

```powershell
& "$Repo\scripts\tools\dotnet\dotnet.exe" build `
    "$Repo\mods\reflection-unlock\bepinex\ScanGuard\ScanGuard.csproj" -c Release `
    -p:GameDir="D:\SteamLibrary\steamapps\common\Probably Stolen"
```

`netstandard2.1`（本机离线 NuGet 里没有 `NETStandard.Library 2.0.3`；游戏自带的 Mono + netstandard 2.1 能跑）。

### 卸载

删掉 `<游戏目录>\winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`BepInEx\` 四个东西即可，
游戏回到原版状态（`Assembly-CSharp.dll` 一个字节都没动过）。

---

## 3. 方案 ②：离线 IL 补丁工具（无 BepInEx 时的退路）

`tools/ReflectionUnlock.Patcher/`，直接复用游戏自带的 `DseCecil.dll`。

```powershell
ReflectionUnlock.Patcher.dll --game-dir "<游戏目录>" --verify              # 只读查看
ReflectionUnlock.Patcher.dll --game-dir "<游戏目录>" --mode reflection     # 只放开 reflection-external
ReflectionUnlock.Patcher.dll --game-dir "<游戏目录>" --mode unscannable    # 一次性放开 4 项
ReflectionUnlock.Patcher.dll --game-dir "<游戏目录>" --restore             # 用备份还原
```

`reflection` 模式把 `Pass::ReflectionExternal` 的方法体改写成 `Capability("reflection-external", location, target)`；
`unscannable` 模式把 `ModScanner::.cctor` 的 `ldc.i4.1` 改成 `ldc.i4.0`。改前自动备份
`Assembly-CSharp.dll.bak-<时间戳>`、写盘后回读校验、`--dry-run` 只看不写。

> 这条路每次游戏更新都要重跑一次（`--verify` 会告诉你状态），所以只在装不了 BepInEx 时用。

---

## 4. 方案 ③：游戏内 `IMod` 探针模组

`ReflectionUnlock.dll`（`ID=reflection_unlock`），不做解锁，只提供：

1. **能力探针**：启动时实测能否反射到系统/引擎内部，报告写到
   `%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\reflection_unlock\probe.txt`。
2. **`ReflectionBridge`**（[`src/ReflectionBridge.cs`](src/ReflectionBridge.cs)）：可整文件拷到别的模组工程里用的
   反射访问层——类型/成员按字符串缓存、`Delegate.CreateDelegate` 绑定替代 `MethodInfo.Invoke`：

   ```csharp
   var t  = ReflectionBridge.Find("UnityEngine.Object, UnityEngine.CoreModule");
   var f  = ReflectionBridge.Field(t, "m_CachedPtr");
   var m  = ReflectionBridge.Method(t, "CompareBaseObjects");
   var fn = ReflectionBridge.Bind<Func<object, object, bool>>(m);
   var o  = ReflectionBridge.NewUninitialized(typeof(SomeType));
   ```

注意：它自身就用了 `GetMethod` / `Invoke`，所以**没解锁时它也会被拒载**——可以当"解锁到底生效没有"的对照实验。

```powershell
& "$Repo\scripts\tools\dotnet\dotnet.exe" build `
    "$Repo\mods\reflection-unlock\ReflectionUnlock.csproj" -c Release -p:GameDir="<游戏目录>"
```

---

## 5. 风险

- 解锁 `reflection-external` 等于允许模组反射进 `UnityEngine` / `System` / `Mono` 内部——只在你信任
  本地 `Mods\` 和创意工坊订阅内容的前提下用。
- `native` / `dynamic-code` / `threads` 默认**不**放开；`ClearUnscannableSwitch` 会一次性放开全部四项。
- `GuardTypes` 等其它 Hard 判定（`stealer-strings`、`unpatch-all`、`payload-file`、`loader-target`、
  `process-start`）不受影响，仍然照常拦截（除非开 `ForceRefusedFalse`）。
- 不要在联机/上传创意工坊的场景里用。
