using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [Serializable]
    internal sealed class KioskPreview
    {
        static readonly string[] Names = { "Исходная", "Вишнёвая", "Охра", "Зелёная", "Синяя", "Кремовая" };
        static readonly Color32[] Colours = {
            new(0, 0, 0, 0), new(148, 57, 55, 255), new(185, 128, 52, 255),
            new(59, 117, 77, 255), new(55, 91, 158, 255), new(202, 189, 154, 255)
        };

        internal const float BaseWidth = 3.2f, MaxWidth = 4.8f;
        [SerializeField] Transform root, fixtures, groceries;
        [SerializeField] KioskPress press;
        internal bool IsPress => press.gameObject.activeSelf;
        internal const float SplitWidth = 4.3f;
        const float PostWidth = .026f;
        [SerializeField] List<Row> rows = new();
        [SerializeField] List<Item> lights = new();
        [SerializeField] List<Item> posts = new();

        [Serializable]
        internal struct Settings
        {
            public bool press;
            public int colour;
            public float wear, width;

            // Old layouts have no kiosk settings and deserialize width as zero.
            internal float Width => Mathf.Clamp(width, BaseWidth, MaxWidth);
            internal int Colour => Mathf.Clamp(colour, 0, Colours.Length - 1);

            internal bool Draw(GUIStyle button, GUIStyle label)
            {
                bool changed = false;
                if (GUILayout.Button(press ? "Тип · Пресса  ›" : "Тип · Продукты  ›", button))
                {
                    press = !press;
                    changed = true;
                }
                if (GUILayout.Button("Цвет обшивки · " + Names[Colour] + "  ›", button))
                {
                    colour = (Colour + 1) % Colours.Length;
                    changed = true;
                }
                GUILayout.Label($"Износ обшивки · {wear:P0}", label);
                float nextWear = GUILayout.HorizontalSlider(wear, 0, 1);
                GUILayout.Label($"Ширина · {Width:0.00} м · {(Width >= SplitWidth ? 5 : 3)} секц.", label);
                float nextWidth = GUILayout.HorizontalSlider(Width, BaseWidth, MaxWidth);
                changed |= !Mathf.Approximately(wear, nextWear) || !Mathf.Approximately(Width, nextWidth);
                wear = nextWear;
                width = nextWidth;
                return changed;
            }
        }

        internal Settings Current => new() { press = IsPress, colour = colour, wear = Wear, width = Width };

        internal void Apply(Settings settings)
        {
            if (settings.Colour != colour) SetColour(settings.Colour);
            if (!Mathf.Approximately(settings.wear, Wear)) SetWear(settings.wear);
            if (!Mathf.Approximately(settings.Width, Width)) SetWidth(settings.Width);
            if (settings.press != IsPress) SetPress(settings.press);
        }

        // World-space renderer bounds widen when a placed kiosk turns.
        // Measure the stock, dividers and shelves in the kiosk's own axes.
        static Bounds LocalBounds(MeshRenderer renderer, Transform space)
        {
            var matrix = space.worldToLocalMatrix * renderer.localToWorldMatrix;
            var bounds = renderer.localBounds;
            var e = bounds.extents;
            var result = new Bounds(matrix.MultiplyPoint3x4(bounds.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                result.Encapsulate(matrix.MultiplyPoint3x4(bounds.center + new Vector3(
                    (i & 1) == 0 ? e.x : -e.x, (i & 2) == 0 ? e.y : -e.y, (i & 4) == 0 ? e.z : -e.z)));
            return result;
        }

        [Serializable]
        struct Item
        {
            public Transform transform;
            public float centre, width, offset;

            public Item(MeshRenderer renderer, Transform fixtures)
            {
                transform = renderer.transform;
                transform.SetParent(fixtures, true);
                var bounds = LocalBounds(renderer, fixtures);
                centre = bounds.center.x;
                width = bounds.size.x;
                offset = transform.localPosition.x - centre;
            }

            public void Move(float x)
            {
                var position = transform.localPosition;
                position.x = x + offset;
                transform.localPosition = position;
            }
        }

        [Serializable]
        sealed class Row
        {
            public List<Item> stock = new();
            public float centre, width;
            public bool side;
            public int originalCount;

            public void Prepare(Transform fixtures)
            {
                stock.Sort((a, b) => a.centre.CompareTo(b.centre));
                originalCount = stock.Count;
                // Create the reserve before the viewer caches textured and wireframe materials.
                for (int i = 0; i < Mathf.CeilToInt(originalCount * (MaxWidth / BaseWidth - 1f)); i++)
                {
                    var copy = UnityEngine.Object.Instantiate(stock[i].transform, fixtures, false);
                    stock.Add(new Item(copy.GetComponent<MeshRenderer>(), fixtures));
                    copy.gameObject.SetActive(false);
                }
            }

            public void Layout(float factor, bool split)
            {
                float middle = centre * factor;
                float span = width * factor;
                int used = 0;
                if (factor == 1f)
                {
                    for (; used < originalCount; used++) stock[used].Move(stock[used].centre);
                }
                else if (side && split)
                {
                    float half = (span - PostWidth) * .5f;
                    used = Fill(0, middle - span * .5f, half);
                    used = Fill(used, middle + PostWidth * .5f, half);
                }
                else used = Fill(0, middle - span * .5f, span);

                for (int i = 0; i < stock.Count; i++)
                    if (stock[i].transform.gameObject.activeSelf != (i < used))
                        stock[i].transform.gameObject.SetActive(i < used);
            }

            int Fill(int first, float start, float span)
            {
                int end = first;
                float occupied = 0;
                // Keep the original density, but never overlap wide packages.
                int target = Mathf.RoundToInt(originalCount * span / width);
                while (end < stock.Count && end - first < target &&
                       occupied + stock[end].width + .002f * (end - first) <= span)
                    occupied += stock[end++].width;

                float gap = (span - occupied) / (end - first + 1);
                float x = start + gap;
                for (int i = first; i < end; i++)
                {
                    stock[i].Move(x + stock[i].width * .5f);
                    x += stock[i].width + gap;
                }
                return end;
            }
        }

        internal float Width => root.localScale.x * BaseWidth;
        internal float Wear => siding.GetFloat("_Wear");
        [SerializeField] Material siding;
        [SerializeField] int colour;
        internal string ColourName => Names[colour];

        internal KioskPreview(GameObject kiosk)
        {
            root = kiosk.transform;
            fixtures = new GameObject("Товары и светильники").transform;
            fixtures.SetParent(root, false);
            groceries = new GameObject("Продукты").transform;
            groceries.SetParent(fixtures, false);
            press = new GameObject("Пресса").AddComponent<KioskPress>();
            press.transform.SetParent(fixtures, false);
            press.Initialize();
            press.gameObject.SetActive(false);
            var renderers = kiosk.GetComponentsInChildren<MeshRenderer>(true);
            var shelves = new Dictionary<(string bay, int level), Row>();
            foreach (var renderer in renderers)
            {
                if (renderer.name.StartsWith("ExteriorLamp_", StringComparison.Ordinal))
                {
                    lights.Add(new Item(renderer, fixtures));
                    continue;
                }
                if (renderer.name.StartsWith("Stock_", StringComparison.Ordinal))
                {
                    var bounds = LocalBounds(renderer, root);
                    float x = bounds.center.x;
                    string bay = x > .45f ? "Left" : x < -.5f ? "Right" : "Center";
                    // Stacked packets share a shelf, but each tier needs its own row.
                    var key = (bay, Mathf.RoundToInt(bounds.min.y * 20));
                    if (!shelves.TryGetValue(key, out var row))
                    {
                        var shelf = LocalBounds(Array.Find(renderers, r => r.name == $"Shelf_{bay}_1"), root);
                        row = new Row { centre = shelf.center.x,
                            width = shelf.size.x, side = bay != "Center" };
                        shelves.Add(key, row);
                        rows.Add(row);
                    }
                    row.stock.Add(new Item(renderer, groceries));
                    continue;
                }
                var source = renderer.sharedMaterial;
                if (!source || !source.mainTexture || source.mainTexture.name != "Kiosk_BaseColor") continue;
                if (!siding)
                    siding = new Material(source) { shader = Resources.Load<Shader>("KioskSiding") };
                renderer.sharedMaterial = siding;
            }
            foreach (var row in rows) row.Prepare(groceries);
            foreach (var bay in new[] { "Left", "Right" })
            {
                var reveal = Array.Find(renderers, r => r.name == $"Display_{bay}_LeftReveal");
                var shelf = Array.Find(renderers, r => r.name == $"Shelf_{bay}_1");
                var post = new GameObject("Стойка витрины " + bay);
                post.transform.SetParent(fixtures, false);
                var revealBounds = LocalBounds(reveal, root);
                post.transform.localPosition = revealBounds.center;
                var panel = UnityEngine.Object.Instantiate(reveal, reveal.transform.parent, false);
                panel.transform.SetParent(post.transform, true);
                post.transform.localScale = new Vector3(PostWidth / revealBounds.size.x, 1, 1);
                float centre = LocalBounds(shelf, root).center.x;
                posts.Add(new Item { transform = post.transform, centre = centre });
                post.SetActive(false);
            }
        }

        internal void SetPress(bool enabled)
        {
            groceries.gameObject.SetActive(!enabled);
            press.gameObject.SetActive(enabled);
            siding.SetFloat("_Press", enabled ? 1f : 0f);
            if (enabled)
            {
                siding.SetTexture("_PressSign", Resources.Load<Texture2D>("KioskPressSign"));
                press.Layout(root.localScale.x, Width >= SplitWidth ? PostWidth : 0f);
            }
        }

        internal void NextColour() => SetColour((colour + 1) % Colours.Length);

        void SetColour(int index)
        {
            colour = index;
            siding.SetColor("_Paint", Colours[colour]);
        }

        internal void Release()
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(siding);
            else UnityEngine.Object.DestroyImmediate(siding);
        }

        internal void SetWear(float value) => siding.SetFloat("_Wear", Mathf.Clamp01(value));

        internal void SetWidth(float metres)
        {
            float factor = Mathf.Clamp(metres, BaseWidth, MaxWidth) / BaseWidth;
            root.localScale = new Vector3(factor, 1, 1);
            siding.SetFloat("_WidthScale", factor);
            fixtures.localScale = new Vector3(1f / factor, 1, 1);
            bool split = Width >= SplitWidth;
            foreach (var light in lights) light.Move(light.centre * factor);
            foreach (var post in posts)
            {
                post.Move(post.centre * factor);
                post.transform.gameObject.SetActive(split);
            }
            foreach (var row in rows) row.Layout(factor, split);
            if (IsPress) press.Layout(factor, split ? PostWidth : 0f);
        }
    }
}
