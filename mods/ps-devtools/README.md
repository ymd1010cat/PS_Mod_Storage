# PS DevTools（自用调试命令）

> **仅供开发/测试，不对外发布。** 把游戏内部命令暴露给外部，避免再靠 CE 改内存。

## 安装

将 `PSDevTools.dll` + `manifest.xml` 放到
`<游戏目录>\Mods\ps_devtools\`，启动游戏 → Mods 面板 Approve / Enable → 重启。

## 使用

### 1) 文件命令桥（外部程序可调用）

写文件：

```
%LocalLow%\Questing Goose Studio\Probably Stolen\ModData\ps_devtools\commands.txt
```

每行一条命令，Mod 每 0.5 秒读取一次，执行后自动清空：

| 命令 | 作用 |
|---|---|
| `return_to_store` | **强制立即返回店铺**（等价于地图"返回"，调用 `ModHelper.ReturnFromAfterhour(false)`） |
| `skip_night` | 立即触发一次过夜结算（`PlayerStore.EndNight()`） |
| `status` | 把当前状态（day / isOutside / isNightCycle）写进日志 |
| `help` | 列出命令 |

示例（PowerShell）：

```powershell
$f = "$env:USERPROFILE\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\ps_devtools\commands.txt"
Set-Content -Path $f -Value "return_to_store" -Encoding UTF8
```

### 2) 热键

- **F7** = 强制返回店铺（立即）。

### 3) F9 调试面板

`Modding` 分类下：
- `ps-devtools: return to store`
- `ps-devtools: skip night`
- `ps-devtools: status`

## 日志

`Player.log` 搜 `[PSDevTools]`。

## 已知限制

- 需要游戏里存在 `MapUIManager`（店内/夜行界面均可）；主菜单下调用无效；
- 不修改存档结构，命令都是运行时调用；
- 能力声明：`files`（读写 ModData 命令文件）。
