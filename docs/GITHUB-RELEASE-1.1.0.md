# MachineRealtime 1.1.0

把原本只在过夜结算时工作的机器改为**白天持续实时推进**，并在 tooltip 显示实时进度条。

> 使用游戏自带原生 ModLoader（`IMod` + `manifest.xml`），**不需要 MelonLoader / EZapi**。

## 本次更新

- **自动兼容其它 Mod 的机器（新）**：自动识别带 `machinery` 标签、且挂有夜间周期回调的机器并实时推进；
  - `autoExclude` 排除名单（默认排除售货机，支持结尾 `*` 通配）；
  - 用 `{ "id": "<identifier>", "enabled": false }` 可永久关闭某台机器；
  - 日志：`auto rule added: <id>`，`status` 中自动接管的机器带 `(auto)`。
- **三段周期重放**：一次实时周期按原版 EndNight 顺序重放 `Early → Normal → Late`。
- **无料判定改进**：自动接管的机器优先用自身状态标签判断是否推进，无料显示"等待原料"；
  读档后 2 秒快速探针刷新 UI，不需要手动插拔电池。
- 电池门：自动接管且有电池槽的机器，没插电池显示"供电不足（电池槽）"（`autoBatteryCheck` 可关）。

感谢工坊玩家「五角钱味道」提出兼容其它 Mod 机器的建议。

## 安装

- **Steam 创意工坊**：<https://steamcommunity.com/sharedfiles/filedetails/?id=3847366527>
- **手动安装**：下载 `machine_realtime-1.1.0.zip`，解压到 `<游戏目录>\Mods\machine_realtime\`；
- 启动游戏 → Mods 面板 Review / Approve / Enable → **重启游戏**。

## 已知问题

- 仅支持使用原版"夜间周期回调"工作模式的机器；使用自定义工作模式/状态机的机器可能无法实时工作
  （可能显示运行中但不推进，或不产出）——可在 `Content/machines.json` 的 `autoExclude` 排除，
  或把该 identifier 的 `enabled` 设为 `false`。
- 自动售货机默认不启用（回调是真实售卖结算）。
- 仅兼容 Probably Stolen 0.46D，游戏更新后可能失效。
- 与其它修改机器逻辑的 Mod 同时使用时可能产生交互差异。

## 构建信息

- DLL：`MachineRealtime.dll`（70,656 B）
- 源码：<https://github.com/ymd1010cat/PS_Mod_Storage>
- 完整变更：<https://github.com/ymd1010cat/PS_Mod_Storage/blob/main/CHANGELOG.md>

## AI 披露

本项目由人类开发者主导，深度使用 AI（dsh）辅助架构设计与代码生成，详见
[`AI_USAGE.md`](https://github.com/ymd1010cat/PS_Mod_Storage/blob/main/AI_USAGE.md)。
