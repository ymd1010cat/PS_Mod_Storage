# ModPinner | 模组钉死 + 框架条目注入

BepInEx 5 插件。做两件事，对应当初的两个诉求：

1. **把指定模组钉死**：不能从模组菜单关掉，也不能被加载器静默禁用；
2. **往模组列表里注入「框架条目」**：像 Forge / MCP 那样，把 BepInEx、HarmonyX、ScanGuard 这类
   框架显示成列表里的条目——**运行时注入，不创建任何占位模组文件夹**。

## 一、钉死（为什么光靠 `IsModEnabled` 不够）

0.46D 的相关实现（`Assembly-CSharp`）：

```
ModLoader.EnabledMods            static HashSet<string>        ← 真正的启用集合
ModLoader._modOrder              static List<string>            ← 持久化的顺序（ES3 key "modOrder"）
ModLoader.IsModEnabled(id)       → EnabledMods.Contains(id)
ModLoader.SetModEnabled(id, on)  → 改集合 + 改 _modOrder + ES3.Save + 标记需重启
ModLoader.DisableSilently(id)    ← 加载器自己出问题时静默关掉模组
ModLoader.CheckEnable(mod)       → ModEnableCheck.Refusal 非空则菜单里"无法启用"
```

调试过程中确认了两件事：
- **注册阶段判断"启用"用的是 `_modOrder`，不是 `IsModEnabled`**——所以只 patch `IsModEnabled` 没用；
- `LoadModOrder()` 会用 ES3 里的顺序**重建** `EnabledMods`，在它之前塞进去的东西会被覆盖。

所以最终挂 5 处：

| 位置 | 作用 |
|---|---|
| `get_EnabledMods()` 后缀 | 任何地方读启用集合，都先把钉住的补进去 |
| `LoadModOrder()` 后缀 | 重建之后**调用加载器自己的 `SetModEnabled(id, true)`**（同时改集合、顺序、落盘） |
| `IsModEnabled(string)` 后缀 | 钉住的一律 true |
| `SetModEnabled(string,bool)` 前缀 | 钉住的 ID 想关掉 → 整段跳过（不落盘、不提示重启） |
| `DisableSilently(string)` 前缀 | 加载器想静默禁用 → 拦下 |
| `CheckEnable(...)` 后缀 | 清掉 `Refusal` / `NeedsPrompt`，菜单里不会显示"无法启用" |

## 二、注入框架条目

在 `ModLoader.Start()` 之后（`Awake` 里的扫描/信任/资源加载都已跑完，不会再碰这些合成条目），
直接往 `ModLoader.Mods` 里 `Add` 一个合成的 `LoadedMod`：

```csharp
new LoadedMod {
    Manifest = new ModManifest { ID = "scanguard", Name = "ScanGuard (反射解锁)", ... },
    IsEnabled = true,
    Source = ModSource.Local,
    Fingerprint = new ModFingerprint { ManifestHash = "-", FolderHash = "-", Combined = "-" },
    LastScan = new ModScanResult(),
}
```

`Fingerprint.Combined` / `LastScan` 必须给，否则 `ModLoader.LogAudit()` 之类会 NPE。
`LoadedMod` 的构造函数本来就会初始化 `Textures/Sprites/Sounds/Localization/UnlistedDlls`，不用自己填。

注入的条目同时加进 `Pinned`，所以同样**无法关闭**。

## 为什么最后要挂 `get_Mods`

实测发现：**加载器每次重建 `ModLoader.mods`，我们注入的条目会被清掉** —— 面板建行时读到的
`Mods` 只剩 101 条（没有我们那三条）。所以真正的兜底是在 `ModLoader.get_Mods()` 的**出口**补齐：

```
[diag] PopulateLayoutList: Mods=104，面板建行=104，其中我们的=3
```

同时面板真正"逐行建列表"的方法是 `ModUIManager.PopulateLayoutList()`（`BuildListBlock` 只画外壳），
所以也在它前面补一次，并在 `ModLoader.Start` 之后主动重建一次面板。

停用路径确认过：面板的「直接停用」= `ModUIManager.ToggleSelectedMod()` → `ModLoader.SetModEnabled(id,false)`，
被本插件的 `SetModEnabled` 前缀拦下（日志会打「拦下对 'xxx' 的禁用请求（已钉死）」）。

## 配置

`BepInEx\config\local.ps.modpinner.cfg`：

```ini
[1.General]
Enabled = true
PinnedIds =                       # 默认空：不会去动你自己的模组
OnceDisableIds =                  # 一次性把列出的 ID 关掉，用完自动清空（撤销误开）
InjectFrameworkEntries = true
FrameworkEntries = bepinex:BepInEx:BepInEx Team:5.4.23.6:A plugin / modding framework for Unity Mono, IL2CPP and .NET framework games (XNA, FNA, MonoGame, etc.);harmonyx:HarmonyX:pardeike / BepInEx Team:2.9.0.0:A library for patching, replacing and decorating .NET and Mono methods during runtime.;scanguard:ScanGuard:ymd1010cat:1.1.0:一个用于重新放行reflection-external、native、dynamic-code、threads能力的插件
```

`FrameworkEntries` 格式 `id:显示名:作者:版本`（后两段可省略，省略时作者=`BepInEx / 本机`、版本=`1.0.0`），
分号分隔；改完重启生效。面板「作者 / 模组版本」两行直接取这两个字段。

## 实测（0.46D，2026-12-13）

```
[ModPinner] 钉死: machine_realtime, wilde_water_taps, wilde_dossier_expansion, ps_devtools, reflection_unlock, bepinex, harmonyx, scanguard
[ModPinner] 已挂 9/9 处补丁
[ModPinner] 把 'machine_realtime' 从 disabled 掰成 enabled（钉死）
[ModPinner] 把 'wilde_dossier_expansion' 从 disabled 掰成 enabled（钉死）
[ModPinner] 把 'wilde_water_taps' 从 disabled 掰成 enabled（钉死）
[ModPinner] 已注入框架条目: bepinex, harmonyx, scanguard（共 104 条模组记录）
```

101 个真实模组 + 3 条注入 = 104 条记录；进程存活，无崩溃。

## 注意

- 注入的是**展示条目**（`LoadedMod.Instance` 为空）：它们不跑代码，真正干活的是 BepInEx 插件。
  这就是 Forge/MCP 那种"框架自己也出现在列表里"的效果。
- 之前为了验证做过一个 `Mods/scanguard_presence/` 占位 IMod，已删除——现在完全靠运行时注入。
- 如果游戏内模组面板按 `Source` / `TrustState` 过滤而把注入条目藏起来，改这里就行（把 `Source`、
  `TrustState` 设成面板期望的值）。
