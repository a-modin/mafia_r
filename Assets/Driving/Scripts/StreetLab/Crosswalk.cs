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
        // Only tiles touched by a crossing need a paint mask. It survives tyre and snow resets.
        const int PaintSize = 256;
        Dictionary<Tile, List<Crosswalk.Layout>> painted = new();

        void BindPaint(Tile tile)
        {
            block.SetTexture("_RoadPaint", tile.roadPaint ? tile.roadPaint : Texture2D.blackTexture);
            block.SetVector("_PaintMap", tile.roadPaint ?
                new Vector4(tile.origin.x, tile.origin.y, 1f / Size, 0) : Vector4.zero);
        }

        void UpdateCrosswalks(StreetPlan plan)
        {
            var next = new Dictionary<Tile, List<Crosswalk.Layout>>();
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
                    int x0 = Mathf.FloorToInt((layout.centre.x - rx) / Size);
                    int z0 = Mathf.FloorToInt((layout.centre.y - rz) / Size);
                    for (int z = z0; z * Size <= layout.centre.y + rz; z++)
                    for (int x = x0; x * Size <= layout.centre.x + rx; x++)
                    {
                        var centre = new Vector2(x + .5f, z + .5f) * Size;
                        if (!StreetPlan.Inside(centre)) continue;
                        var tile = TileAt(centre);
                        if (!next.TryGetValue(tile, out var list)) next[tile] = list = new();
                        list.Add(layout);
                    }
                }
            }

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
                if (painted.TryGetValue(tile, out var old) && old.SequenceEqual(pair.Value)) continue;
                if (!tile.roadPaint)
                    tile.roadPaint = new Texture2D(PaintSize, PaintSize, TextureFormat.R8, true, true)
                        { name = "Зебра", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
                var pixels = tile.roadPaint.GetPixelData<byte>(0);
                const float pixel = Size / (float)PaintSize;
                for (int z = 0; z < PaintSize; z++)
                for (int x = 0; x < PaintSize; x++)
                {
                    Vector2 p = tile.origin + new Vector2(x + .5f, z + .5f) * pixel;
                    float coverage = 0;
                    foreach (var layout in pair.Value) coverage = Mathf.Max(coverage, layout.Coverage(p, pixel));
                    pixels[z * PaintSize + x] = (byte)Mathf.RoundToInt(255 * coverage);
                }
                tile.roadPaint.Apply();
                tile.renderer.GetPropertyBlock(block);
                BindPaint(tile);
                tile.renderer.SetPropertyBlock(block);
            }
            painted = next;
        }
    }
}
