# 假券改标 | Counterfeit Stamp Relabel

把**假食品券**用**标签打印机（labeler，蓝色 labeler_blue 同理）**当作目标使用，
模组会把它「改标」成看起来像真券的样子，
之后就能按**真食品券价格**卖给顾客；但卖假货有代价：

- **每次卖出已改标的假券**：必定增加犯罪金额（`SecData.CommitCrime(FRAUD, 售价)`）；
- **有概率被顾客识破**（`discovery_chance_percent`）：识破时降低该顾客所属势力（或 `fallback_faction`）声望；
- 没有经过标签打印机改标的假券：保持原版行为（不会被本模组当作真券结算）。

## 机制

- 用标签打印机对食品券使用（`LabelerHelper.OnTargetItem`）时检查：
  - 是 `food_stamp` 且是假券（`CATEGORY_GENUINE_STAMP` 下非 `realGenuine`，或带 `STAMP_*_ISSUE`）；
  - 读取 `STAMP_AMOUNT`，调用 `InsStampHelper.SetGenuine(item, amount)` 重写标签/面值/价格；
  - 把假券特征替换为 `ItemFeatureList.StampFakeAuthenticity()`（`fakeGenuine`：看起来真、实际假）；
  - 打上 `SF_RELABELED_STAMP` 标签，避免重复改标。
- 改标后的券**不可兑换**：`GameItem.ActivateSlotItem` 被前缀拦截（`CommissaryData` 的兑换只检查 `FOOD_STAMP_TAG`）。

卖出改标券时，`StoreClient.OnItemBought` 前缀会做结算：

- 必定记一笔 `FRAUD` 犯罪（金额 = 实际售价）；
- 按概率（默认 25%）触发识破：`StoreReputation.ModReputation(faction, -reputation_loss, true)`。

## 配置 `config.json`

```json
{
  "enable": true,
  "discovery_chance_percent": 25,
  "reputation_loss": 10,
  "fallback_faction": "FACTION_LOWER_LEVEL",
  "crime_id": "FRAUD"
}
```

- `discovery_chance_percent`：0–100，0 = 永不被识破；
- `reputation_loss`：识破时扣的声望；
- `fallback_faction`：顾客没有有效势力时使用的势力 ID；
- `crime_id`：写入 SecData 的犯罪类型（默认 `FRAUD`）。

## 安装

把 `StampForgery.dll`、`manifest.xml`、`config.json` 放到
`<游戏目录>\Mods\stamp_forgery\`，启动游戏 → Mods 面板 Approve / Enable → 重启。

## 日志

`Player.log` 搜 `[StampForgery]`：
- `relabeled fake stamp (amount=...)`：改标成功；
- `fake stamp sold undetected` / `customer discovered fake stamp`：售出结算结果。

## 兼容性

- 仅兼容 Probably Stolen 0.46D；
- 依赖游戏公开的 `InsStampHelper` / `SecData` / `StoreReputation` API；
- 如果其它模组也修改食品券/印章逻辑，可能出现冲突（可把 `enable` 设为 false 关闭）。
