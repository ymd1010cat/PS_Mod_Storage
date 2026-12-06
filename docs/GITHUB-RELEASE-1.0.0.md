# MachineRealtime 1.0.0

《深空当铺：可能是偷的》(Probably Stolen 0.46D, Mono) 的 Mod：把原本"只在过夜结算时工作"的机器改成
**白天持续实时推进**，并在物品 tooltip 上显示实时进度条。

> 使用游戏自带原生 ModLoader（`IMod` + `manifest.xml`），**不需要 MelonLoader / EZapi**。

## 安装

**方式一：Steam 创意工坊**（推荐）

- 工坊页面：<https://steamcommunity.com/sharedfiles/filedetails/?id=3847366527>
- 订阅后由游戏自动加载。

**方式二：手动安装**

1. 下载本 Release 附件 `machine_realtime-1.0.0.zip`；
2. 解压到 `<游戏目录>\Mods\machine_realtime\`（最终结构：`manifest.xml` 与 `MachineRealtime.dll` 同级）；
3. 启动游戏 → Mods 面板 → 找到「机器实时运转 | Realtime Machines」→ Review / Approve / Enable；
4. **重启游戏**后载入存档。

## 功能

- **实时推进**：每 `secondsPerCycle`（默认 60 秒，ModConfig 可调 5~900）重放一次原版
  `onCycleEndSlotItemFunc`，产出/耗料/配方全部走原版逻辑。
- **过夜不双产出**：`OnGoingSleepEarly/Late` 时临时摘除/还原已接管机器的夜间回调；夜间暂停、进度保留。
- **电力门控（gateOnly，不扣电）**：机器开关 → 能源转换器（转换器服务 + 店铺电源）→
  机器电池门（`CanPower`）→ 店铺电网；没电显示具体原因并暂停，恢复后继续。
- **材料感知**：没料显示"等待原料"，不再假走进度条；放料后从完整周期开始计时。
- **Tooltip**：运行中（绿）/ 等待原料（黄）/ 已暂停：原因（红）/ 输出槽已满（橙）/ 未知状态（灰）
  + 进度条 + `进度: 45% (6s)`。
- **默认机器**：打印机、解序器、蒸发器、水分收集器、净水器、熔炉。
  `vending_machine` 默认关闭（其周期回调是真实售卖结算，开启前请自行确认）。

## 兼容性 / 已知限制

- 游戏版本：0.46D（Mono 构建）。
- 白天只做电力门控，不模拟原版电费扣费（电费仍按原版过夜结算）。
- 能源转换器路径按"转换器服务 + 店铺电源"判定，不模拟原版白天的现金扣费。
- 存档兼容：状态只写入 `MR_*` 自定义标签，卸载 Mod 后原版会忽略；已测试停用/重装/切档/卸载读档。

## 变更

- 首个正式版本，详见 [`CHANGELOG.md`](https://github.com/ymd1010cat/PS_Mod_Storage/blob/main/CHANGELOG.md)。

## 构建信息

- 目标框架：`netstandard2.1`
- DLL：`MachineRealtime.dll`（65,536 B，SHA256 `A0DD48244BF3648F5CE5AD51C089BE23FBA3D8747D9D5F6A8DEDFF3AAC3EE4F9`）
- 源码与构建说明：<https://github.com/ymd1010cat/PS_Mod_Storage>

## 致谢 / AI 披露

本项目由人类开发者主导，深度使用 AI（dsh）辅助架构设计与代码生成，详见
[`AI_USAGE.md`](https://github.com/ymd1010cat/PS_Mod_Storage/blob/main/AI_USAGE.md)。
