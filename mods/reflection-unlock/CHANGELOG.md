# Changelog

## 工具：HarmonyShim（修 BepInEx 自带 Harmony 的版本冲突）

- 现象：装 BepInEx 后 `Module Forge` / `MachineFurnace` 等模组报
  `MissingMethodException: Method not found: ... AccessTools.Field(string)`，`Init failed`。
- 原因：游戏自带 `Managed\0Harmony.dll` 是 asm 2.4.2.0（有 `AccessTools.Field(string)`/`Property(string)`），
  BepInEx 的 `core\0Harmony.dll` 是 2.9.0.0（没有）；BepInEx 先加载并占住程序集名，模组绑错版本。
- 处理：`tools/HarmonyShim` 往 2.9 里新增这两个字符串重载（只新增，语义 `Type:member`，无冒号退回最后一个 `.`），
  支持 `--verify` / `--self-test` / `--restore`，自动备份 `.orig-<时间戳>`；安装脚本已串入该步骤。
- 0.46D 实测：报错 0 次，Module Forge `Initialized v0.23.8`。

## 1.1.0（放开全部四项）

- 默认配置改为放开 `ModCapability.Retiring` 全集：`reflection-external, native, dynamic-code, threads`。
- `ClearUnscannableSwitch` 默认改为 `true`：它同时决定 `ModCapability.IsRefused`，也就是模组菜单里
  「declares capabilities mods can no longer use」那道拦截；关着它，声明了退休能力的模组在 UI 里仍无法启用。
- 新增兜底：开关字段找不到时，按签名 `static bool IsRefused(string)` patch 能力检查函数。
- 0.46D 实测：`scan refused` 3 → 0（Water Tower / 多吉改键器 / 深空音乐：可能是抑云 全部恢复加载）；
  并从 `mod-audit.log` 确认判定结果按「模组哈希 + 扫描器版本」持久化，一次干净扫描即永久放行该构建。

## 1.0.0（BepInEx 插件 ScanGuard）

- 新增 `bepinex/ScanGuard/`：BepInEx 5 插件，运行时中和扫描器的能力判定门，**不改任何游戏文件**。
- 定位方式不写死类型名/方法名：能力发射点用「`ldarg.0 + ldstr "<capability>"` 开头且返回 void」识别，
  共用判定门用「所有发射点尾部 call 的同一目标」识别（0.46D 命中 `ModScanner/Pass::Retiring`）。
- 配置项：`NeutralizeCapabilities`（默认 `reflection-external`）、`ClearUnscannableSwitch`、`ForceRefusedFalse`、`Verbose`。
- `scripts/install_bepinex_scanguard.ps1`：一键下载 BepInEx 5.4.23.6 x64、部署运行时、编译并安装插件。
- 0.46D 实测：Water Tower 1.0.3 与 多吉改键器 v1.2.3 恢复加载；`threads`（深空音乐）默认仍拒，可配置放开。

## 0.1.0

- 首个版本。
- `tools/ReflectionUnlock.Patcher`：离线 IL 补丁工具，支持 `--mode reflection`（只放开 `reflection-external`）、
  `--mode unscannable`（关闭 `REFUSE_UNSCANNABLE_CAPABILITIES`）、`--verify`、`--dry-run`、`--restore`，
  自动备份并在写盘后回读校验。
- `ReflectionUnlock.dll`：`IMod` 模组，启动时跑 5 项能力探针并写入 `ModData/reflection_unlock/probe.txt`；
  附带可复用的 `ReflectionBridge` 反射访问层（类型/成员解析缓存 + 委托绑定）。
- 逆向记录：0.46D 的拒绝链为 `Pass::ReflectionExternal → Pass::Retiring →
  (ModCapability.Retiring ∩ ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES) → Pass::Hard →
  ModScanResult.Refused → ModLoader/TrustGate`；`manifest.xml` 里声明 capability 已不能豁免。
