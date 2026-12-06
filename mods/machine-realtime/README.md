# 机器实时运转 / Realtime Machines

《深空当铺：可能是偷的》(Probably Stolen) **0.46D / Mono / 原生 ModLoader** Mod。

把原本"只在过夜结算时工作"的机器改成 **Minecraft 熔炉式持续实时推进**，并在 tooltip 显示实时进度条。

> 当前版本：**1.0.0**（P0/P1/P2 实机验收全部通过）
> 历史：M1 加载 + 机器清单 dump；M2 实时推进 + 过夜屏蔽 + 电力门控 + tooltip；M3/M4 多机器 + 状态 UI + 材料感知。

## 实时化做了什么（1.1.0）

1. **实时推进**：每帧累加 `Time.deltaTime`，每 `secondsPerCycle`（默认 **300 秒**，ModConfig 可调 5~900）执行一次该机器原版的
   `onCycleEnd{Early,Normal,Late}SlotItemFunc`（按原版 EndNight 顺序重放）—— 也就是把"过一夜做一次"改成"每 300 秒做一次"（可调），
   产出/耗料/配方全部走原版代码。
2. **批量兼容（1.1.0 新增）**：`autoCompatibility` 默认开启——自动扫描所有带 `machinery` 标签、且挂有夜间周期回调的机器
   （包括其它 Mod 添加的机器），自动纳管并实时推进；`autoExclude` 可排除（默认排除 `vending_machine`）。
   想永久关闭某台机器：在 `machines` 里加一条 `{ "id": "xxx", "enabled": false }`，显式规则优先于自动接管。
3. **过夜不双产出**：`ModHook.OnGoingSleepEarly` 时把已接管机器的三段 `onCycleEnd*` 临时摘掉，
   `OnGoingSleepLate` 再还原 → 过夜那次原版派发被跳过；关闭实时驱动时不再屏蔽（回到纯原版行为）。
4. **电力门控（只判断、不扣电）**：机器开关 → 能源转换器（转换器服务 + 店铺电源）→ 机器电池门
   （`MachineHelper.CanPower`，转换器不能绕过）→ 店铺电网。没电 = 暂停并显示原因，进度保留，来电继续。
5. **tooltip 进度条**：`ModHook.OnCreateTooltipLate` + 原版 `RichTextBuilder.AddProgressBar`，
   显示 运行中/等待原料/已暂停（原因）/未知状态/输出槽已满 + 进度百分比与剩余秒数。
6. **材料感知**：非进度型机器（熔炉等）用物品/标签签名判断有没有料，无料显示"等待原料"，不再假走进度条。
7. **状态持久化**：全部写在机器自己的 `TagSystem` 新标签里（`MR_ACC` / `MR_CYCLE` / `MR_PAUSED` /
   `MR_IDLE` / `MR_LAST_DAY`），随存档自动保存，不改原版字段、原版读不到也不影响。

## 配置

### 玩家设置（Mods 面板 → 本 mod → 齿轮）

| 设置项 | 默认 | 说明 |
|---|---|---|
| **实时进度一圈秒数**（`seconds_per_cycle`） | **60** | 进度条走完一个原版"过夜周期"所需的现实秒数，范围 5~900。**改动立即生效，无需重启**；想加速就调小（如 10）。 |
| 在机器 tooltip 显示实时进度条 | 开 | 关闭后不注入任何 UI 文本 |
| 载入存档后 dump 机器清单 | 开 | 调试用 |
| dump 时包含全部标签 / 每台最多标签数 | 开 / 120 | 调试用 |

优先级：`Content/machines.json` 里**单机** `secondsPerCycle`（>0）> ModConfig 的全局设置 > 内置默认 300。

### `Content/machines.json`

```jsonc
{
  "enabled": true,
  "secondsPerCycle": 60,        // JSON 全局值；会被 ModConfig 的"一圈秒数"覆盖
  "globalSpeed": 1.0,           // 全局倍率（调试用）
  "simulateNightContext": true, // 调原版回调时把 isNightCycle 置 true（模拟结算上下文）
  "updateStolenOnCycle": true,  // 与原版 EndNight 对齐：先 StolenHelper.UpdateStolenItem
  "catchUpOnNight": false,      // 过夜是否补一个周期（默认不补，夜里就是暂停）
  "batteryCheck": "auto",       // auto | always | never（电池槽检查策略）
  "autoCompatibility": true,    // 1.1.0：自动接管"machinery 标签 + 有夜间周期回调"的机器（含其它 Mod 机器）
  "autoBatteryCheck": true,     // 自动接管的机器：有电池槽但没插电池 → 视为没电暂停（没有电池槽的机器不受影响）
  "autoExclude": [ "vending_machine" ],  // 自动接管排除名单，支持结尾 * 通配
  "machines": [
    { "id": "printer", "enabled": true },   // 支持结尾 * 通配
    { "id": "furnace",  "enabled": true },
    { "id": "evaporator", "enabled": false } // 显式 enabled:false 优先于自动接管（持久化关闭）
  ]
}
```

- 改 JSON 后可用调试命令 `machine-realtime: reload rules` 立即生效，或重启游戏。
- 只想测试、不想等？用调试命令 `machine-realtime: force one cycle`（立即推进一次）。
- `autoCompatibility=true` 时，日志会出现 `auto rule added: <id> (...)`；想永久关闭某台自动接管的机器，
  在 `machines` 里加 `{ "id": "<identifier>", "enabled": false }` 即可（显式规则永远优先）。

## 调试控制台命令（Mods 面板 → 该 mod → Debug，或游戏内 Quantum Console）

| 命令 | 作用 |
|---|---|
| `machine-realtime: dump machines` | 重新生成 `machine-dump.txt`（机器清单，§A identifier / §B 候选 / §C 标签） |
| `machine-realtime: status` | 日志输出：规则、命中机器、累积进度、暂停原因、**未匹配的机器 id** |
| `machine-realtime: force one cycle` | 立即对全部命中机器执行一次原版周期（验收产出用） |
| `machine-realtime: toggle engine` | 开/关实时引擎（对比原版行为用） |
| `machine-realtime: restore night delegates` | 万一过夜异常，手动还原被摘掉的回调 |

## 安装 / 更新

1. 关闭游戏（DLL 被游戏占用时无法覆盖）。
2. 构建部署：`powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build_mod.ps1`（会自动拷进 `Mods\machine_realtime\`）。
3. 启动游戏 → Mods 面板 → 该 mod 会因指纹变化显示需重新批准 → Review/Approve/Enable → **重启游戏**。
4. 载入存档。日志应出现：
   ```
   [ModLoader] Initialized: 机器实时运转 | Realtime Machines v0.2.0-m2
   [MachineRealtime] rules loaded: N entr(ies), default 300s/cycle
   [MachineRealtime] realtime engine started
   [MachineRealtime] night guard: masked ...
   ```

## 兼容性与安全

- 不打包 `0Harmony` / `UnityEngine*` / `Assembly-CSharp`；`<Capabilities />` 为空。
- M2 只接管"配置里列出的机器"的**生产回调触发时机**，不修改任何原版方法（无 Harmony patch）。
- 电费仍是原版"过夜一次性结算"，M2 白天只做门控（这是已确认的 MVP 取舍）。
- 卸载/停用后存档仍可正常读取（只是多了几个原版不认识的标签）。

## M1 机器清单 dump（保留）

载入存档后仍会写：
`%LocalLow%\Questing Goose Studio\Probably Stolen\ModData\machine_realtime\machine-dump.txt`

- §A unique machine identifiers（真实 identifier）
- §B night-cycle machines with no realtime tick（可改造候选）
- §C per-machine detail（标签、电力、电池）

## 路线

- ✅ M1：骨架 + dump
- ✅ M2：打印机/熔炉实时化 + 过夜屏蔽 + 门控 + tooltip 进度条
- ✅ M3：更多机器（蒸发器/净水器/水分收集器/解序器/熔炉）；解序器/多工位兼容
- ✅ M4：状态 UI 四态 + 输出槽满提示 + 材料感知 + 电力门控细化
- ✅ **1.0.0：P0/P1/P2 实机验收全部通过，正式发布**
- 未来（未实现）：电力细账（按进度扣电）、飞船机器、机器窗口内独立进度条

## Debug 测试开关（仅供 Debug 测试）

> ⚠️ 以下功能**仅供 Debug / 破坏性测试**使用，正常游玩请保持关闭。

| 设置项 / 命令 | 说明 |
|---|---|
| ModConfig → **【Debug】关闭普通顾客生成**（`test_disable_customers`，默认 false） | 开启后 Harmony 拦截 `StoreClientManager.GenerateClient()`（开店时的顾客生成入口），不再生成普通顾客，避免顾客买卖干扰库存/过夜结算测试；日志会打 `TEST MODE: customer spawn skipped (#N)`。**测试完记得关掉**。 |
| 调试命令 `machine-realtime: skip night` | 直接调用 `PlayerStore.EndNight()` 执行一次完整过夜结算，省去回床睡觉。日志：`TEST: invoking PlayerStore.EndNight()` / `EndNight() returned OK`。 属于非常规调用，建议测试前存档备份。 |

注意：关闭顾客生成只影响"普通顾客生成"，不会修改任何存档字段；关闭该选项并重启后立即恢复正常。

## 本地化

- 内置 **简体中文（`zh.csv`）+ English（`en.csv`）** 两份 UI 字符串；
- 其他语言（游戏支持的 `fr/de/it/ja/ko/pl/ptbr/ru/es`）不做单独翻译，由加载器自动**回退到英文**，不会出现空 key/乱码；
- 如需新增语言：在 `Localization/` 放与游戏 locale code 同名的 CSV（如 `fr.csv`）即可，无需改代码。
  当前决定中英够用，暂不扩语言。
- 本项目以 **MIT** 开源：需要其它语言、或想改行为的，欢迎直接 fork 修改或提 PR，无需征求同意。

## 机器启停（机器窗口按钮）

- 打开任意机器窗口，标题栏有 **「暂停 / 恢复」** 按钮（原版 MachineryButton，不遮挡窗口控件）；
- 暂停是**按机器**的，状态写入机器标签 **`MR_MANUAL_PAUSED`**，**随存档保存、跟机器走**（卖机器/拆走时一起带走）；
- 暂停只影响这台机器的实时推进，不影响原版过夜结算；
- 可在 Mods 面板关闭「在机器窗口显示『暂停实时推进』按钮」；
- 1.2 起**已废弃全局键盘快捷键**（原空格暂停、`-`/`=` 调速），启停统一由机器窗口按钮控制。
