# Nexus Mods 页面文案（草稿）

> 发布到 https://www.nexusmods.com/thelongdark 时使用。上传文件选 `GameSpeed.dll`，Requirements 填 MelonLoader 0.7.2 和 ModSettings（可选）。

---

**Name:** GameSpeed – Adjustable Game Speed Gears

**Summary:** Speed up or slow down the whole game with hotkeys. Multiple gears (e.g. x2 → x4 → x6 → off), configurable in game.

**Description:**

GameSpeed changes the speed of the *entire* game, not just your character: the world clock, survival stats, wildlife, weather, animations and physics all run faster or slower together.

**Features**
- Separate speed-up and slow-down hotkeys, each cycling through its own list of gears (default F7: x2 → x4 → x6 → off, F6: x0.5 → x0.25 → off).
- Works on top of the game's own time handling: the pause menu, sleeping / passing time and built-in slow motion keep working.
- In-game settings page via ModSettings: gear count, multiplier per gear, hotkeys (with optional Ctrl / Shift / Alt).
- Small on-screen indicator showing the current gear.
- Smooth slow motion (physics step scales with the slow-down factor).

**Requirements**
- The Long Dark 2.61
- MelonLoader 0.7.2 (on recent Windows 11 builds rename `version.dll` to `winhttp.dll`)
- ModSettings 2.2.6+ (optional, for the in-game settings page)

**Installation**
Easiest: use the one-click installer from GitHub, which installs .NET 6, MelonLoader and the mods for you:
https://github.com/blackappleD/TLD-Mods/releases

Manual: drop `GameSpeed.dll` into `<game folder>\Mods`.

**Configuration**
Options → Mod Settings → GameSpeed, or edit `UserData\MelonPreferences.cfg`:
```
[GameSpeed]
SpeedUpGears = "2, 4, 6"
SlowDownGears = "0.5, 0.25"
SpeedUpKey = "F7"
SlowDownKey = "F6"
```

**Notes**
Unity caps time scale at x100, and at very low frame rates the real speed can be lower than the chosen gear. Single-player only; please remove mods before reporting bugs to Hinterland.

Source code (MIT): https://github.com/blackappleD/TLD-Mods
