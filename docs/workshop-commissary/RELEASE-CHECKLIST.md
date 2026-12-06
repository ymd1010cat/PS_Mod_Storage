# 发布检查清单 — 配给站混合支付 1.0.0

> 状态：**已通过 Valve 版务批准并公开**（2026-12-05，<https://steamcommunity.com/sharedfiles/filedetails/?id=3850999909>）。
> 本地三条支付路径与存读档已实测；剩余功能验收见 §B。

## A. 上传前

- [x] 版本号一致：`manifest.xml` `<ModVersion>`、`ModInfo.Version`、`CHANGELOG.md` 均为 `1.0.0`
- [x] 作者：`ymd1010cat`
- [x] 目标游戏版本：`0.46D`（`manifest.xml` `<GameVersions>`）
- [x] `<Capabilities />` 为空；未打包 `0Harmony` / `UnityEngine*` / `Assembly-CSharp`
- [x] 只引用游戏自带 `0Harmony 2.4.2`（编译产物引用表已核对）
- [x] 描述：只写行为 / 设置 / 兼容性，不含原版缺陷说明，无外部链接（简中 + 繁中 + English）
- [x] 描述内无 ASCII 双引号（Steam KeyValues 不支持反斜杠转义，会截断描述；脚本已强制校验）
- [x] 本地化：`Localization/zh.csv` + `en.csv`（各 5 条，实机日志确认 10 条加载成功）
- [x] 构建：0 警告 0 错误；DLL 13,312 B
- [x] 补丁目标核对：`CommissaryData.BuyItem` + `CommissaryUIManager.CanBuy`（`Harmony: 2 method(s) patched`）
- [x] 红线静态校验：对 `CommissaryItemData` 只有 `ldfld`（无 `stfld`）；`RestockTypes` /
      `HandleTypeRestock` / `HandleEventRestock` / `OnNewDay` / `maxStock` / `restockPerDay` 零引用
- [ ] 封面：`dist/workshop-commissary/preview.png`（1024×512，≤1 MB；右侧为支付构成**示意图**，非游戏界面）
- [ ] `dist/commissary_mixed_pay-1.0.0.zip` 解压后目录为 `commissary_mixed_pay/`
- [ ] `workshop_item.vdf`：appid `4348910`、标题、描述、changenote

## B. 功能验收

- [x] 纯信用点：只扣信用点，现金不动
- [x] 混合：信用点 10 + 现金补 15（价格 25）→ 信用点 0、现金 -15
- [x] 纯现金：信用点 0 时按全价扣现金
- [ ] 券 + 现金都不足：零变更 + 出现提示
- [ ] 售罄：零变更、无提示（与原版一致）
- [ ] 关闭「启用混合支付」：券不足时完全回到原版行为（A/B）
- [ ] 连点防抖：同一商品 <100 ms 内连点，只成交一次

## C. 状态与边界

补货/库存上限不做行为回归：本模组不 hook 补货链路，静态校验为零引用
（`RestockTypes` / `HandleTypeRestock` / `HandleEventRestock` / `OnNewDay` / `maxStock` / `restockPerDay`
均不出现在编译产物的引用表里；对 `CommissaryItemData` 只有 `ldfld`，没有 `stfld`）。
补丁目标只有 `CommissaryData.BuyItem` 与 `CommissaryUIManager.CanBuy` 两处。

已完成实测：**纯票券 / 混合 / 纯现金 / 存读档**（2026-12-05）。

- [x] 买完 → 存档 → 读档：`redeemedCredit` / `playerCash` 数值正确，无重复结算（2026-12-05 实测）

## D. 批准后

1. `PublishedFileId` = **3850999909**（已写入 `publishedfileid.txt`，打包脚本自动填 vdf）
2. 按需调整 visibility（`2` 隐藏验证 → `0` 公开）
3. 页面核对：标题 / 封面 / 描述简中·繁中·英文 / DLL 版本 1.0.0
4. 工坊订阅 → 启动游戏 → Mods 面板应出现本模组并显示 `v1.0.0`

## E. 更新流程（以后每个版本）

1. 改 `manifest.xml` `<ModVersion>` + `src/ModEntry.cs` `ModInfo.Version`
2. 更新 `mods/commissary-mixed-pay/CHANGELOG.md`
3. `scripts\package_commissary_mod.ps1` 重新出包，`make_commissary_cover.py` 仅在文案变化时需要重跑
4. `workshop_build_item` 同一 vdf → 等"最新版本"批准
5. 重新生成 `dist/commissary_mixed_pay-<版本>.zip` 供手动安装
