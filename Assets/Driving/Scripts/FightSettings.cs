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
        internal static bool ShowHealth = true;
        internal static bool ShowBlood = true;
        static bool dirty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            StaminaCapacity = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Stamina", DefaultStamina), 1, MaxStamina);
            ShowBlood = PlayerPrefs.GetInt(Prefix + "ShowBlood", 1) != 0;
            ShowHealth = PlayerPrefs.GetInt(Prefix + "ShowHealth", 1) != 0;
            AutoCamera = PlayerPrefs.GetInt(Prefix + "AutoCamera", 0) != 0;
            DrawTime = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Draw", DefaultDrawTime), .2f, 1.5f);
            BlockWindow = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Block", .25f), .1f, .6f);
            PauseSpread = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Spread", .65f), 0f, 1.5f);
            MissRecovery = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "MissRecovery", .3f), 0f, 1.5f);
            BlockHesitation = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Hesitation", .3f), 0f, 1.5f);
            dirty = false;
        }

        const float CompactWidth = 450f;
        internal static float PanelHeight(float width) => width < CompactWidth ? 308f : 227f;

        internal static void Draw(Rect area)
        {
            GUI.BeginGroup(area, GUI.skin.box);
            Slider(area.width, 0, "Замах соперника", "Draw", ref DrawTime, .2f, 1.5f);
            Slider(area.width, 1, "Окно блока", "Block", ref BlockWindow, .1f, .6f);
            Slider(area.width, 2, "Разброс паузы", "Spread", ref PauseSpread, 0f, 1.5f);
            Slider(area.width, 3, "Откат после неудачного блока", "MissRecovery", ref MissRecovery, 0f, 1.5f);
            Slider(area.width, 4, "Заминка соперника при блоке", "Hesitation", ref BlockHesitation, 0f, 1.5f);
            int capacity = (int)SliderRow(area.width, 5, "Выносливость (удары)", StaminaCapacity, 1, MaxStamina, whole: true);
            if (capacity != StaminaCapacity)
            {
                StaminaCapacity = capacity;
                PlayerPrefs.SetInt(Prefix + "Stamina", capacity);
                dirty = true;
            }
            float half = area.width * .5f;
            Toggle(new Rect(10, area.height - 58, half - 10, 24), "Автокамера в бою", "AutoCamera", ref AutoCamera);
            Toggle(new Rect(half, area.height - 58, half - 6, 24), "Полоски здоровья", "ShowHealth", ref ShowHealth);
            Toggle(new Rect(10, area.height - 30, area.width - 20, 24), "Кровь", "ShowBlood", ref ShowBlood);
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
            bool stacked = width < CompactWidth;
            float y = 5 + row * (stacked ? 40 : 27);
            GUI.Label(new Rect(10, y, 210, 23), label);
            float next = GUI.HorizontalSlider(stacked ? new Rect(10, y + 22, width - 20, 18)
                : new Rect(220, y + 6, width - 292, 18), value, min, max);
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
