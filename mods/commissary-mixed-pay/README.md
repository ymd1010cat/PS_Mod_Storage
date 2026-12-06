# 配给站混合支付 / Commissary Mixed Pay

《深空当铺：可能是偷的》(Probably Stolen) **0.46D / Mono** Mod。

配给站买东西时，**优先扣配给站票券（Commissary tokens），不够的部分用信用点（Credits）按 1:1 补足**；
两者之和仍不足则拦截并给出提示。同时在票券余额旁显示信用点余额，方便下单前判断够不够。

> 当前版本：**1.1.0**
> 1.0.0 实机验收：纯票券 / 混合 / 纯信用点三条路径 + 存读档均通过（详见 [CHANGELOG.md](CHANGELOG.md)）
> 设计原则：**纯净**。不碰库存上限、不碰每日/事件补货、不碰价格。

## 它做了什么（以及刻意不做什么）

原版购买逻辑（`CommissaryData.BuyItem`）是硬的：

```
if (redeemedCredit < price) return;     // 票券不够 → 静默什么都不做
if (StockCount <= 0) return;            // 售罄     → 静默什么都不做
redeemedCredit -= price;
StockCount -= 1;
TryAddToAfterhourInv(DirectoryMaster.Item(id, true));
```

本 mod 只改**第一步的判断**，做法是"信用点补差 + 交还原版"：

1. 票券不够时，算出差额 `Deficit = Price - Tickets`；
2. 确认信用点 ≥ 差额（`PlayerStore.HasCredit`），否则拦截并提示「票券与信用点不足」；
3. 扣信用点 `Deficit`，把 `redeemedCredit` 临时补到正好等于 `price`；
4. `return true` —— 原版接着执行它自己的 **扣票券 → 扣库存 → 发物品 → 收款机音效**。

净结果：花掉全部票券 + 差额信用点，票券归 0，价格与库存数量和纯原版完全一致。

### 界面

「已兑换配给站票券」右侧会多一个只读的信用点余额（`信用点：{余额}`）。
实现方式是克隆原版那个 TMP 文本、继承它的字体/字号/颜色，向右偏移 24px，
在 `CommissaryUIManager.RefreshUI`（开界面、每次购买后）刷新。
它不参与任何数值修改；关掉「启用混合支付」时不会创建。

**刻意不做（红线）**

| 原版成员 | 职责 | 本 mod |
|---|---|---|
| `RestockTypes` / `HandleTypeRestock` / `HandleEventRestock` / `OnNewDay` | 每日补货、事件补货 | 不引用、不补丁 |
| `maxStock` / `restockPerDay` | 库存上限与每日补货量 | 不引用 |
| `StockCount` | 当前库存 | **从不写入**，`-1` 始终由原版完成 |
| `CommissaryData..ctor`（价目表） | 商品定义与价格 | 不触碰 |
| 货币持久化 | ES3 序列化 | 只读写原版已有字段（`redeemedCredit` / `playerCash`） |

## 防抖与重入锁

- **重入锁**：`BuyItem` 的事务槽在 Prefix 里占用、在 Postfix/Finalizer 里释放，
  覆盖原版整个方法体。事务进行中任何嵌套购买一律拒绝（fail-closed），
  避免"临时抬高的票券"被嵌套调用当成真钱花掉。
- **防抖**：仅在混合支付路径生效，同 id 同帧去重 + 默认 **100ms** 时间窗口，
  可在设置里改成 0 关闭。**纯票券连买完全不受影响**（沿原版路径，零介入）。
- **回滚**：若原版最终没执行到"扣库存"（被别的 mod 的 prefix 拦下，或异常发生在扣减之前），
  Postfix/Finalizer 会把信用点和票券原样退回；只要原版扣过库存就视为成交、绝不回滚，避免刷物品。

## 配置（Mods 面板 → 本 mod → 齿轮）

| 设置项 | 默认 | 说明 |
|---|---|---|
| **启用混合支付**（`mixed_pay_enabled`） | 开 | 关闭后完全回到原版：配给站只扣票券 |
| **混合支付防抖（毫秒）**（`debounce_ms`） | **100** | 0 = 关闭；范围 0~1000 |

> 本 mod **不提供"混合支付上限"**：原版 `BuyItem` 的硬门是 `credits < price` 就直接 return，
> 任何比例上限都必须改 IL 才能生效，那会破坏纯净红线。

## 关于「购买失败无提示」

原版票券不足 / 售罄都是静默 `return`（点了没反应）。本 mod 只为「票券 + 信用点都不足」补一条通知，
售罄仍与原版一致地静默 —— 提示只用于解释"混合支付为什么被拦"，不接管原版的其他失败路径，
也不承担修复原版行为的责任。

## 安装 / 编译

要求：游戏目录下存在 `Probably Stolen_Data\Managed\Assembly-CSharp.dll`、`0Harmony.dll`、
`Unity.TextMeshPro.dll` 与 `UnityEngine.UI.dll`（后两者仅编译期引用，不打包）。

```powershell
# 1) 只编译（不部署）
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build_commissary_mod.ps1 -SkipDeploy

# 2) 编译并部署到 <游戏目录>\Mods\commissary_mixed_pay
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build_commissary_mod.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Probably Stolen"
```

或直接用 dotnet：

```powershell
dotnet build mods\commissary-mixed-pay\CommissaryMixedPay.csproj -c Release `
  -p:GameDir="<游戏目录>" -p:SkipInstall=true
```

### 首次启用与「开发者模式」（本地文件夹迭代必看）

1. **第一次**把模组放进 `Mods\commissary_mixed_pay\` 后启动游戏：Mods 面板里它会显示"未加载 / 尚未批准"，
   需要点一次 **Review → Approve → Enable**，然后重启游戏。
2. 启用过一次之后，该模组的详情面板会出现 **开发者模式** 按钮。打开它以后，这个文件夹里每次重新编译 /
   覆盖 DLL 都会在**启动时直接加载，不再需要二次审批**（指纹变了也不再拦）。
3. 开发者模式的边界（游戏原生行为，不是本 mod 的功能）：
   - 只对本地 `Mods\` 文件夹的模组生效；**创意工坊副本永远没有这个按钮**；
   - 不豁免"文件夹里存在 `<Assemblies>` 未列出的 DLL"这条硬规则（仍会阻止加载）；
   - 下次你手动点 **启用 / 审核并启用** 时，仍按完整规则重新检查（发布前请跑 `mod-scan`）；
   - 按模组、按电脑记录，默认关闭。
4. 注意：模组只在**游戏启动时**加载，所以每次重编译仍需**重启游戏**；开发者模式省掉的是审批，不是重启。

首次成功后日志应出现：

```
[ModLoader] Initialized: 配给站混合支付 | Commissary Mixed Pay v1.1.0
[CommissaryMixedPay] Init v1.1.0, id=commissary_mixed_pay, enabled=True, debounce=100ms
[CommissaryMixedPay] patch targets: CommissaryData.BuyItem (prefix/postfix/finalizer), CommissaryUIManager.CanBuy (prefix), CommissaryUIManager.RefreshUI (postfix)
```

购买时日志（每次混合支付一行）：

```
[CommissaryMixedPay] mixed pay: item=processed_meat price=25 credits=10 deficit=15 cash=500->485
```

## 验收清单

| # | 场景 | 期望 |
|---|---|---|
| 1 | 票券 100 / 价 25 | 票券 75，信用点不变，库存 -1 |
| 2 | 票券 10 / 价 25 / 信用点 500 | 票券 0，信用点 **485**，库存 -1，物品进夜间背包 |
| 3 | 票券 0 / 信用点够 | 票券 0，信用点 -price |
| 4 | 票券 10 + 信用点 5（总和 < 25） | 零变更 + 「票券与信用点不足」提示，库存不变 |
| 5 | 售罄 | 零变更、无提示（与原版一致） |
| 6 | 买完存读档 | `redeemedCredit` / `playerCash` 数值正确 |
| 7 | 连点购买 | 混合支付只成交一次，无重复扣信用点 |
| 8 | 关掉"启用混合支付" | 行为与纯原版完全一致（A/B 对照） |

## 兼容性与安全

- 不打包 `0Harmony` / `UnityEngine*` / `Assembly-CSharp` / `Unity.TextMeshPro` / `UnityEngine.UI`；`<Capabilities />` 为空。
- 补丁目标：`CommissaryData.BuyItem`（prefix/postfix/finalizer，`Priority.High`）、
  `CommissaryUIManager.CanBuy`（prefix）、`CommissaryUIManager.RefreshUI`（postfix，只加余额文本）。
- 不改原版价格文本与原有 UI 元素；余额文本是新增的只读子对象，不参与布局之外的交互。
- 撤销：Mods 面板停用即可；存档里的两个字段都是原版字段，卸载后完全正常。
