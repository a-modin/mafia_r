using UnityEngine;

namespace Driving
{
    internal static class FightSettings
    {
        const string Prefix = "Driving.Fight.";
        internal const int DefaultKickPercent = 20;
        const int DefaultStamina = 4, MaxStamina = 10;
        internal static int StaminaCapacity = DefaultStamina;
        const float DefaultDrawTime = .44f;
        internal static float DrawTime = DefaultDrawTime;
        internal static float BlockWindow = .25f;
        internal static float PauseSpread = .65f;
        internal static float MissRecovery = .30f;
        internal static float BlockHesitation = .30f;
        internal static bool AutoCamera;
        internal static bool ShowHealth;
        internal static bool ShowBlood = true;
        const string IconKey = Prefix + "WeaponIcons";
        internal static int IconStyle { get; private set; } = WeaponIcons.DefaultStyle;
        static bool dirty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            LoadIconStyle();
            StaminaCapacity = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Stamina", DefaultStamina), 1, MaxStamina);
            ShowBlood = PlayerPrefs.GetInt(Prefix + "ShowBlood", 1) != 0;
            ShowHealth = PlayerPrefs.GetInt(Prefix + "ShowHealth", 0) != 0;
            AutoCamera = PlayerPrefs.GetInt(Prefix + "AutoCamera", 0) != 0;
            DrawTime = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Draw", DefaultDrawTime), .2f, 1.5f);
            BlockWindow = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Block", .25f), .1f, .6f);
            PauseSpread = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Spread", .65f), 0f, 1.5f);
            MissRecovery = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "MissRecovery", .3f), 0f, 1.5f);
            BlockHesitation = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Hesitation", .3f), 0f, 1.5f);
            foreach (var control in BloodControls) control.Load();
            dirty = false;
        }

        internal sealed class BloodSlider
        {
            readonly string key, label;
            readonly int min, max;
            readonly bool percent;
            internal readonly int Default;
            internal int Value;
            internal float Factor => Value * .01f;
            internal float MaxFactor => max * .01f;

            internal BloodSlider(string name, string label, int initial, int min, int max, bool percent = true)
            {
                key = Prefix + "Shot." + name;
                this.label = label;
                Default = Value = initial;
                this.min = min;
                this.max = max;
                this.percent = percent;
            }

            internal void Load() => Value = Mathf.Clamp(PlayerPrefs.GetInt(key, Default), min, max);

            internal void Set(int next)
            {
                if (next == Value) return;
                Value = next;
                PlayerPrefs.SetInt(key, next);
                dirty = true;
            }

            internal void Draw(int row)
            {
                int y = 77 + row * 29;
                GUI.Label(new Rect(13, y, 132, 23), label);
                Set(Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(145, y + 5, 131, 18), Value, min, max)));
                GUI.Label(new Rect(283, y, 52, 23), percent ? $"{Value}%" : $"до {Value}");
            }
        }

        internal static readonly BloodSlider EntryDrops = new("Entry", "Капли на входе", 14, 0, 100, false);
        internal static readonly BloodSlider ExitDrops = new("Exit", "Капли на выходе", 32, 0, 200, false);
        internal static readonly BloodSlider FineDrops = new("Fine", "Доля мелких", 20, 0, 100);
        internal static readonly BloodSlider DropSize = new("Size", "Размер капель", 100, 25, 200);
        internal static readonly BloodSlider DropSpeed = new("Speed", "Скорость вылета", 100, 10, 200);
        internal static readonly BloodSlider DropSpread = new("Spread", "Разброс", 100, 0, 200);
        internal static readonly BloodSlider BlotSize = new("Blot", "Размер клякс", 100, 25, 250);
        internal static readonly BloodSlider BlotTail = new("Tail", "Длина следа", 100, 0, 200);
        internal static readonly BloodSlider[] BloodControls = {
            EntryDrops, ExitDrops, FineDrops, DropSize, DropSpeed, DropSpread, BlotSize, BlotTail
        };

        internal static void DrawShotBlood(BoxingBlood spray)
        {
            Toggle(new Rect(13, 49, 314, 24), "Показывать кровь", "ShowBlood", ref ShowBlood);
            int size = BlotSize.Value, tail = BlotTail.Value;
            for (int i = 0; i < BloodControls.Length; i++) BloodControls[i].Draw(i);
            GUI.Label(new Rect(13, 305, 316, 24), "Размер и длина видны сразу на полу");
            if (GUI.Button(new Rect(12, 335, 152, 30), "Очистить пол") && spray) spray.ClearStains();
            if (GUI.Button(new Rect(174, 335, 154, 30), "По умолчанию"))
                foreach (var control in BloodControls) control.Set(control.Default);
            if (spray && (size != BlotSize.Value || tail != BlotTail.Value)) spray.RefreshStains();
            if (GUIUtility.hotControl == 0) Save();
        }

        internal static void LoadIconStyle()
        {
            int saved = PlayerPrefs.GetInt(IconKey, WeaponIcons.DefaultStyle);
            IconStyle = saved >= 0 && saved < WeaponIcons.Count ? saved : WeaponIcons.DefaultStyle;
        }

        internal static void SetIconStyle(int style)
        {
            if (style == IconStyle || style < 0 || style >= WeaponIcons.Count) return;
            IconStyle = style;
            PlayerPrefs.SetInt(IconKey, style);
            dirty = true;
        }

        internal const float PanelHeight = 308f;

        internal static void Draw(Rect area, PistolController gun = null)
        {
            GUI.BeginGroup(area, GUI.skin.box);
            SetIconStyle(WeaponIcons.DrawSelector(area.width, IconStyle));
            bool compact = area.width < 450;
            Slider(area.width, 0, "Замах соперника", "Draw", ref DrawTime, .2f, 1.5f);
            Slider(area.width, 1, "Окно блока", "Block", ref BlockWindow, .1f, .6f);
            Slider(area.width, 2, "Разброс паузы", "Spread", ref PauseSpread, 0f, 1.5f);
            Slider(area.width, 3, compact ? "Откат блока" : "Откат после неудачного блока", "MissRecovery", ref MissRecovery, 0f, 1.5f);
            Slider(area.width, 4, compact ? "Заминка при блоке" : "Заминка соперника при блоке", "Hesitation", ref BlockHesitation, 0f, 1.5f);
            int capacity = (int)SliderRow(area.width, 5, compact ? "Выносливость" : "Выносливость (удары)", StaminaCapacity, 1, MaxStamina, whole: true);
            if (capacity != StaminaCapacity)
            {
                StaminaCapacity = capacity;
                PlayerPrefs.SetInt(Prefix + "Stamina", capacity);
                dirty = true;
            }
            float half = area.width * .5f;
            Toggle(new Rect(10, area.height - 58, half - 10, 24), "Автокамера в бою", "AutoCamera", ref AutoCamera);
            Toggle(new Rect(half, area.height - 58, half - 6, 24), "Полоски здоровья", "ShowHealth", ref ShowHealth);
            Toggle(new Rect(10, area.height - 30, half - 10, 24), "Кровь", "ShowBlood", ref ShowBlood);
            if (gun)
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && !SceneModeSwitch.IsPaused && (gun.Selected || gun.CanEquip);
                if (GUI.Button(new Rect(half, area.height - 31, half - 8, 25),
                    gun.Selected ? "Убрать ТТ · G" : "Режим стрельбы · G", FlatButtons.Style(gun.Selected)))
                    gun.ToggleShooting();
                GUI.enabled = enabled;
            }
            GUI.EndGroup();
            if (GUIUtility.hotControl == 0) Save();
        }

        static void Toggle(Rect rect, string label, string key, ref bool value)
        {
            bool next = GUI.Toggle(rect, value, label);
            if (next == value) return;
            value = next;
            PlayerPrefs.SetInt(Prefix + key, value ? 1 : 0);
            dirty = true;
        }

        static void Slider(float width, int row, string label, string key, ref float value, float min, float max)
        {
            float next = SliderRow(width, row, label, value, min, max);
            if (Mathf.Approximately(next, value)) return;
            value = next;
            PlayerPrefs.SetFloat(Prefix + key, value);
            dirty = true;
        }

        static float SliderRow(float width, int row, string label, float value, float min, float max, bool whole = false)
        {
            float left = width < 450 ? 145 : 220;
            float y = 90 + row * 26;
            GUI.Label(new Rect(10, y, left - 10, 23), label);
            float next = GUI.HorizontalSlider(new Rect(left, y + 5, width - left - 66, 18), value, min, max);
            next = whole ? Mathf.Round(next) : Mathf.Round(next * 20f) / 20f;
            GUI.Label(new Rect(width - 61, y, 58, 23), whole ? $"{next:0}" : $"{next:0.00} с");
            return next;
        }

        internal static void Save()
        {
            if (!dirty) return;
            PlayerPrefs.Save();
            dirty = false;
        }
    }
}
