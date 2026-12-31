using UnityEngine;

namespace Driving
{
    internal sealed class FpsGraph
    {
        const int Width = 120, Height = 72;
        const int PanelHeight = Height + 10;
        internal const int BottomSpace = PanelHeight + 10;
        const float Threshold = 40f;
        static readonly Color32 Low = new(255, 82, 82, 255);
        static readonly Color32 Normal = new(101, 238, 193, 255);
        readonly float[] history = new float[Width];
        readonly Color32[] pixels = new Color32[Width * Height];
        int count, frames;
        float elapsed;
        Texture2D trace;
        GUIStyle style;
        string label = "… FPS";
        bool dirty;

        internal void Tick(float dt)
        {
            elapsed += dt;
            frames++;
            if (elapsed < .1f) return;
            float fps = frames / elapsed;
            frames = 0;
            elapsed = 0;
            if (count == Width)
                System.Array.Copy(history, 1, history, 0, Width - 1);
            else count++;
            history[count - 1] = fps;
            label = $"{Mathf.FloorToInt(fps)} FPS";
            dirty = true;
        }

        internal Color32[] Rasterize()
        {
            System.Array.Clear(pixels, 0, pixels.Length);
            float ceiling = 80;
            for (int i = 0; i < count; i++)
                ceiling = Mathf.Max(ceiling, history[i]);
            float scale = (Height - 2) / ceiling;
            int previous = 0;
            for (int i = 0; i < count; i++)
            {
                int x = Width - count + i;
                int y = Mathf.RoundToInt(history[i] * scale);
                if (i == 0) previous = y;
                // Colour each part of a crossing by its height above the baseline.
                for (int row = Mathf.Min(previous, y); row <= Mathf.Max(previous, y); row++)
                {
                    bool low = row == y ? history[i] < Threshold : row < Threshold * scale;
                    pixels[row * Width + x] = pixels[(row + 1) * Width + x] = low ? Low : Normal;
                }
                previous = y;
            }
            return pixels;
        }

        internal void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!trace)
            {
                trace = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                    { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                dirty = true;
            }
            if (dirty)
            {
                trace.SetPixels32(Rasterize());
                trace.Apply(false);
                dirty = false;
            }
            style ??= new GUIStyle(GUI.skin.label)
                { fontSize = 12, alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            style.normal.textColor = count > 0 && history[count - 1] < Threshold ? Low : Color.white;
            int x = Screen.width - 206, y = Screen.height - BottomSpace;
            var color = GUI.color;
            GUI.color = new Color(.025f, .045f, .065f, .82f);
            GUI.DrawTexture(new Rect(x, y, 194, PanelHeight), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(x + 6, y + 5, Width, Height), trace);
            GUI.Label(new Rect(x + 126, y, 64, PanelHeight), label, style);
            GUI.color = color;
        }

        internal void Dispose()
        {
            if (trace) Object.Destroy(trace);
        }
    }
}
