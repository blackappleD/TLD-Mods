using System;
using System.Reflection;
using ModSettings;
using UnityEngine;

namespace GameSpeed
{
    /// <summary>
    /// 游戏内设置页（游戏「选项 → Mod Settings → GameSpeed 游戏变速」）。依赖 ModSettings 库；
    /// 没装 ModSettings 时这个类不会被加载，mod 仍可通过 MelonPreferences.cfg 配置。
    /// 真正的配置存储仍是 MelonPreferences，这里只是界面，确认后写回。
    /// </summary>
    internal sealed class GameSpeedSettings : ModSettingsBase
    {
        internal const int MaxGears = 6;
        private const float SpeedSliderMin = 1.1f, SpeedSliderMax = 20f;
        private const float SlowSliderMin = 0.05f, SlowSliderMax = 0.95f;

        private static readonly string[] ModifierNames = { "无 None", "Ctrl", "Shift", "Alt" };
        private static readonly float[] SpeedDefaults = { 2f, 4f, 6f, 8f, 10f, 15f };
        private static readonly float[] SlowDefaults = { 0.5f, 0.25f, 0.1f, 0.05f, 0.05f, 0.05f };

        // ───────── 加速 ─────────
        [Section("加速 Speed Up")]
        [Name("加速快捷键 Speed-up key")]
        [Description("每按一次换到下一挡，最后一挡之后再按关闭。点击后按下想用的键，Backspace 清空")]
        public KeyCode speedUpKey = KeyCode.F7;

        [Name("加速组合键 Speed-up modifier")]
        [Description("需要同时按住的修饰键，选「无」则单键触发")]
        [Choice("无 None", "Ctrl", "Shift", "Alt")]
        public int speedUpModifier = 0;

        [Name("加速挡位数 Speed-up gears")]
        [Description("加速有几挡（1 挡就是单纯的开/关）")]
        [Slider(1, MaxGears)]
        public int speedGearCount = 3;

        [Name("  加速 1 挡 Gear 1")]
        [Slider(SpeedSliderMin, SpeedSliderMax, 190, NumberFormat = "x{0:F1}")]
        public float speedGear1 = 2f;

        [Name("  加速 2 挡 Gear 2")]
        [Slider(SpeedSliderMin, SpeedSliderMax, 190, NumberFormat = "x{0:F1}")]
        public float speedGear2 = 4f;

        [Name("  加速 3 挡 Gear 3")]
        [Slider(SpeedSliderMin, SpeedSliderMax, 190, NumberFormat = "x{0:F1}")]
        public float speedGear3 = 6f;

        [Name("  加速 4 挡 Gear 4")]
        [Slider(SpeedSliderMin, SpeedSliderMax, 190, NumberFormat = "x{0:F1}")]
        public float speedGear4 = 8f;

        [Name("  加速 5 挡 Gear 5")]
        [Slider(SpeedSliderMin, SpeedSliderMax, 190, NumberFormat = "x{0:F1}")]
        public float speedGear5 = 10f;

        [Name("  加速 6 挡 Gear 6")]
        [Slider(SpeedSliderMin, SpeedSliderMax, 190, NumberFormat = "x{0:F1}")]
        public float speedGear6 = 15f;

        // ───────── 减速 ─────────
        [Section("减速 Slow Down")]
        [Name("减速快捷键 Slow-down key")]
        [Description("每按一次换到下一挡，最后一挡之后再按关闭。点击后按下想用的键，Backspace 清空")]
        public KeyCode slowDownKey = KeyCode.F6;

        [Name("减速组合键 Slow-down modifier")]
        [Description("需要同时按住的修饰键，选「无」则单键触发")]
        [Choice("无 None", "Ctrl", "Shift", "Alt")]
        public int slowDownModifier = 0;

        [Name("减速挡位数 Slow-down gears")]
        [Description("减速有几挡（1 挡就是单纯的开/关）")]
        [Slider(1, MaxGears)]
        public int slowGearCount = 2;

        [Name("  减速 1 挡 Gear 1")]
        [Slider(SlowSliderMin, SlowSliderMax, 19, NumberFormat = "x{0:F2}")]
        public float slowGear1 = 0.5f;

        [Name("  减速 2 挡 Gear 2")]
        [Slider(SlowSliderMin, SlowSliderMax, 19, NumberFormat = "x{0:F2}")]
        public float slowGear2 = 0.25f;

        [Name("  减速 3 挡 Gear 3")]
        [Slider(SlowSliderMin, SlowSliderMax, 19, NumberFormat = "x{0:F2}")]
        public float slowGear3 = 0.1f;

        [Name("  减速 4 挡 Gear 4")]
        [Slider(SlowSliderMin, SlowSliderMax, 19, NumberFormat = "x{0:F2}")]
        public float slowGear4 = 0.05f;

        [Name("  减速 5 挡 Gear 5")]
        [Slider(SlowSliderMin, SlowSliderMax, 19, NumberFormat = "x{0:F2}")]
        public float slowGear5 = 0.05f;

        [Name("  减速 6 挡 Gear 6")]
        [Slider(SlowSliderMin, SlowSliderMax, 19, NumberFormat = "x{0:F2}")]
        public float slowGear6 = 0.05f;

        // ───────── 其他 ─────────
        [Section("其他 Other")]
        [Name("显示倍率提示 Show indicator")]
        [Description("变速生效时在屏幕左上角显示当前挡位和倍率")]
        public bool showIndicator = true;

        [Name("平滑慢动作 Smooth slow motion")]
        [Description("减速时同步缩小物理步长，避免慢动作下画面卡顿")]
        public bool smoothSlowMotion = true;

        private readonly GameSpeedMod _mod;
        private int _shownSpeedCount = -1, _shownSlowCount = -1;

        private GameSpeedSettings(GameSpeedMod mod)
        {
            _mod = mod;
            LoadFromMod();
        }

        /// <summary>注册设置页，返回需要每帧调用的刷新函数（同步挡位滑块的显示/隐藏）。</summary>
        internal static Action Register(GameSpeedMod mod)
        {
            var settings = new GameSpeedSettings(mod);
            settings.AddToModSettings("GameSpeed 游戏变速", MenuType.Both);
            settings.UpdateGearVisibility();
            return settings.UpdateGearVisibility;
        }

        private void LoadFromMod()
        {
            LoadGears("speedGear", _mod.SpeedGears, SpeedDefaults, SpeedSliderMin, SpeedSliderMax, out speedGearCount);
            LoadGears("slowGear", _mod.SlowGears, SlowDefaults, SlowSliderMin, SlowSliderMax, out slowGearCount);
            (speedUpKey, speedUpModifier) = Split(_mod.SpeedUpHotkey);
            (slowDownKey, slowDownModifier) = Split(_mod.SlowDownHotkey);
            showIndicator = _mod.ShowIndicator;
            smoothSlowMotion = _mod.SmoothSlowMotion;
        }

        private void LoadGears(string prefix, float[] gears, float[] defaults, float min, float max, out int count)
        {
            count = Math.Clamp(gears.Length, 1, MaxGears);
            for (int i = 0; i < MaxGears; i++)
            {
                float v = i < gears.Length ? gears[i] : defaults[i];
                GearField(prefix, i).SetValue(this, Mathf.Clamp(v, min, max));
            }
        }

        private float[] CollectGears(string prefix, int count)
        {
            count = Math.Clamp(count, 1, MaxGears);
            var result = new float[count];
            for (int i = 0; i < count; i++)
                result[i] = (float)GearField(prefix, i).GetValue(this);
            return result;
        }

        private FieldInfo GearField(string prefix, int index) =>
            GetType().GetField(prefix + (index + 1), BindingFlags.Instance | BindingFlags.Public);

        /// <summary>只显示「挡位数」以内的挡位滑块。值没变时什么都不做，可以每帧调用。</summary>
        private void UpdateGearVisibility()
        {
            if (speedGearCount == _shownSpeedCount && slowGearCount == _shownSlowCount) return;
            _shownSpeedCount = speedGearCount;
            _shownSlowCount = slowGearCount;
            for (int i = 0; i < MaxGears; i++)
            {
                SetFieldVisible(GearField("speedGear", i), i < speedGearCount);
                SetFieldVisible(GearField("slowGear", i), i < slowGearCount);
            }
        }

        protected override void OnChange(FieldInfo field, object oldValue, object newValue)
        {
            if (field.Name == nameof(speedGearCount) || field.Name == nameof(slowGearCount))
                UpdateGearVisibility();
        }

        private static (KeyCode, int) Split(Hotkey hotkey)
        {
            if (hotkey == null) return (KeyCode.None, 0);
            int mod = hotkey.Ctrl ? 1 : hotkey.Shift ? 2 : hotkey.Alt ? 3 : 0;
            return (hotkey.Key, mod);
        }

        private static string Join(KeyCode key, int modifier)
        {
            if (key == KeyCode.None) return "None";
            return modifier is > 0 and < 4 ? $"{ModifierNames[modifier]}+{key}" : key.ToString();
        }

        protected override void OnConfirm()
        {
            _mod.ApplySettings(
                CollectGears("speedGear", speedGearCount),
                CollectGears("slowGear", slowGearCount),
                Join(speedUpKey, speedUpModifier),
                Join(slowDownKey, slowDownModifier),
                showIndicator,
                smoothSlowMotion);
        }
    }
}
