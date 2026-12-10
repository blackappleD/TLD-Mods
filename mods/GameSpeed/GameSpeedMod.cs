using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(GameSpeed.GameSpeedMod), "GameSpeed", "1.2.0", "achen")]
[assembly: MelonGame("Hinterland", "TheLongDark")]
[assembly: MelonOptionalDependencies("ModSettings")]

namespace GameSpeed
{
    /// <summary>
    /// 通过 Time.timeScale 改变整个游戏的运行速度（世界时间、动物、天气、生存数值、动画、物理全部一起变）。
    /// 不直接覆盖游戏的 timeScale，而是在游戏自己设定的值上再乘以倍率，
    /// 所以暂停菜单（timeScale=0）、游戏自带的时间加速等仍然正常工作。
    /// 加速、减速各有一组挡位，按对应快捷键依次切换：1 挡 → 2 挡 → … → 关闭。
    /// </summary>
    public sealed class GameSpeedMod : MelonMod
    {
        private enum Mode { Normal, Fast, Slow }

        private const float MaxUnityTimeScale = 100f;
        internal const float MinSpeedGear = 1.1f;
        internal const float MaxSpeedGear = MaxUnityTimeScale;
        internal const float MinSlowGear = 0.01f;
        internal const float MaxSlowGear = 0.99f;
        private static readonly float[] DefaultSpeedGears = { 2f, 4f, 6f };
        private static readonly float[] DefaultSlowGears = { 0.5f, 0.25f };

        private MelonPreferences_Category _category;
        private MelonPreferences_Entry<string> _speedUpGears;
        private MelonPreferences_Entry<string> _slowDownGears;
        private MelonPreferences_Entry<string> _speedUpKey;
        private MelonPreferences_Entry<string> _slowDownKey;
        private MelonPreferences_Entry<bool> _showIndicator;
        private MelonPreferences_Entry<bool> _smoothSlowMotion;

        private float[] _speedGears = DefaultSpeedGears;
        private float[] _slowGears = DefaultSlowGears;
        private Hotkey _speedUpHotkey;
        private Hotkey _slowDownHotkey;

        private Mode _mode = Mode.Normal;
        private int _gearIndex;              // 当前挡位（从 0 开始）
        private bool _applied;               // 当前是否由本 mod 改写着 timeScale
        private float _baseTimeScale = 1f;   // 游戏自己想要的 timeScale
        private float _lastApplied = -1f;    // 本 mod 上次写入的 timeScale
        private float _baseFixedDeltaTime = -1f;
        private float _lastAppliedFixed = -1f;

        // 最近一次“非零”的 基准值 -> 变速后值。
        // 游戏有些逻辑（如熊矛慢动作）会先保存当前 timeScale、之后再写回；
        // 若写回的正好是我们变速后的值，要识别出来并换回原始基准，避免倍率被重复叠乘。
        private float _prevBase = 1f;
        private float _prevTarget = -1f;
        private float _normalSince = float.NegativeInfinity;

        private GUIStyle _labelStyle;
        private Action _settingsUiTick;

        public override void OnInitializeMelon()
        {
            var cat = MelonPreferences.CreateCategory("GameSpeed", "Game Speed");
            _speedUpGears = cat.CreateEntry("SpeedUpGears", FormatGears(DefaultSpeedGears), "加速挡位",
                "加速挡位倍率列表，逗号分隔，按加速键依次切换，最后一挡后再按关闭。范围 1.1~100，例如 \"2, 4, 6\"");
            _slowDownGears = cat.CreateEntry("SlowDownGears", FormatGears(DefaultSlowGears), "减速挡位",
                "减速挡位倍率列表，逗号分隔，按减速键依次切换。范围 0.01~0.99，例如 \"0.5, 0.25\"");
            _speedUpKey = cat.CreateEntry("SpeedUpKey", "F7", "加速快捷键",
                "加速换挡键，Unity KeyCode 名称，可加修饰键，例如 F7、Ctrl+F7、Shift+Equals、Keypad6；None 表示不用");
            _slowDownKey = cat.CreateEntry("SlowDownKey", "F6", "减速快捷键",
                "减速换挡键，格式同上");
            _showIndicator = cat.CreateEntry("ShowIndicator", true, "显示倍率提示",
                "加速/减速生效时在屏幕左上角显示当前挡位和倍率");
            _smoothSlowMotion = cat.CreateEntry("SmoothSlowMotion", true, "平滑慢动作",
                "减速时同步缩小物理步长，避免慢动作下物理画面卡顿");
            _category = cat;
            ReloadSettings();

            if (IsModSettingsInstalled())
            {
                try { RegisterSettingsUI(); }
                catch (Exception e) { LoggerInstance.Warning($"游戏内设置页注册失败，仍可用配置文件设置：{e}"); }
            }
            else
            {
                LoggerInstance.Msg("未检测到 ModSettings，游戏内设置页不可用，可编辑 MelonPreferences.cfg 配置。");
            }

            LoggerInstance.Msg($"已加载。{Describe()}。配置文件：UserData/MelonPreferences.cfg");
        }

        public override void OnPreferencesLoaded() => ReloadSettings();
        public override void OnPreferencesSaved() => ReloadSettings();

        internal float[] SpeedGears => _speedGears;
        internal float[] SlowGears => _slowGears;
        internal Hotkey SpeedUpHotkey => _speedUpHotkey;
        internal Hotkey SlowDownHotkey => _slowDownHotkey;
        internal bool ShowIndicator => _showIndicator.Value;
        internal bool SmoothSlowMotion => _smoothSlowMotion.Value;

        private string Describe() =>
            $"加速键 {_speedUpHotkey}（{DescribeGears(_speedGears)}），减速键 {_slowDownHotkey}（{DescribeGears(_slowGears)}）";

        private static bool IsModSettingsInstalled()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == "ModSettings") return true;
            return false;
        }

        // 单独一个方法：没装 ModSettings 时不会触发对 ModSettings 类型的加载
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RegisterSettingsUI()
        {
            _settingsUiTick = GameSpeedSettings.Register(this);
            LoggerInstance.Msg("已添加游戏内设置页：选项 → Mod Settings → GameSpeed 游戏变速");
        }

        /// <summary>游戏内设置页点「确认」后调用，写回配置文件并立即生效。</summary>
        internal void ApplySettings(float[] speedGears, float[] slowGears, string speedUpKey, string slowDownKey,
            bool showIndicator, bool smoothSlowMotion)
        {
            _speedUpGears.Value = FormatGears(speedGears);
            _slowDownGears.Value = FormatGears(slowGears);
            _speedUpKey.Value = speedUpKey;
            _slowDownKey.Value = slowDownKey;
            _showIndicator.Value = showIndicator;
            _smoothSlowMotion.Value = smoothSlowMotion;
            _category.SaveToFile(false);
            ReloadSettings();
            LoggerInstance.Msg($"设置已保存：{Describe()}");
        }

        private void ReloadSettings()
        {
            if (_speedUpKey == null) return;
            _speedGears = ParseGears(_speedUpGears.Value, MinSpeedGear, MaxSpeedGear, DefaultSpeedGears);
            _slowGears = ParseGears(_slowDownGears.Value, MinSlowGear, MaxSlowGear, DefaultSlowGears);
            _speedUpHotkey = Hotkey.Parse(_speedUpKey.Value, KeyCode.F7, LoggerInstance);
            _slowDownHotkey = Hotkey.Parse(_slowDownKey.Value, KeyCode.F6, LoggerInstance);

            // 挡位数变少时，当前挡位不能越界
            var gears = CurrentGears;
            if (gears != null && _gearIndex >= gears.Length) _gearIndex = gears.Length - 1;
        }

        private float[] CurrentGears => _mode switch
        {
            Mode.Fast => _speedGears,
            Mode.Slow => _slowGears,
            _ => null,
        };

        private float CurrentMultiplier => CurrentGears is { } g ? g[Math.Clamp(_gearIndex, 0, g.Length - 1)] : 1f;

        internal static float[] ParseGears(string text, float min, float max, float[] fallback)
        {
            var list = new List<float>();
            var parts = (text ?? string.Empty).Split(new[] { ',', '，', ';', '；', ' ', '/', '|' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                var p = part.Trim('x', 'X', '×');
                if (float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v > 0f)
                    list.Add((float)Math.Round(Mathf.Clamp(v, min, max), 2));
            }
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        /// <summary>写入配置文件的格式："2, 4, 6"</summary>
        internal static string FormatGears(float[] gears)
        {
            var parts = new string[gears.Length];
            for (int i = 0; i < gears.Length; i++)
                parts[i] = gears[i].ToString("0.##", CultureInfo.InvariantCulture);
            return string.Join(", ", parts);
        }

        /// <summary>日志里的格式："x2 → x4 → x6 → 关"</summary>
        private static string DescribeGears(float[] gears) =>
            "x" + FormatGears(gears).Replace(", ", " → x") + " → 关";

        public override void OnUpdate()
        {
            _settingsUiTick?.Invoke();

            // 游戏暂停（菜单里，含在设置页绑定按键时）不响应快捷键
            if (Time.timeScale <= 0f) { Apply(); return; }

            if (_speedUpHotkey != null && _speedUpHotkey.IsDown())
                NextGear(Mode.Fast, _speedGears);
            else if (_slowDownHotkey != null && _slowDownHotkey.IsDown())
                NextGear(Mode.Slow, _slowGears);

            Apply();
        }

        // 游戏可能在自己的 Update 里改 timeScale，LateUpdate 再校正一次，保证同一帧内生效
        public override void OnLateUpdate() => Apply();

        /// <summary>换到该模式的下一挡；已在最后一挡则关闭。从另一模式切过来时从 1 挡开始。</summary>
        private void NextGear(Mode mode, float[] gears)
        {
            if (_mode != mode)
            {
                _gearIndex = 0;
                SetMode(mode);
            }
            else if (_gearIndex + 1 < gears.Length)
            {
                _gearIndex++;
                SetMode(mode);
            }
            else
            {
                SetMode(Mode.Normal);
            }
        }

        private void SetMode(Mode mode)
        {
            if (mode == Mode.Normal) { _normalSince = Time.unscaledTime; _gearIndex = 0; }
            _mode = mode;
            string text = mode switch
            {
                Mode.Fast => $"加速 {_gearIndex + 1}/{_speedGears.Length} 挡  x{CurrentMultiplier:0.##}",
                Mode.Slow => $"减速 {_gearIndex + 1}/{_slowGears.Length} 挡  x{CurrentMultiplier:0.##}",
                _ => "恢复正常速度",
            };
            LoggerInstance.Msg(text);

            // 游戏内 HUD 提示（主菜单等没有 HUD 的场景会失败，忽略即可）
            try { Il2Cpp.HUDMessage.AddMessage(text, 1.5f, false, true); }
            catch (Exception) { }
        }

        private void Apply()
        {
            float cur = Time.timeScale;

            // 判断游戏自己是否改过 timeScale（暂停、打开菜单、游戏内时间加速等）
            if (!_applied || !Mathf.Approximately(cur, _lastApplied))
                _baseTimeScale = RestoredValue(cur) ?? cur;

            float curFixed = Time.fixedDeltaTime;
            if (!_applied || !Mathf.Approximately(curFixed, _lastAppliedFixed))
                _baseFixedDeltaTime = curFixed;

            if (_mode == Mode.Normal)
            {
                if (_applied)
                {
                    Time.timeScale = _baseTimeScale;
                    Time.fixedDeltaTime = _baseFixedDeltaTime;
                    _applied = false;
                }
                else if (Time.unscaledTime - _normalSince < 30f && RestoredValue(cur) is float original)
                {
                    // 变速刚关闭不久，游戏把之前保存的“变速后的值”写了回来，纠正为原始值
                    Time.timeScale = original;
                }
                return;
            }

            float mult = CurrentMultiplier;
            float target = Mathf.Clamp(_baseTimeScale * mult, 0f, MaxUnityTimeScale);
            if (!Mathf.Approximately(cur, target))
                Time.timeScale = target;
            _lastApplied = Time.timeScale;
            if (_baseTimeScale > 0f && !Mathf.Approximately(_lastApplied, _baseTimeScale))
            {
                _prevBase = _baseTimeScale;
                _prevTarget = _lastApplied;
            }

            float targetFixed = (_smoothSlowMotion.Value && mult < 1f)
                ? _baseFixedDeltaTime * mult
                : _baseFixedDeltaTime;
            if (!Mathf.Approximately(curFixed, targetFixed))
                Time.fixedDeltaTime = targetFixed;
            _lastAppliedFixed = Time.fixedDeltaTime;

            _applied = true;
        }

        /// <summary>如果 value 是我们之前写入的变速值（被游戏存下又写回），返回对应的原始基准值。</summary>
        private float? RestoredValue(float value)
        {
            if (_prevTarget > 0f && Mathf.Approximately(value, _prevTarget))
                return _prevBase;
            return null;
        }

        public override void OnGUI()
        {
            if (_mode == Mode.Normal || !_showIndicator.Value) return;

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            }
            _labelStyle.normal.textColor = _mode == Mode.Fast
                ? new Color(1f, 0.8f, 0.2f)
                : new Color(0.4f, 0.8f, 1f);

            int total = CurrentGears?.Length ?? 1;
            string arrow = _mode == Mode.Fast ? ">>" : "<<";
            string text = $"{arrow} x{CurrentMultiplier:0.##}  [{_gearIndex + 1}/{total}]";
            GUI.Label(new Rect(12f, 8f, 400f, 32f), text, _labelStyle);
        }

        public override void OnDeinitializeMelon()
        {
            _mode = Mode.Normal;
            Apply();
        }
    }

    /// <summary>支持 "Ctrl+Shift+F7" 这种写法的简单快捷键。</summary>
    internal sealed class Hotkey
    {
        private readonly KeyCode _key;
        private readonly bool _ctrl, _shift, _alt;

        public KeyCode Key => _key;
        public bool Ctrl => _ctrl;
        public bool Shift => _shift;
        public bool Alt => _alt;

        private Hotkey(KeyCode key, bool ctrl, bool shift, bool alt)
        {
            _key = key; _ctrl = ctrl; _shift = shift; _alt = alt;
        }

        public static Hotkey Parse(string text, KeyCode fallback, MelonLogger.Instance log)
        {
            bool ctrl = false, shift = false, alt = false;
            KeyCode? key = null;
            foreach (var raw in (text ?? string.Empty).Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                switch (raw.ToLowerInvariant())
                {
                    case "ctrl": case "control": ctrl = true; continue;
                    case "shift": shift = true; continue;
                    case "alt": alt = true; continue;
                }
                if (Enum.TryParse(raw, true, out KeyCode k)) key = k;
                else log.Warning($"无法识别的按键 \"{raw}\"（来自 \"{text}\"）");
            }
            if (key == null)
            {
                log.Warning($"快捷键 \"{text}\" 无效，改用 {fallback}");
                return new Hotkey(fallback, false, false, false);
            }
            return new Hotkey(key.Value, ctrl, shift, alt);
        }

        public bool IsDown()
        {
            if (_key == KeyCode.None || !Input.GetKeyDown(_key)) return false;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            return ctrl == _ctrl && shift == _shift && alt == _alt;
        }

        public override string ToString() =>
            (_ctrl ? "Ctrl+" : "") + (_shift ? "Shift+" : "") + (_alt ? "Alt+" : "") + _key;
    }
}
