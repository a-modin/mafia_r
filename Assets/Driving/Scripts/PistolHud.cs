using UnityEngine;

namespace Driving
{
    internal sealed class PistolHud
    {
        const float WeaponHeight = 80f;
        const float AmmoTop = WeaponHeight + 12f;
        static readonly Color Brass = new(1f, .77f, .36f);
        static readonly Color Empty = new(.28f, .32f, .37f);
        static readonly Color Muted = new(.74f, .79f, .84f);
        GUIStyle label, count, model;

        static void Fill(float x, float y, float width, float height, Color color)
        {
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
        }

        bool hidden;

        internal void ShowWeapon() => hidden = false;

        internal static Rect WeaponRect(bool pistol, out float scale)
        {
            scale = Mathf.Min(Mathf.Clamp(Screen.height / 900f, .9f, 1.6f), Screen.width / 252f);
            float top = !SceneModeSwitch.InterfaceVisible ? 12 :
                SceneModeSwitch.ToolbarArea.x > 12 + 224 * scale ? 50 : SceneModeSwitch.ControlsBottom + 8;
            return new Rect(12, top, (pistol ? 224 : 100) * scale, (pistol ? WeaponHeight : 100) * scale);
        }

        internal bool OverWeapon(Vector2 pixel, bool pistol) =>
            !hidden && WeaponRect(pistol, out _).Contains(pixel);

        internal bool TryDismiss(Vector2 pixel, int button, bool pistol)
        {
            if (button != 0 || !OverWeapon(pixel, pistol)) return false;
            hidden = true;
            return true;
        }

        internal void Draw(PistolAmmo ammo)
        {
            bool pistol = ammo != null;
            var e = Event.current;
            if (e.type == EventType.MouseDown && Cursor.visible && Cursor.lockState != CursorLockMode.Locked &&
                TryDismiss(e.mousePosition, e.button, pistol)) e.Use();
            if (e.type != EventType.Repaint || (hidden && !pistol)) return;
            var area = WeaponRect(pistol, out float scale);
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
            count ??= new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            model ??= new GUIStyle(label) { fontSize = 13, fontStyle = FontStyle.Bold };
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(area.x, area.y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            label.normal.textColor = Muted;
            if (!hidden) DrawWeapon(pistol);
            if (pistol)
            {
                GUI.BeginGroup(new Rect(0, AmmoTop, 224, 77));
                DrawAmmo(ammo);
                GUI.EndGroup();
            }
            GUI.matrix = matrix;
        }

        void DrawWeapon(bool pistol)
        {
            Fill(0, 0, pistol ? 224 : 100, pistol ? WeaponHeight : 100, WeaponIcons.Background);
            Fill(0, 0, 3, pistol ? WeaponHeight : 100, Brass);
            WeaponIcons.Draw(pistol ? new Rect(10, 6, 110, 68) : new Rect(14, 6, 74, 68),
                FightSettings.IconStyle, pistol);
            GUI.Label(pistol ? new Rect(118, 40, 100, 24) : new Rect(2, 72, 98, 24),
                GamepadControls.Connected ? "L1 / R1" : "Колесо / G", label);
            if (pistol)
            {
                model.normal.textColor = Color.white;
                GUI.Label(new Rect(118, 17, 100, 24), "ТТ / TYPE 54", model);
            }
        }

        void DrawAmmo(PistolAmmo ammo)
        {
            Fill(0, 0, 224, 50, WeaponIcons.Background);
            count.normal.textColor = Color.white;
            int loaded = ammo.InWeapon;
            GUI.Label(new Rect(7, 11, 28, 28), loaded.ToString(), count);
            Fill(165, 8, 1, 34, Empty);
            GUI.Label(new Rect(166, 2, 58, 20), "ВСЕГО", label);
            GUI.Label(new Rect(166, 19, 58, 28), ammo.Total.ToString(), count);
            // A tactical reload can leave a ninth round ready to fire.
            int slots = Mathf.Max(PistolAmmo.Capacity, loaded);
            for (int i = 0; i < slots; i++)
            {
                Color color = i < loaded ? Brass : Empty;
                float x = 38 + i * 14;
                Fill(x + 1, 16, 5, 3, color);
                Fill(x, 19, 7, 11, color);
                Fill(x, 31, 7, 2, color);
            }
            var status = ammo.Reloading ? "Перезарядка" : ammo.Total == 0 ? "Нет патронов" :
                !ammo.HasMagazine ? "Без магазина" : null;
            if (status != null)
            {
                Fill(0, 50, 224, 27, WeaponIcons.Background);
                label.normal.textColor = Brass;
                GUI.Label(new Rect(0, 49, 224, 21), status, label);
                if (ammo.Reloading) Fill(0, 74, 224 * ammo.Progress, 3, Brass);
            }
        }
    }
}
