using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        readonly List<Tile> pendingRelief = new();
        readonly SnowBrush brush = new();

        // Both the wheel sweep and the legs can touch more than one tile.
        // Combine all changes before updating each visible mesh once per frame.
        internal void Disturb(Vector2 min, Vector2 max, float spacing)
        {
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            min -= Vector2.one * spacing;
            max += Vector2.one * spacing;
            for (int z = Cell(min.y); z <= Cell(max.y); z++)
            for (int x = Cell(min.x); x <= Cell(max.x); x++)
            {
                var tile = tiles[z * TileCount + x];
                if (!tile.pending)
                {
                    pendingRelief.Add(tile);
                    tile.disturbed = new Rect(min, max - min);
                    tile.pending = true;
                }
                else
                {
                    tile.disturbed.min = Vector2.Min(tile.disturbed.min, min);
                    tile.disturbed.max = Vector2.Max(tile.disturbed.max, max);
                }
                RequestRefinement(tile, min - tile.origin, max - tile.origin, spacing);
            }
        }

        internal void FlushRelief(DeformableSnow snow)
        {
            foreach (var tile in pendingRelief)
            {
                if (!tile.relief)
                {
                    tile.relief = Object.Instantiate(tile.mesh);
                    tile.relief.MarkDynamic();
                    tile.filter.sharedMesh = tile.relief;
                }
                brush.Apply(tile, snow);
                tile.pending = false;
                tile.patches?.Clear();
            }
            pendingRelief.Clear();
        }

        void ClearRelief()
        {
            pendingRelief.Clear();
            foreach (var tile in tiles)
            {
                tile.pending = false;
                tile.patches?.Clear();
                tile.refinement = null;
                if (!tile.relief) continue;
                tile.filter.sharedMesh = tile.mesh;
                Release(tile.relief);
                tile.relief = null;
            }
        }

        // Keep each contact's resolution local, even when two wheels or a
        // pedestrian and a car touch opposite corners in the same frame.
        const int Cells = 32;
        const float Step = Size / (float)Cells;
        static int CellIndex(float value) => Mathf.Clamp(Mathf.FloorToInt(value / Step), 0, Cells - 1);

        static void RequestRefinement(Tile tile, Vector2 min, Vector2 max, float spacing)
        {
            var levels = tile.refinement ??= new float[Cells * Cells];
            int x0 = CellIndex(min.x), x1 = CellIndex(max.x);
            int z0 = CellIndex(min.y), z1 = CellIndex(max.y);
            bool finer = false;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int i = z * Cells + x;
                if (levels[i] > 0 && levels[i] <= spacing) continue;
                levels[i] = spacing;
                finer = true;
            }
            if (!finer) return;
            var area = new Rect(tile.origin + new Vector2(x0,z0) * Step, new Vector2(x1-x0+1,z1-z0+1) * Step);
            var patches = tile.patches ??= new();
            for (int i = 0; i < patches.Count; i++)
            {
                var patch = patches[i];
                if (patch.spacing != spacing || !patch.bounds.Overlaps(area)) continue;
                patch.bounds.min = Vector2.Min(patch.bounds.min, area.min);
                patch.bounds.max = Vector2.Max(patch.bounds.max, area.max);
                patches[i] = patch;
                return;
            }
            patches.Add((area, spacing));
        }

        // Split only edges reached by the brush. The decision depends on the
        // two endpoints, so adjacent triangles agree even across tile borders.
        // UV1 retains the original top and depth. Never re-cook the support mesh.
        sealed class SnowBrush
        {
            readonly List<Vector3> points = new();
            readonly List<Vector2> layers = new();
            readonly List<Vector4> details = new();
            readonly List<Color> colours = new();
            readonly List<int> indices = new();
            readonly Dictionary<(int, int), int> midpoints = new();
            float left, right, bottom, top;

            internal void Apply(Tile tile, DeformableSnow snow)
            {
                var mesh = tile.relief;
                mesh.GetVertices(points);
                mesh.GetUVs(1, layers);
                int vertexCount = points.Count;
                if (tile.patches.Count > 0)
                {
                    mesh.GetTriangles(indices, 0);
                    midpoints.Clear();
                    foreach (var patch in tile.patches)
                        Refine(mesh, patch.bounds, patch.spacing, vertexCount);
                }
                var min = tile.disturbed.min;
                var max = tile.disturbed.max;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    if (i < vertexCount && (p.x < min.x || p.x > max.x || p.z < min.y || p.z > max.y)) continue;
                    var layer = layers[i];
                    if (layer.y <= .001f) continue;
                    p.y = snow.StreetSurfaceY(p.x, p.z, layer.x, layer.y);
                    points[i] = p;
                }
                if (points.Count > 65535 && mesh.indexFormat != IndexFormat.UInt32)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(points);
                if (points.Count != vertexCount)
                {
                    mesh.SetColors(colours);
                    mesh.SetUVs(0, details);
                    mesh.SetUVs(1, layers);
                    mesh.SetTriangles(indices, 0, false);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateNormals();
            }

            void Refine(Mesh mesh, Rect bounds, float spacing, int vertexCount)
            {
                left = bounds.xMin;
                right = bounds.xMax;
                bottom = bounds.yMin;
                top = bounds.yMax;
                float limit = spacing * spacing;
                for (int i = 0; i < indices.Count; i += 3)
                {
                    int a = indices[i], b = indices[i+1], c = indices[i+2];
                    var u = points[a];
                    var v = points[b];
                    var w = points[c];
                    if (u.x < left && v.x < left && w.x < left || u.x > right && v.x > right && w.x > right ||
                        u.z < bottom && v.z < bottom && w.z < bottom || u.z > top && v.z > top && w.z > top) continue;
                    if (layers[a].y + layers[b].y + layers[c].y <= .001f) continue;
                    float ab = Length(a,b), bc = Length(b,c), ca = Length(c,a);
                    if (Mathf.Max(ab, Mathf.Max(bc,ca)) <= limit) continue;
                    // Stop at slivers thinner than the precision of the snow
                    // surface. Bisection of a collinear face cannot improve it.
                    float twiceArea = (v.x-u.x)*(w.z-u.z) - (w.x-u.x)*(v.z-u.z);
                    if (Mathf.Abs(twiceArea) < limit * .0001f) continue;
                    if (bc > ab && bc >= ca) (a,b,c) = (b,c,a);
                    else if (ca > ab) (a,b,c) = (c,a,b);
                    if (points.Count == vertexCount)
                    {
                        mesh.GetColors(colours);
                        mesh.GetUVs(0, details);
                    }
                    int mid = Midpoint(a,b);
                    indices[i] = a;
                    indices[i+1] = mid;
                    indices[i+2] = c;
                    indices.Add(mid);
                    indices.Add(b);
                    indices.Add(c);
                    i -= 3; // Also refine the first half, in place.
                }
            }

            float Length(int a, int b)
            {
                if (layers[a].y + layers[b].y <= .001f) return 0;
                var u = points[a];
                var v = points[b];
                if (u.x < left && v.x < left || u.x > right && v.x > right ||
                    u.z < bottom && v.z < bottom || u.z > top && v.z > top) return 0;
                float x = u.x - v.x, z = u.z - v.z;
                return x*x + z*z;
            }

            int Midpoint(int a, int b)
            {
                var key = a < b ? (a,b) : (b,a);
                if (midpoints.TryGetValue(key, out int index)) return index;
                index = points.Count;
                midpoints.Add(key, index);
                points.Add((points[a] + points[b]) * .5f);
                layers.Add((layers[a] + layers[b]) * .5f);
                colours.Add((colours[a] + colours[b]) * .5f);
                details.Add((details[a] + details[b]) * .5f);
                return index;
            }
        }
    }
}
