# GameSpeed —《漫漫长夜》(The Long Dark) 整体变速 mod

通过 `Time.timeScale` 改变**整个游戏**的运行速度（世界时间、生存数值、动物、天气、动画、物理），不是角色移速。
在游戏自己设定的 timeScale 上乘倍率，所以暂停菜单、睡觉/跳过时间、慢动作等游戏自带逻辑都还能正常工作。

## 环境
- The Long Dark 2.61（Unity 6000.0.60f1）
- MelonLoader 0.7.2（Windows 11 新版本下代理需改名为 `winhttp.dll`）
- ModSettings 2.2.6（可选，提供游戏内设置页）
- .NET 6 运行时；编译需要 .NET SDK 6+（本机用 8/10 也可以）

## 挡位切换
加速、减速各有一组挡位，按对应快捷键依次换挡，最后一挡之后再按一次关闭：

| 按键（默认） | 每按一次 |
|---|---|
| F7 | x2 → x4 → x6 → 关闭 |
| F6 | x0.5 → x0.25 → 关闭 |

加速中按减速键会直接切到减速 1 挡，反之亦然。左上角显示 `>> x4  [2/3]` 这样的当前倍率和挡位。

## 游戏内设置
装了 [ModSettings](https://github.com/DigitalzombieTLD/ModSettings)（v2.2.6+，放在 `Mods` 目录）后，
在游戏「选项 → Mod Settings → GameSpeed 游戏变速」里可以调：

- 加速 / 减速快捷键（点一下再按键，Backspace 清空），以及可选的 Ctrl / Shift / Alt 组合键
- 加速 / 减速挡位数（1~6），以及每挡倍率：加速 x1.1 ~ x20（步进 0.1），减速 x0.05 ~ x0.95（步进 0.05）
- 是否显示倍率提示、是否平滑慢动作

点「确认」后立即生效并写回 `MelonPreferences.cfg`。没装 ModSettings 时 mod 照常工作，只是没有这个页面。

## 配置文件
`<游戏目录>\UserData\MelonPreferences.cfg` 的 `[GameSpeed]` 段（手动编辑时挡位数量不限，加速最高 x100）：

```toml
[GameSpeed]
SpeedUpGears = "2, 4, 6"      # 加速挡位，逗号分隔，1.1~100
SlowDownGears = "0.5, 0.25"   # 减速挡位，逗号分隔，0.01~0.99
SpeedUpKey = "F7"             # Unity KeyCode 名称，可加修饰键：Ctrl+F7 / Shift+Equals / Keypad6；None 不用
SlowDownKey = "F6"
ShowIndicator = true          # 左上角显示倍率和挡位
SmoothSlowMotion = true       # 减速时同步缩小物理步长
```

## 编译
```powershell
dotnet build -c Release
```
默认游戏路径为 `E:\SteamLibrary\steamapps\common\TheLongDark`，可用 `-p:TLDPath=...` 覆盖；编译后自动复制到游戏 `Mods` 目录。
