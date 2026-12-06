# PS-MachineRealtime

《深空当铺：可能是偷的》(Probably Stolen) 的 Mod：把原本"只在过夜结算时工作"的机器改成**白天持续实时推进**，
并在物品 tooltip 上显示原版风格的实时进度条。

- 游戏版本：**0.46D**（Mono 构建）
- 加载方式：游戏**自带原生 ModLoader**（`IMod` + `manifest.xml`），**不需要 MelonLoader / EZapi**
- 当前版本：**1.2.0**（默认周期 300s；机器窗口按机器暂停/恢复；1.1.0 自动兼容其它 Mod 机器）
- 当前状态：**P0 + P1 + P2 实机验收全部通过**（过夜双产出/稳定性/存档兼容/机器功能/UI/电力语义/极端参数/卸载重装/切档）；1.2.0 开发中

## 下载

- **GitHub Release**：<https://github.com/ymd1010cat/PS-MachineRealtime/releases/tag/v1.0.0>
  （附件 `machine_realtime-1.0.0.zip` 为手动安装包）
- **Steam 创意工坊**：<https://steamcommunity.com/sharedfiles/filedetails/?id=3847366527>
  （已通过审核，可直接订阅，游戏自动加载）
- **手动安装**：解压 `machine_realtime-1.0.0.zip` 到 `<游戏目录>\Mods\machine_realtime\`；
  或构建后把 `mods/machine-realtime/` 内容复制到该目录。

## AI-Assisted Development

本项目由人类开发者主导，深度使用了 AI（dsh）辅助进行架构设计与代码生成。详情请参阅 [AI_USAGE.md](AI_USAGE.md)。

## 功能

- **实时推进**：每 `seconds_per_cycle`（默认 60 秒）重放一次该机器的原版 `onCycleEndSlotItemFunc`——
  产出/耗料/配方全部走原版代码，不重写生产逻辑。
- **过夜不双产出**：`ModHook.OnGoingSleepEarly/Late` 时临时摘除/还原已接管机器的夜间回调；夜间暂停、进度保留。
- **电力门控（gateOnly，不扣电）**：机器开关 → 能源转换器（转换器服务 + 店铺电源）或
  电池槽（`CanPower`）/店铺电网 → 通过后才检查原料 → 才开工。没电显示"已暂停（原因）"，恢复后继续。
- **即时启动**：进度型机器（打印机/解序器）一旦 chip/材料满足启动条件，下一帧就调用原版回调启动，不等周期。
- **Tooltip UI**：`ModHook.OnCreateTooltipLate` + 原版 `RichTextBuilder.AddProgressBar`，
  显示状态（运行中/等待原料/已暂停：原因/未知状态）+ 20 格进度条 + `进度: 45% (6s)`；异常状态降级为"未知状态"，绝不影响游戏。
- **可配置**：Mods 面板（ModConfig）可调"实时进度一圈秒数"、开关驱动/UI；`Content/machines.json` 控制机器白名单与单机参数。

## 目录结构

```
mods/machine-realtime/          Mod 工程（manifest.xml / .csproj / src / Content / Localization / README）
docs/IMPLEMENTATION_PLAN.md     实现计划与里程碑（含踩坑记录）
docs/BUG-RISK-LIST.md           恶性 Bug 潜在风险清单（测试用，仅内部开发参考）
scripts/                        构建、部署与发布辅助脚本
```

## 构建

仓库不包含 .NET SDK（体积大）。首次构建前先拉取便携 SDK：

```powershell
python scripts/tools/fetch_dotnet_sdk.py
```

然后一键构建并部署到游戏 `Mods\machine_realtime\`：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build_mod.ps1 -GameDir "<你的Steam库>\steamapps\common\Probably Stolen"
```

- 构建产物：`mods/machine-realtime/bin/Release/MachineRealtime.dll`
- 游戏目录：优先用 `-GameDir` 参数；不传时读取环境变量 `PS_GAME_DIR`（都未设置会直接报错提示）
- 游戏运行时 DLL 被占用无法覆盖：可先退出游戏，或用 `scripts/deploy_when_closed.ps1` 等进程退出后自动部署

## 安装

1. 把 `mods/machine-realtime/` 部署到 `<游戏根>\Mods\machine_realtime\`（构建脚本会自动做）；
2. 启动游戏 → 打开游戏内 **Mods 面板** → 找到「机器实时运转 | Realtime Machines」→ Review / Approve / Enable；
3. **重启游戏**（启用只写 "restart required"），然后载入存档。

## 调试

- 调试控制台命令：`machine-realtime: status` / `force one cycle` / `toggle engine` / `dump machines` / `reload rules` / `restore night delegates`
- 日志：`Player.log` 中搜 `[MachineRealtime]`（`heartbeat` / `status` / `cycle fired` / `kickstart` / `tooltip ...`）
- 机器清单 dump：`%LocalLow%\Questing Goose Studio\Probably Stolen\ModData\machine_realtime\machine-dump.txt`

## 已知取舍

- M2 采用 **gateOnly**：白天实时推进只做电力门控、不额外扣电（电费仍按原版过夜结算）。
- 能源转换器路径按"转换器服务 + 店铺电源"门控，不模拟原版白天的现金扣费。
- `vending_machine` 默认关闭（它的周期回调是真实售卖结算，开启前请确认想要"持续售卖"）。

## Debug 测试开关（仅供 Debug 测试）

- ModConfig 的 **【Debug】关闭普通顾客生成**（默认关闭）：隔离顾客买卖对库存结算的干扰。
- 调试命令 **machine-realtime: skip night**：一键执行一次完整过夜结算。

> 详细说明见 [mods/machine-realtime/README.md](mods/machine-realtime/README.md)。
