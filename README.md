# PS_Mod_Storage

此仓库储存《深空当铺：可能是偷的》（Probably Stolen，0.46D）的模组工程。**一个项目一个目录**（统一放在 `mods/` 下），
仓库根目录只放仓库自身的东西（本文件、`LICENSE`、`AI_USAGE.md`、`docs/`、`dist/`、`scripts/`）。

游戏使用**自带原生 ModLoader**（`IMod` + `manifest.xml`），不需要 MelonLoader / EZapi。

## 项目

| 目录 | 说明 |
|---|---|
| [`mods/machine-realtime/`](mods/machine-realtime/) | 机器实时运转（Realtime Machines）：把原本只在过夜结算时工作的机器改为白天持续实时推进，tooltip 显示原版风格实时进度条；过夜不双产出、电力门控（电池/能源转换器/店铺电网）、没电显示原因并暂停、1.1.0 起自动接管其它 Mod 机器；1.2 默认周期 300s，机器窗口按机器暂停/恢复，周期随难度与效率词条自动换算。工坊已发布 1.1.0（item id `3847366527`），1.2 开发中。该目录自带 `README.md`。 |
| [`mods/wilde-water-taps/`](mods/wilde-water-taps/) | 王尔德水龙头升级树：铁锈水（原版）→ 幽灵水 → 基础水 → 优质水 → 纯水；后两者放在高级选项卡（购买店铺后出现）且默认关闭。升级通过 `ModHelper.AddNetworkUpgrade` 注册、前置链由原版 UI 拦截；每日水龙头水质由 Harmony Postfix `StoreStation.StartDay` 按最高已解锁等级改写（9600–9699 / 9800–9899 / 9900–9989 / 9990–10000），未解锁铁锈水时直接放行。`config.json` 控制高级水开关与四项价格。该目录自带 `README.md`。 |
| [`mods/wilde-dossier-expansion/`](mods/wilde-dossier-expansion/) | 王尔德档案箱扩容：在原版 `DOSSIER_UPGRADE`（17×10）之上再加三档档案箱（dossier）容量——扩容 I（20×12，常规 tab，800）→ 扩容 II（24×14，高级 tab，2000）→ 扩容 III（28×16，高级 tab，5000）。复用 `GameGridInventory.SetShape` 只扩建不转移物品，并拦截原版读档时把档案箱重置回 17×10 的缩容逻辑；`config.json` 可一键关闭。该目录自带 `README.md`。 |
| [`mods/commissary-mixed-pay/`](mods/commissary-mixed-pay/) | 配给站混合支付（Commissary Mixed Pay）：让 配给站 支持现金/信用点混合结算，含交易记录、通知与本地化；工坊资料见 [`docs/workshop-commissary/`](docs/workshop-commissary/)。该目录自带 `README.md` 与 `CHANGELOG.md`。 |
| [`mods/ps-devtools/`](mods/ps-devtools/) | 自用开发调试命令桥：文件命令（`return_to_store` / `skip_night` / `status`）+ F7 强制回店 + F9 调试按钮；不对外发布。该目录自带 `README.md`。 |

## 约定

- **新增项目**：在 `mods/` 下建立与项目同名的目录（`mods/<mod_id>/`），把项目文件整体放进去；
  `manifest.xml` 的 `ID` 与目录名保持一致（游戏按 `<游戏根>\Mods\<mod_id>\` 加载）。
- 只提交**程序本体**（源码、脚本、文档、本地化 CSV、配置、构建产物、测试）；不提交游戏运行时与存档
  （`Probably Stolen_Data`、`save_*.es3`、`Player.log`、`ModData`）、本地 SDK / NuGet 缓存
  （`scripts/tools/dotnet/`、`.dotnet-home/`、`.nuget-packages/` 等）。
- 每个项目的构建、部署、测试与验收命令都**从它自己的目录或仓库脚本运行**；游戏目录通过
  `-GameDir "<游戏目录>"` 参数或 `PS_GAME_DIR` 环境变量传入。
- 对外发布的项目必须自带 `README.md` 与 `CHANGELOG.md`；工坊 content **不含** README/CHANGELOG
  （1.2 起，见 [`docs/RELEASE-CHECKLIST.md`](docs/RELEASE-CHECKLIST.md)）。
- 目标游戏版本固定为 **Probably Stolen 0.46D（Mono）**；游戏更新后需重新验证兼容性。

## 构建与部署

仓库不包含 .NET SDK（体积大）。首次构建前先拉取便携 SDK：

```powershell
python scripts/tools/fetch_dotnet_sdk.py
```

| 项目 | 命令 | 产物 / 部署位置 |
|---|---|---|
| machine-realtime | `pwsh -NoProfile -File scripts/build_mod.ps1 -GameDir "<游戏目录>"` | `MachineRealtime.dll` → `<游戏目录>\Mods\machine_realtime\`（脚本自动部署） |
| wilde-water-taps | `"<仓库根>\scripts\tools\dotnet\dotnet.exe" build mods\wilde-water-taps\WildeWaterTaps.csproj -c Release -p:GameDir="<游戏目录>"` | `WildeWaterTaps.dll` + `manifest.xml` + `config.json` + `Localization\` → `<游戏目录>\Mods\wilde_water_taps\`（csproj 自带 Install target） |
| wilde-dossier-expansion | `"<仓库根>\scripts\tools\dotnet\dotnet.exe" build mods\wilde-dossier-expansion\WildeDossierExpansion.csproj -c Release -p:GameDir="<游戏目录>"` | `WildeDossierExpansion.dll` + `manifest.xml` + `config.json` + `Localization\` → `<游戏目录>\Mods\wilde_dossier_expansion\`（csproj 自带 Install target） |
| commissary-mixed-pay | `pwsh -NoProfile -File scripts/build_commissary_mod.ps1 -GameDir "<游戏目录>"` | `CommissaryMixedPay.dll` → `<游戏目录>\Mods\commissary_mixed_pay\`；工坊打包用 `scripts/package_commissary_mod.ps1` |
| ps-devtools | `"<仓库根>\scripts\tools\dotnet\dotnet.exe" build mods\ps-devtools\PSDevTools.csproj -c Release -p:GameDir="<游戏目录>"` | 手动把 `PSDevTools.dll` + `manifest.xml` + `README.md` 放入 `<游戏目录>\Mods\ps_devtools\` |

- 游戏运行时 DLL 被占用无法覆盖：先退出游戏，或用 `scripts/deploy_when_closed.ps1` 等在游戏关闭后自动部署。
- 各构建脚本会自动使用仓库内的 vendored .NET SDK 与离线 NuGet 配置。

## 发布

- **Steam 创意工坊**：由 `steamcmd` 手动上传（vdf 与说明见 `docs/WORKSHOP.md`、`docs/RELEASE-CHECKLIST.md`），
  content 目录由 `dist/workshop/` 生成。
- **GitHub Release**：发布说明模板见 `docs/GITHUB-RELEASE-*.md`；附件为各项目的手动安装 zip。
- CI：本仓库**没有 CI**，构建、部署与上传均在本地执行（Windows + PowerShell）。

## AI 使用声明

本项目由人类开发者主导，深度使用 AI（dsh / DeepSeek Harness）辅助架构设计与代码生成。
详情见 [`AI_USAGE.md`](AI_USAGE.md)。

## 许可证

本仓库以 **MIT** 许可证发布，详见 [`LICENSE`](LICENSE)。
