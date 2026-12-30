using UnityEngine;

namespace Driving
{
    internal static class WeaponIcons
    {
        internal static readonly Color Background = new Color32(5, 11, 21, 255);
        static readonly string[] Names = { "Силуэт", "Контур", "Комикс" };
        internal const int DefaultStyle = 2;
        internal static int Count => Names.Length;
        static Texture2D atlas;
        static GUIStyle choice;

        // Pixel bounds measured from the top left of the original 1254 x 1254 sheet.
        // Leave a margin for mip filtering without sampling the row numbers or dividers.
        static readonly Rect[] Pistols = { new(145, 38, 590, 360), new(145, 439, 590, 362), new(145, 838, 590, 378) };
        static readonly Rect[] Fists = { new(774, 42, 396, 350), new(774, 443, 396, 358), new(774, 838, 396, 378) };

        internal static Rect UV(int style, bool pistol)
        {
            var r = (pistol ? Pistols : Fists)[style];
            return new Rect(r.x / 1254f, 1f - r.yMax / 1254f, r.width / 1254f, r.height / 1254f);
        }

        internal static void Draw(Rect box, int style, bool pistol)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!atlas) atlas = Resources.Load<Texture2D>("WeaponIcons");
            var uv = UV(style, pistol);
            float scale = Mathf.Min(box.width / uv.width, box.height / uv.height);
            var target = new Rect(0, 0, uv.width * scale, uv.height * scale) { center = box.center };
            GUI.DrawTextureWithTexCoords(target, atlas, uv);
        }

        internal static int DrawSelector(float width, int selected)
        {
            choice ??= new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.LowerCenter, padding = new RectOffset(0, 0, 0, 4)
            };
            GUI.Label(new Rect(10, 2, width - 20, 22), "Иконки оружия");
            float step = (width - 14) / Count;
            for (int i = 0; i < Count; i++)
            {
                var button = new Rect(10 + i * step, 25, step - 6, 60);
                if (GUI.Toggle(button, i == selected, Names[i], choice)) selected = i;
                if (Event.current.type != EventType.Repaint) continue;
                GUI.DrawTexture(new Rect(button.x + 2, button.y + 2, button.width - 4, 36),
                    Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Background, 0f, 0f);
                float unit = Mathf.Min(1f, (button.width - 8) / 88f);
                float x = button.center.x;
                Draw(new Rect(x - 44 * unit, button.y + 4, 50 * unit, 32), i, true);
                Draw(new Rect(x + 10 * unit, button.y + 4, 34 * unit, 32), i, false);
            }
            return selected;
        }
    }
}
