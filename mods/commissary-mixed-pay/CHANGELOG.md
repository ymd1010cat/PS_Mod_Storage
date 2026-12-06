# Changelog

本 mod 采用语义化版本。日期为本地时间。

## 1.1.0 — 2026-12-05

配给站界面在「已兑换配给站票券」右侧显示信用点余额；同时把全部用词对齐游戏内的说法
（**配给站 = 票券**，**其他交易 = 信用点**）。

### 功能

- `CommissaryUIManager.RefreshUI` postfix：克隆票券那个 TMP 文本，向右偏移 24px，
  显示 `信用点：{余额}`；字体 / 字号 / 颜色继承原文本，纯只读，不改任何原版数值。
- 与混合支付共用总开关：关掉 `mixed_pay_enabled` 时不创建、不刷新该标签。
- 未新增配置项。

### 文案

- 全量去掉"配给站信用点 / 现金"的旧说法，统一为**票券 / 信用点**。
- 不足提示改为「票券与信用点不足：价格 {0}，票券 {1}，信用点 {2}」。

### 兼容

- 新增引用 `Unity.TextMeshPro` / `UnityEngine.UI`（游戏自带，仅编译期引用，不打包）。
- 不新增面板或按钮，只在票券文本旁挂一个只读文本。

## 1.0.0 — 2026-12-05

首个版本。配给站买东西时优先扣配给站票券，不足的部分按 1:1 用信用点补齐差额；
两者之和仍不足则拦截并提示。

### 功能

- **混合支付**：`Deficit = Price - Tickets`；信用点足够时扣 `Deficit` 并把票券补到 `Price`，
  之后交还原版 `CommissaryData.BuyItem` 执行它自己的扣票券、扣库存、发物品与音效。
- **前置门**：`CommissaryUIManager.CanBuy` 由"只看票券"改为"票券 + 信用点 >= 价格"，
  否则票券不足时点击会在 `BuyItem` 之前就被原版吞掉。
- **不足提示**：票券 + 信用点都不足时，用 `ReputationUIManager.Notify` 给出三值提示（0.5s 节流）；
  售罄仍与原版一致地静默。
- **防抖**：仅混合支付路径，同商品同帧去重 + 默认 100ms 窗口（`debounce_ms`，0~1000，0 = 关闭）；
  纯票券连买完全不受影响。
- **重入保护**：事务槽在 `BuyItem` Prefix 占用、Postfix/Finalizer 释放，覆盖原版整个方法体。
- **回滚**：原版未成交（被其它 prefix 拦下或异常发生在扣减之前）时，信用点与票券原样退回；
  只要原版扣过库存或票券已归零，就视为成交、绝不回滚。

### 红线（刻意的零接触）

- 不修改库存上限与每日/事件补货：`RestockTypes` / `HandleTypeRestock` / `HandleEventRestock` /
  `OnNewDay` / `maxStock` / `restockPerDay` 全部零引用。
- 不写 `StockCount`：库存 `-1` 始终由原版完成（编译产物经 Cecil 校验，对 `CommissaryItemData` 只有 `ldfld`）。
- 不改价格；货币只读写原版已有的 `redeemedCredit` 与 `playerCash`。

### 配置

| 键 | 默认 | 说明 |
|---|---|---|
| `mixed_pay_enabled` | 开 | 关闭后完全回到原版（只扣票券） |
| `debounce_ms` | 100 | 混合支付防抖窗口，0 = 关闭，范围 0~1000 |

### 验收

- **2026-12-05 实机通过**：纯票券、混合、纯信用点三条路径 + 存读档均正常。
  混合用例 `price=25 tickets=10 deficit=15` → 票券归 0、信用点 -15，与设计一致。
- 日志核对：`Harmony: 2 method(s) patched`；`blocked / rolled back / reentrant` 计数均为 0；
  2 个 locale、10 条本地化条目加载成功。
- 待补测：连点防抖、关闭开关的 A/B 对照。
