# 王尔德档案箱扩容 | Wilde Dossier Expansion

在王尔德的网络升级中加入**档案箱（原版 `dossier`）容量升级**：

```
原版 DOSSIER_UPGRADE（17×10，170 格）
  → 档案箱扩容 I（20×12，240 格，常规 tab，800）
      → 档案箱扩容 II（24×14，336 格，高级 tab，2000）
          → 档案箱扩容 III（28×16，448 格，高级 tab，5000）
```

- 扩容 I 放在常规升级列表（`tab=""`，`subtitle="Store"`），紧跟原版档案箱升级；
- 扩容 II / III 放在**高级选项卡**（购买店铺后才出现）；
- **只扩容、不转移物品**：复用原版 `GameGridInventory.SetShape(w,h)` 直接扩建格子，
  箱内已有物品节点保持不变，无销毁/转移风险；
- 前置不满足时原版 UI 会明牌展示并隐藏购买按钮。

## 配置 `config.json`

```json
{
  "enable_extra_dossier_upgrades": true
}
```

- 默认 `true`；改为 `false` 并重启后，本模组**不注册任何额外扩容档位**，档案箱保持原版行为
  （适合与其他修改档案箱的模组共存）。

## 实现要点（为什么不会缩容）

原版 `EmporiumEntry.UpgradeFixtureGrid` 里写死了：
> 如果当前不是 17×10，就 `SetShape(17,10)`。

而读档时 `EmporiumEntry.LoadFixtureUpgrades` 会调用它——不做处理的话，我们扩建的箱子会在读档时被缩回 17×10。

因此本模组：

1. **Harmony Prefix `EmporiumEntry.UpgradeFixtureGrid`**：
   若当前档位已解锁、且箱子面积大于原版 170 格 → 跳过原版重置逻辑；
2. **Harmony Postfix `EmporiumEntry.LoadFixtureUpgrades`**：
   原版恢复 17×10 之后，按 `ModHelper.IsNetworkUpgradeUnlocked` 查到的最高档位重新放大；
3. 购买升级时 `onUnlock` 立即应用；
4. 所有入口都先校验 `contentWindow.child is GameGridInventory`，不满足则安全退出。

## 安装

把 `WildeDossierExpansion.dll`、`manifest.xml`、`config.json`、`Localization\` 放到
`<游戏目录>\Mods\wilde_dossier_expansion\`，启动游戏 → Mods 面板 Approve / Enable → 重启。

## 调试

F9 → `Modding`：
- `wilde-dossier-expansion: status`：打印当前档案箱尺寸 / 最高档位 / 配置开关；
- `wilde-dossier-expansion: apply highest tier`：手动应用最高档（幂等）。

日志：`Player.log` 搜 `[WildeDossierExpansion]`。

## 兼容性

- 仅兼容 Probably Stolen 0.46D；
- 若其他模组也修改 `dossier` 的容量/初始尺寸，可能出现冲突；可把 `enable_extra_dossier_upgrades`
  设为 `false` 关闭本模组的扩容档位。
