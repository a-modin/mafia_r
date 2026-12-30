using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Driving.Streets
{
    [Serializable]
    internal struct Crosswalk
    {
        internal const float MinWidth = 2f, MaxWidth = 8f;
        public float t, width;
        internal Crosswalk(float t, float width) { this.t = t; this.width = width; }
        internal bool Valid => t >= 0 && t <= 1 && width >= MinWidth && width <= MaxWidth;

        // Bars run with traffic. Keep equal margins at both kerbs, including on yard roads.
        internal readonly struct Layout
        {
            public readonly Vector2 centre, along, across;
            public readonly float halfWidth, pitch;
            public readonly int bars;
            public Layout(Street street, Crosswalk crossing)
            {
                centre = street.At(crossing.t);
                along = street.Direction(crossing.t);
                across = new Vector2(along.y, -along.x);
                halfWidth = crossing.width * .5f;
                bars = Mathf.Max(1, Mathf.RoundToInt(street.width));
                pitch = street.width / bars;
            }

            public float Offset(int i) => (i - (bars - 1) * .5f) * pitch;
            public bool Contains(Vector2 point) =>
                Mathf.Abs(Vector2.Dot(point - centre, along)) <= halfWidth &&
                Mathf.Abs(Vector2.Dot(point - centre, across)) <= bars * pitch * .5f;

            public float Coverage(Vector2 point, float pixel)
            {
                Vector2 delta = point - centre;
                float side = Vector2.Dot(delta, across);
                int bar = Mathf.Clamp(Mathf.RoundToInt(side / pitch + (bars - 1) * .5f), 0, bars - 1);
                float edge = Mathf.Min(.25f * pitch - Mathf.Abs(side - Offset(bar)),
                    halfWidth - Mathf.Abs(Vector2.Dot(delta, along)));
                return Mathf.Clamp01(.5f + edge / pixel);
            }
        }
    }

    internal sealed partial class StreetGround
    {
        // One asphalt mask per painted tile, independent of tyre and snow resets.
        const int PaintSize = 256;
        const float Pixel = Size / (float)PaintSize;
        sealed class PaintTile
        {
            public readonly List<Crosswalk.Layout> crossings = new();
            public readonly List<(Vector2 a, Vector2 b)> lines = new();

            public bool Matches(PaintTile other) =>
                lines.SequenceEqual(other.lines) && crossings.SequenceEqual(other.crossings);

            public void Rasterize(Vector2 origin, Span<byte> pixels)
            {
                pixels.Clear();
                // Only visit narrow bands of texels along lane dividers.
                foreach (var (a, b) in lines)
                {
                    Vector2 delta = b - a;
                    float length = delta.magnitude;
                    if (length < .0001f) continue;
                    Vector2 axis = delta / length;
                    float radius = StreetMarkings.HalfWidth + Pixel * .5f;
                    Vector2 min = (Vector2.Min(a, b) - origin - Vector2.one * radius) / Pixel;
                    Vector2 max = (Vector2.Max(a, b) - origin + Vector2.one * radius) / Pixel;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(min.x)), x1 = Mathf.Min(PaintSize, Mathf.CeilToInt(max.x));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt(min.y)), z1 = Mathf.Min(PaintSize, Mathf.CeilToInt(max.y));
                    for (int z = z0; z < z1; z++)
                    for (int x = x0; x < x1; x++)
                    {
                        var p = origin + new Vector2(x + .5f, z + .5f) * Pixel - a;
                        float t = Mathf.Clamp(Vector2.Dot(p, axis), 0, length);
                        float coverage = Mathf.Clamp01((radius - (p - axis * t).magnitude) / Pixel);
                        int i = z * PaintSize + x;
                        pixels[i] = (byte)Mathf.Max(pixels[i], Mathf.RoundToInt(255 * coverage));
                    }
                }
                foreach (var layout in crossings)
                for (int z = 0; z < PaintSize; z++)
                for (int x = 0; x < PaintSize; x++)
                {
                    Vector2 p = origin + new Vector2(x + .5f, z + .5f) * Pixel;
                    int i = z * PaintSize + x;
                    pixels[i] = (byte)Mathf.Max(pixels[i], Mathf.RoundToInt(255 * layout.Coverage(p, Pixel)));
                }
            }
        }

        Dictionary<Tile, PaintTile> painted = new();

        void BindPaint(Tile tile)
        {
            block.SetTexture("_RoadPaint", tile.roadPaint ? tile.roadPaint : Texture2D.blackTexture);
            block.SetVector("_PaintMap", tile.roadPaint ?
                new Vector4(tile.origin.x, tile.origin.y, 1f / Size, 0) : Vector4.zero);
        }

        void UpdateRoadPaint(StreetPlan plan, bool restored = false)
        {
            var next = new Dictionary<Tile, PaintTile>();
            IEnumerable<PaintTile> Tiles(Vector2 min, Vector2 max)
            {
                int x0 = Mathf.FloorToInt(min.x / Size), z0 = Mathf.FloorToInt(min.y / Size);
                for (int z = z0; z * Size <= max.y; z++)
                for (int x = x0; x * Size <= max.x; x++)
                {
                    var centre = new Vector2(x + .5f, z + .5f) * Size;
                    if (!StreetPlan.Inside(centre)) continue;
                    var tile = TileAt(centre);
                    if (!next.TryGetValue(tile, out var paint)) next[tile] = paint = new();
                    yield return paint;
                }
            }

            StreetMarkings.Draw(plan, (a, b) =>
            {
                var pad = Vector2.one * (StreetMarkings.HalfWidth + Pixel * .5f);
                foreach (var paint in Tiles(Vector2.Min(a, b) - pad, Vector2.Max(a, b) + pad))
                    paint.lines.Add((a, b));
            });

            foreach (var road in plan.items)
            {
                if (road.crossings == null) continue;
                foreach (var crossing in road.crossings)
                {
                    var layout = new Crosswalk.Layout(road, crossing);
                    if (layout.along == Vector2.zero) continue;
                    var a = layout.across * (road.width * .5f);
                    var b = layout.along * layout.halfWidth;
                    float rx = Mathf.Abs(a.x) + Mathf.Abs(b.x);
                    float rz = Mathf.Abs(a.y) + Mathf.Abs(b.y);
                    var extent = new Vector2(rx, rz);
                    foreach (var paint in Tiles(layout.centre - extent, layout.centre + extent))
                        paint.crossings.Add(layout);
                }
            }

            if (restored) { painted = next; return; }
            foreach (var tile in painted.Keys)
            {
                if (next.ContainsKey(tile)) continue;
                Release(tile.roadPaint);
                tile.roadPaint = null;
                if (tile.marks || tile.soot || tile.displacement || tile.melted)
                {
                    tile.renderer.GetPropertyBlock(block);
                    BindPaint(tile);
                    tile.renderer.SetPropertyBlock(block);
                }
                else BindBase(tile);
            }
            foreach (var pair in next)
            {
                var tile = pair.Key;
                if (painted.TryGetValue(tile, out var old) && old.Matches(pair.Value)) continue;
                ApplyRoadPaint(tile, pair.Value);
            }
            painted = next;
        }

        void ApplyRoadPaint(Tile tile, PaintTile paint)
        {
            if (!tile.roadPaint)
                tile.roadPaint = new Texture2D(PaintSize, PaintSize, TextureFormat.R8, true, true)
                    { name = "Дорожная разметка", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            paint.Rasterize(tile.origin, tile.roadPaint.GetPixelData<byte>(0).AsSpan());
            tile.roadPaint.Apply();
            tile.renderer.GetPropertyBlock(block);
            BindPaint(tile);
            tile.renderer.SetPropertyBlock(block);
        }
    }
}
