# TLD-Mods

[简体中文](#简体中文) | [English](#english)

《漫漫长夜》(The Long Dark) 的 MelonLoader mod 合集，附带一键安装器。
A collection of MelonLoader mods for *The Long Dark*, with a one-click installer.

---

## 简体中文

### 包含的 Mod

| Mod | 版本 | 说明 |
|---|---|---|
| [GameSpeed 游戏变速](mods/GameSpeed) | 1.2.0 | 整体游戏变速（世界时间、生存数值、动物、天气、动画一起变），加速/减速多挡位快捷键切换，可在游戏内设置 |

已测试：游戏 2.61（Unity 6000.0.60f1）+ MelonLoader 0.7.2 + ModSettings 2.2.6。

### 方式一：用安装器（推荐）

1. 从 [Releases](https://github.com/blackappleD/TLD-Mods/releases) 下载 `TLDModInstaller.exe`（单文件，无需安装 .NET）。
2. **先退出游戏**，双击运行安装器。它会自动找到游戏目录（找不到就点「浏览…」选择包含 `tld.exe` 的文件夹）。
3. 勾选想装的 Mod，点 **「一键安装」**。安装器会：
   - 检查并安装 **.NET 6 运行时**（MelonLoader 需要，会弹出管理员确认）；
   - 安装 **MelonLoader 0.7.2**，并把加载器入口命名为 `winhttp.dll`（新版 Windows 11 下 `version.dll` 可能不被加载）；
   - 下载勾选的 Mod 到游戏 `Mods` 目录，全部文件都做 SHA-256 校验。
4. 启动游戏。**第一次启动**时 MelonLoader 要生成程序集，会多花几分钟，看起来像卡住，请耐心等待。

GitHub 下载慢时勾选「下载优先使用国内可访问的镜像」，安装器会改用 jsDelivr CDN。
以后想更新或卸载 Mod，再次打开安装器即可。

### 方式二：手动安装

1. 安装 [.NET 6 运行时 (x64)](https://dotnet.microsoft.com/download/dotnet/6.0)。
2. 下载 [MelonLoader 0.7.2](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.2) 的 `MelonLoader.x64.zip`，解压到游戏目录。
3. 把游戏目录里的 `version.dll` **改名为 `winhttp.dll`**。
4. 启动一次游戏让 MelonLoader 生成程序集，然后退出。
5. 把 [ModSettings.dll](https://github.com/DigitalzombieTLD/ModSettings/releases) 和需要的 Mod dll 放进游戏目录的 `Mods` 文件夹。

### 常见问题

- **运行安装器时提示「Windows 已保护你的电脑」**：安装器没有付费代码签名，点「更多信息 → 仍要运行」即可；可对照 Release 页面的 SHA-256 确认文件未被篡改。
- **装了没反应、没有 MelonLoader 控制台窗口**：确认游戏目录里是 `winhttp.dll` 而不是 `version.dll`；用安装器点「仅安装/修复环境」可以自动修复。
- **游戏更新后 Mod 失效**：游戏大版本更新可能让 Mod 不兼容，请等待 Mod 更新。
- **给官方反馈 Bug 前**：请先移除 Mod（删掉 `winhttp.dll` 即可整体停用）确认问题能复现，不要把 Mod 引起的问题报给官方。

### 说明

- 仅用于单机游戏，与 Hinterland 官方无关。
- 本仓库 `dist/` 下的 MelonLoader（Apache-2.0）与 ModSettings（MIT）只是镜像，用于国内下载，版权归原作者，许可证见各目录。
- 本仓库代码以 [MIT](LICENSE) 许可发布。

### 开发

```powershell
# 在仓库根目录创建 local.props 指定游戏目录（已被 .gitignore 忽略）
# <Project><PropertyGroup><TLDPath>D:\Games\TheLongDark</TLDPath></PropertyGroup></Project>
dotnet build mods/GameSpeed -c Release
dotnet publish installer/TLDModInstaller -c Release -o publish/installer
```

编译 Mod 需要先装好 MelonLoader 并运行过一次游戏（引用 `MelonLoader/Il2CppAssemblies` 下生成的程序集）。
新增 Mod 时，把 dll 放到 `dist/<Mod>/<版本>/`、发 GitHub Release，并在 [mods.json](mods.json) 里登记，安装器就会自动显示。

---

## English

### Mods

| Mod | Version | Description |
|---|---|---|
| [GameSpeed](mods/GameSpeed) | 1.2.0 | Changes the speed of the whole game (world clock, survival stats, wildlife, weather, animation). Multiple speed-up / slow-down gears cycled by hotkeys, configurable in game via ModSettings. |

Tested with game 2.61 (Unity 6000.0.60f1), MelonLoader 0.7.2 and ModSettings 2.2.6.

### Option 1: Installer (recommended)

1. Download `TLDModInstaller.exe` from [Releases](https://github.com/blackappleD/TLD-Mods/releases) (single file, no .NET needed).
2. **Quit the game**, run the installer. It finds the game folder automatically (or use *Browse…* to pick the folder containing `tld.exe`).
3. Tick the mods you want and click **Install**. The installer:
   - checks for and installs the **.NET 6 runtime** (required by MelonLoader, asks for admin rights);
   - installs **MelonLoader 0.7.2** and names its proxy `winhttp.dll` (recent Windows 11 builds may ignore `version.dll`);
   - downloads the selected mods into `Mods`, verifying every file with SHA-256.
4. Start the game. The **first launch** takes a few extra minutes while MelonLoader generates assemblies.

### Option 2: Manual install

1. Install the [.NET 6 Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/6.0).
2. Extract `MelonLoader.x64.zip` from [MelonLoader 0.7.2](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.2) into the game folder.
3. **Rename `version.dll` to `winhttp.dll`** in the game folder.
4. Launch the game once so MelonLoader generates its assemblies, then quit.
5. Put [ModSettings.dll](https://github.com/DigitalzombieTLD/ModSettings/releases) and the mod dlls into the game's `Mods` folder.

### Notes

- Windows SmartScreen may warn because the installer is not code-signed: click *More info → Run anyway*, and compare the SHA-256 on the release page if in doubt.
- Single-player only. Not affiliated with Hinterland. Remove mods before reporting bugs to the developers.
- `dist/` mirrors MelonLoader (Apache-2.0) and ModSettings (MIT) for users who cannot reach GitHub; all rights belong to their authors.
- Code in this repository is released under the [MIT License](LICENSE).
