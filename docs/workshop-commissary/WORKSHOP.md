# 分发 / 创意工坊 — 配给站混合支付

> 状态：**已通过 Valve 版务批准并公开**（2026-12-05）；后续改动会重新排队审核
> 关联：[模组说明](../../mods/commissary-mixed-pay/README.md) · [CHANGELOG](../../mods/commissary-mixed-pay/CHANGELOG.md)

## 工坊物品

- 页面：<https://steamcommunity.com/sharedfiles/filedetails/?id=3850999909>（`visibility = 0`，等待版务批准后对其他用户可见）
- PublishedFileId：**3850999909**（2026-12-05 创建）。已写入 `publishedfileid.txt`，
  打包脚本每次自动填回 vdf —— 不需要再手动改，也不会重复创建物品。
  可见性同理：`visibility.txt`（`0` 公开 / `2` 隐藏），不要直接改 vdf，重打包会被覆盖。
- 标题：`配给站混合支付 | Commissary Mixed Pay`
- 语言：工坊页支持多语言描述，本模组提供 **简体中文 + 繁體中文 + English** 三版
  （`description_zh.txt` / `description_zh_hant.txt` / `description_en.txt`）
- 描述正文（可直接粘贴）：
  - 中文：`description_zh.txt`
  - 繁體中文：`description_zh_hant.txt`
  - English：`description_en.txt`
  - 三语合并版（由打包脚本生成，同时写进 vdf）：`description_all.txt`

> 描述只写本模组的行为、设置与兼容性，不含任何原版缺陷说明 —— 本模组不做修复类兜底，
> 也不替原版行为背书。

## 描述由页面维护

`description` 是 vdf 的可选键：**整行省略**通常表示"本次更新不动描述"，`"description" ""` 则表示显式清空。
为避免每次上传递交覆盖页面上的分语言描述，打包时加 `-OmitDescription`：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package_commissary_mod.ps1 -SkipBuild -OmitDescription
```

三语正文仍以 `description_zh.txt` / `description_zh_hant.txt` / `description_en.txt` 为唯一来源，
在工坊页面的语言标签里分别粘贴。
## 发布包结构

工坊内容根目录 = Mod 目录：

```
manifest.xml
CommissaryMixedPay.dll
Localization/{zh,en}.csv
```

> **文档不进工坊包**：工坊页已经有描述与更新记录，再塞 README / CHANGELOG 属于重复内容。
> 手动安装包（`dist/commissary_mixed_pay-<版本>.zip`）里仍然保留 README + CHANGELOG，供离线用户查阅。

`preview.png` 放在 content **之外**（它是工坊物品的封面图，不是 mod 内容）。

## 生成工件

```powershell
# 1) 编译 + 组装 dist/workshop-commissary/content + 打 zip
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package_commissary_mod.ps1

# 2) 生成 1024×512 封面（需要 Pillow）
python scripts\make_commissary_cover.py
```

产物：

```
dist/commissary_mixed_pay-1.0.0.zip        手动安装包（根目录 = commissary_mixed_pay/）
dist/workshop-commissary/content/          工坊内容根目录
dist/workshop-commissary/preview.png       工坊封面（1024×512）
dist/workshop-commissary/workshop_item.vdf steamcmd 上传描述
dist/workshop-commissary/description_*.txt 描述副本
```

## steamcmd 上传

1. 安装 steamcmd：<https://developer.valvesoftware.com/wiki/SteamCMD>
2. 登录：`steamcmd +login <账号> +quit`
3. 首次上传：
   `steamcmd +login <账号> +workshop_build_item "<仓库>/dist/workshop-commissary/workshop_item.vdf" +quit`
4. 输出 `PublishedFileId : <数字>` → 写回 vdf 的 `publishedfileid`，之后重复步骤 3 更新物品。
5. 首次建议 `visibility 2`（隐藏）验证，确认后再改 `0`（公开）。

## 注意

- **修改标题 / 描述 / 语言等页面信息也会触发一次"最新版本待批"**（内容未变时通常几小时通过），
  期间物品对其他用户暂时隐藏；不要反复编辑或重传。
- 工坊副本**永远没有**「开发者模式」；开发者模式只对本地 `Mods\` 文件夹生效。
- **描述里不能出现 ASCII 双引号**：Steam 的 KeyValues 不支持反斜杠转义引号，会把后面的文字当成 key，
  日志里出现 `CKeyValuesSystem::AddStringToPool: key name too long`，页面描述被截断。
  改用「」或英文单引号；`package_commissary_mod.ps1` 已加校验，遇到 ASCII 引号直接报错。
- 工坊简介有 **简中 / 繁中 / English** 三版；但**游戏内**文案（ModConfig 标签、不足提示）仍只有 `zh` / `en` 两套 ——
  游戏没有独立的繁體中文 locale，繁中玩家会看到英文回退。工坊页面的繁中版只用于展示。
- 本地文件夹与已订阅物品同 `<ID>` 时，游戏会优先用本地副本，并首次要求以本地模组身份审核一次。
- 若 steamcmd 报 `Invalid appid` / 权限错误：该游戏的工坊上传可能被限制为开发者，
  只能走 GitHub Release / Nexus 等其它渠道。
- 更新内容（DLL / 配置 / 说明）后重新 `workshop_build_item` 同一 vdf 即可，订阅者自动更新。
