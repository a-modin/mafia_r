using UnityEngine;

namespace Driving
{
    // Scope the game skin to one OnGUI call without modifying Unity's built-in skin.
    internal readonly struct FlatButtons : System.IDisposable
    {
        static GUISkin skin;
        static GUIStyle primary;
        readonly GUISkin previous;

        static readonly Color Normal = new(.17f, .18f, .20f);
        static readonly Color Hover = new(.25f, .26f, .28f);
        internal static readonly Color Selected = new(1f, .79f, .18f);
        internal static readonly Color Ink = new(.10f, .09f, .05f);
        static readonly Color Pressed = new(.89f, .66f, .09f);

        internal static FlatButtons Use() => new(GUI.skin);

        FlatButtons(GUISkin current)
        {
            previous = current;
            if (!skin)
            {
                skin = Object.Instantiate(current);
                skin.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
                var style = skin.button;
                style.border = new RectOffset(5, 5, 5, 5);
                var normal = Background(Normal);
                var hover = Background(Hover);
                var selected = Background(Selected);
                var pressed = Background(Pressed);
                Set(style.normal, normal, new Color(.87f, .91f, .96f));
                Set(style.hover, hover, Color.white);
                Set(style.focused, hover, Color.white);
                Set(style.active, pressed, Ink);
                Set(style.onNormal, selected, Ink);
                Set(style.onHover, selected, Ink);
                Set(style.onFocused, selected, Ink);
                Set(style.onActive, pressed, Ink);
                primary = Highlight(style);
                StyleScrollBar(skin, selected);
                StyleControls(skin);
            }
            GUI.skin = skin;
        }

        internal static void StyleControls(GUISkin target)
        {
            var rail = new GUIStyle(target.horizontalSlider)
            {
                fixedHeight = 16, border = new RectOffset(3,3,0,0),
                padding = new RectOffset(0,0,1,1), overflow = new RectOffset()
            };
            var handle = new GUIStyle(target.horizontalSliderThumb)
            {
                fixedWidth = 14, fixedHeight = 14,
                border = new RectOffset(), padding = new RectOffset(), overflow = new RectOffset()
            };
            var light = new Color(1f,.88f,.47f);
            SliderStates(rail, Rail(new Color(.35f,.38f,.43f)), Rail(new Color(.48f,.51f,.56f)));
            SliderStates(handle, Disc(Selected), Disc(light));
            target.horizontalSlider = rail;
            target.horizontalSliderThumb = handle;

            // Reserve the entire icon in the top-left slice. Only transparent
            // pixels stretch when Unity lays out a wider or taller label.
            var toggle = new GUIStyle(target.toggle)
            {
                fixedHeight = 22, border = new RectOffset(18,0,20,0),
                overflow = new RectOffset(), padding = new RectOffset(22,0,3,0),
                alignment = TextAnchor.UpperLeft
            };
            var empty = CheckBox(false, new Color(.57f,.61f,.67f));
            var outline = CheckBox(false, Selected);
            var tick = CheckBox(true, Selected);
            var bright = CheckBox(true, light);
            var text = new Color(.9f,.92f,.96f);
            Set(toggle.normal, empty, text);
            Set(toggle.hover, outline, Color.white);
            Set(toggle.focused, outline, Color.white);
            Set(toggle.active, bright, Color.white);
            Set(toggle.onNormal, tick, text);
            Set(toggle.onHover, bright, Color.white);
            Set(toggle.onFocused, bright, Color.white);
            Set(toggle.onActive, outline, Color.white);
            target.toggle = toggle;
        }

        static void SliderStates(GUIStyle style, Texture2D normal, Texture2D hover)
        {
            Set(style.normal, normal, Color.white);
            Set(style.hover, hover, Color.white);
            Set(style.focused, hover, Color.white);
            Set(style.active, hover, Color.white);
        }

        // Rasterize once when the skin is created. Only the edges are antialiased.
        static Texture2D Icon(int size, System.Func<Vector2,Color> sample)
        {
            var texture = new Texture2D(size,size,TextureFormat.RGBA32,false)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            for (int y=0; y<size; y++)
            for (int x=0; x<size; x++)
                texture.SetPixel(x,size-1-y,sample(new Vector2(x+.5f,y+.5f)));
            texture.Apply(false);
            return texture;
        }

        static float Stroke(Vector2 p, Vector2 a, Vector2 b)
        {
            var line = b-a;
            float t = Mathf.Clamp01(Vector2.Dot(p-a,line)/line.sqrMagnitude);
            return Vector2.Distance(p,a+line*t);
        }

        static Texture2D Rail(Color colour) => Icon(16,p =>
        {
            colour.a = Mathf.Clamp01(2.5f-Stroke(p,new(2,8),new(14,8)));
            return colour;
        });

        static Texture2D Disc(Color colour) => Icon(14,p =>
        {
            colour.a = Mathf.Clamp01(7.5f-Vector2.Distance(p,new(7,7)));
            return colour;
        });

        static Texture2D CheckBox(bool on, Color colour) => Icon(22,p =>
        {
            var corner = new Vector2(Mathf.Max(0,Mathf.Abs(p.x-9)-5),Mathf.Max(0,Mathf.Abs(p.y-11)-5));
            float edge = 3.5f-corner.magnitude;
            Color fill = Color.Lerp(colour,Normal,Mathf.Clamp01(edge-1.5f));
            if (on)
            {
                float check = Mathf.Min(Stroke(p,new(5,11),new(8,14)),Stroke(p,new(8,14),new(13,8)));
                fill = Color.Lerp(colour,Ink,Mathf.Clamp01(1.6f-check));
            }
            fill.a = Mathf.Clamp01(edge);
            return fill;
        });

        static void StyleScrollBar(GUISkin target, Texture2D accent)
        {
            float width = Mathf.Round(target.verticalScrollbar.fixedWidth * .5f);
            var track = new GUIStyle { fixedWidth = width, margin = new RectOffset(3, 0, 0, 0) };
            var thumb = new GUIStyle { fixedWidth = width, padding = new RectOffset(0, 0, 8, 8) };
            var rail = Background(new Color(.085f, .09f, .10f));
            var handle = Background(new Color(.46f, .48f, .51f));
            var hover = Background(new Color(.65f, .67f, .69f));
            foreach (var style in new[] { track, thumb })
            {
                style.border = new RectOffset(3, 3, 5, 5);
                style.normal.background = style == track ? rail : handle;
                style.hover.background = style == track ? rail : hover;
                style.active.background = style == track ? rail : accent;
                style.focused.background = style.normal.background;
            }
            target.verticalScrollbar = track;
            target.verticalScrollbarThumb = thumb;
            target.verticalScrollbarUpButton = new GUIStyle();
            target.verticalScrollbarDownButton = new GUIStyle();
        }

        public void Dispose() => GUI.skin = previous;

        internal static GUIStyle Style(bool highlighted) => highlighted ? primary : skin.button;

        internal static GUIStyle Highlight(GUIStyle style) => new(style)
        {
            normal = style.onNormal, hover = style.onHover, focused = style.onFocused
        };

        static void Set(GUIStyleState state, Texture2D texture, Color text)
        {
            state.background = texture;
            state.textColor = text;
#if UNITY_EDITOR
            state.scaledBackgrounds = System.Array.Empty<Texture2D>();
#endif
        }

        // Nine-slice the corners so the fill stays solid at every button size.
        internal static Texture2D Background(Color fill)
        {
            const int size = 12;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild, wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x - 5.5f) - 1);
                float dy = Mathf.Max(0, Mathf.Abs(y - 5.5f) - 1);
                fill.a = Mathf.Clamp01(5.5f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, fill);
            }
            texture.Apply(false);
            return texture;
        }
    }
}
