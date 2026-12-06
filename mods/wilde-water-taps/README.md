# 王尔德水龙头升级树 | Wilde Water Taps

给王尔德（Wilde）的网络升级加入一条水龙头升级链：

```
铁锈水 RUSTWATER_TAP（原版） → 幽灵水（常规选项卡，400）
                                 → 基础水（常规选项卡，600）
                                     → 优质水（高级选项卡，1500，默认关闭）
                                         → 纯水（高级选项卡，4000，默认关闭）
```

- **幽灵水**：恒注册，放在**常规升级列表**，前置 = 原版 `RUSTWATER_TAP`。
- **基础水**：恒注册，放在**常规升级列表**，前置 = 幽灵水。
- **优质水 / 纯水**：放在**高级选项卡**（购买店铺后才会出现），默认**不注册**，
  需要在 `config.json` 里把 `enable_premium_water` 改为 `true` 并重新启动游戏。
- 前置不满足时，原版 UI 会**明牌展示升级卡**、显示缺少的前置、并隐藏购买按钮——无需额外代码。

## 每日水质

每日水质由 Harmony **Postfix `StoreStation.StartDay`** 改写：

| 已解锁最高等级 | `todayRustwaterPurity` 范围 | 档位 |
|---|---|---|
| 无（只有原版铁锈水） | 9000–9150（原版，不动） | 铁锈水 |
| 幽灵水 | 9600–9699 | 幽灵水 96%–96.99% |
| 基础水 | 9800–9899 | 基础水 98%–98.99% |
| 优质水 | 9900–9989 | 优质水 99%–99.89% |
| 纯水 | 9990–10000 | 纯水 99.9%+ |

**防御**：如果玩家连原版 `RUSTWATER_TAP` 都没解锁（此时原版水龙头走 `todayGutterflowPurity`），
补丁直接放行，**绝不修改 `todayGutterflowPurity`**，避免前期未升级就产出高质量水。

升级解锁当天会立即按新等级刷新一次当天水质（无需等到第二天）。

## 配置文件 `config.json`

```json
{
  "enable_premium_water": false,
  "ghost_cost": 400,
  "basic_cost": 600,
  "high_cost": 1500,
  "pure_cost": 4000
}
```

- `enable_premium_water`：默认 `false`；改为 `true` 后重新启动游戏，优质水/纯水才会注册进高级选项卡。
- 价格可调（>0 生效）。
- 修改配置后需要**重启游戏**（模组注册发生在启动时）。

## 安装

把 `WildeWaterTaps.dll`、`manifest.xml`、`config.json`、`Localization\` 放到
`<游戏目录>\Mods\wilde_water_taps\`，启动游戏 → Mods 面板 Approve / Enable → 重启。

## 兼容性 / 设计边界

- 只做**数值替换**（`todayRustwaterPurity`），不干涉原版结算逻辑；
  因此高水质对卡特尔纯度需求等玩法的连锁便利是"玩家应得"的，不额外加限制。
- 直接复用原版 API：`ModHelper.AddNetworkUpgrade` / `ModHelper.SetNetworkTabLabel` / `ModHelper.IsNetworkUpgradeUnlocked`。
- 仅兼容 Probably Stolen 0.46D；游戏更新后若 `StoreStation.StartDay` 改名需同步更新补丁。
