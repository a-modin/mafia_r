using UnityEngine;

namespace Driving
{
    internal sealed class PistolHud
    {
        static readonly Color Brass = new(1f, .77f, .36f);
        static readonly Color Empty = new(.28f, .32f, .37f);
        static readonly Color Muted = new(.74f, .79f, .84f);
        GUIStyle label, count, weapon, shortcut;

        static void Fill(float x, float y, float width, float height, Color color)
        {
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
        }

        internal void Draw(PistolAmmo ammo)
        {
            if (Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            count ??= new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            weapon ??= new GUIStyle(count) { fontSize = 15 };
            shortcut ??= new GUIStyle(label) { alignment = TextAnchor.MiddleRight };
            float scale = Mathf.Min(Mathf.Clamp(Screen.height / 900f, .9f, 1.6f), Screen.width / 252f);
            float top = SceneModeSwitch.ToolbarArea.x > 12 + 224 * scale ? 50 : SceneModeSwitch.ControlsBottom + 8;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(12, top, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            Fill(0, 0, 224, ammo == null ? 36 : 120, new Color(.035f, .052f, .078f, .93f));
            Fill(0, 0, 3, 36, Brass);
            weapon.normal.textColor = Color.white;
            shortcut.normal.textColor = Muted;
            GUI.Label(new Rect(10, 4, 115, 28), ammo == null ? "Кулак" : "Пистолет", weapon);
            GUI.Label(new Rect(119, 5, 95, 26), GamepadControls.Connected ? "L1 / R1" : "Колесо / G", shortcut);
            if (ammo == null)
            {
                GUI.matrix = matrix;
                return;
            }
            Fill(10, 35, 204, 1, Empty);
            GUI.matrix *= Matrix4x4.Translate(new Vector3(0, 36, 0));
            label.normal.textColor = Muted;
            GUI.Label(new Rect(10, 4, 115, 20), "ТТ  /  TYPE 54", label);
            GUI.Label(new Rect(165, 4, 55, 20), "ВСЕГО", label);
            count.normal.textColor = Color.white;
            int loaded = ammo.InWeapon;
            GUI.Label(new Rect(9, 21, 112, 28), loaded.ToString(), count);
            GUI.Label(new Rect(165, 21, 55, 28), ammo.Total.ToString(), count);
            Fill(150, 11, 1, 59, Empty);
            // A tactical reload can leave a ninth round ready to fire.
            int slots = Mathf.Max(PistolAmmo.Capacity, loaded);
            for (int i = 0; i < slots; i++)
            {
                Color color = i < loaded ? Brass : Empty;
                float x = 14 + i * 14;
                Fill(x + 1, 53, 5, 3, color);
                Fill(x, 56, 7, 11, color);
                Fill(x, 68, 7, 2, color);
            }
            var status = ammo.Reloading ? "Перезарядка" : ammo.Total == 0 ? "Нет патронов" :
                !ammo.HasMagazine ? "Без магазина" : null;
            if (status != null)
            {
                Fill(0, 84, 224, 27, new Color(.035f, .052f, .078f, .93f));
                label.normal.textColor = Brass;
                GUI.Label(new Rect(10, 81, 200, 21), status, label);
                if (ammo.Reloading) Fill(0, 108, 224 * ammo.Progress, 3, Brass);
            }
            GUI.matrix = matrix;
        }
    }
}
