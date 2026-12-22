using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        readonly List<Tile> pendingRelief = new();
        readonly SnowBrush brush = new();

        readonly List<Tile> trailTiles = new();
        internal bool HasTrailTiles => trailTiles.Count != 0;
        readonly Plane[] trailPlanes = new Plane[6];

        static void DropTrailDetail(Tile tile)
        {
            if (!tile.trailDetail) return;
            tile.filter.sharedMesh = tile.relief ? tile.relief : tile.mesh;
            Release(tile.trailDetail);
            tile.trailDetail = null;
        }

        // Refine only visible trail tiles. The shader fades out the displacement
        // before swapping back to the ordinary mesh. Keep a margin to avoid churn.
        internal void UpdateTrailDetail(Camera camera, DeformableSnow snow)
        {
            if (!camera || trailTiles.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(camera, trailPlanes);
            Vector3 eye = camera.transform.position;
            float orthoSpan = camera.orthographic ? camera.orthographicSize * 2 : 0;
            Tile next = null;
            float closest = float.PositiveInfinity;
            foreach (var tile in trailTiles)
            {
                var bounds = tile.renderer.bounds;
                float distance = bounds.SqrDistance(eye);
                float range = orthoSpan > 0 ? orthoSpan : Mathf.Sqrt(distance);
                bounds.Expand(tile.trailDetail ? 8 : 2);
                if (range > (tile.trailDetail ? 52 : 45) || !GeometryUtility.TestPlanesAABB(trailPlanes, bounds))
                {
                    DropTrailDetail(tile);
                    continue;
                }
                if (tile.trailDetail || distance >= closest) continue;
                next = tile;
                closest = distance;
            }
            // Bound the work on a camera jump. Start with the nearest visible tile.
            if (next == null) return;
            next.trailDetail = Object.Instantiate(next.relief ? next.relief : next.mesh);
            next.trailDetail.MarkDynamic();
            brush.Apply(next, snow, next.trailDetail, true);
            next.filter.sharedMesh = next.trailDetail;
        }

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
                    if (!tile.trailDetail) tile.filter.sharedMesh = tile.relief;
                }
                brush.Apply(tile, snow, tile.relief);
                if (tile.trailDetail) brush.Apply(tile, snow, tile.trailDetail);
                tile.pending = false;
                tile.patches?.Clear();
            }
            pendingRelief.Clear();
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
            readonly List<Vector4> layers = new();
            readonly List<Vector4> details = new();
            readonly List<Color> colours = new();
            readonly List<int> indices = new();
            readonly Dictionary<(int, int), int> midpoints = new();
            float left, right, bottom, top;

            const float Pitch = DeformableSnow.GrooveStep;
            // The one-sample border keeps the smoothing kernel identical at tile seams.
            const int Grid = (int)(Size / Pitch) + 3;
            float[] pressure;

            void RasterizeSteps(Tile tile)
            {
                pressure ??= new float[Grid * Grid];
                System.Array.Clear(pressure, 0, pressure.Length);
                foreach (var (centre, axis, depth) in tile.steps)
                {
                    var point = centre + Vector2.one * Pitch;
                    const float reach = .26f;
                    int x0 = Mathf.Max(0, Mathf.CeilToInt((point.x - reach) / Pitch));
                    int x1 = Mathf.Min(Grid - 1, Mathf.FloorToInt((point.x + reach) / Pitch));
                    int z0 = Mathf.Max(0, Mathf.CeilToInt((point.y - reach) / Pitch));
                    int z1 = Mathf.Min(Grid - 1, Mathf.FloorToInt((point.y + reach) / Pitch));
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x * Pitch - point.x, dz = z * Pitch - point.y;
                        float sink = DeformableSnow.TrailPress(dx * axis.x + dz * axis.y,
                            dx * axis.y - dz * axis.x, depth);
                        ref float old = ref pressure[z * Grid + x];
                        if (sink > 0) old = Mathf.Max(old, sink);
                        else if (old <= 0) old = Mathf.Min(old, sink);
                    }
                }
            }

            float Packed(int k) => .32f * pressure[k] + .17f *
                (pressure[k-1] + pressure[k+1] + pressure[k-Grid] + pressure[k+Grid]);

            float TrailSink(float x, float z)
            {
                x = Mathf.Clamp(x / Pitch + 1, 1, Grid - 2);
                z = Mathf.Clamp(z / Pitch + 1, 1, Grid - 2);
                int i = Mathf.Min((int)x, Grid - 3), j = Mathf.Min((int)z, Grid - 3);
                int k = j * Grid + i;
                return Mathf.Lerp(Mathf.Lerp(Packed(k), Packed(k+1), x-i),
                    Mathf.Lerp(Packed(k+Grid), Packed(k+Grid+1), x-i), z-j);
            }

            internal void Apply(Tile tile, DeformableSnow snow, Mesh mesh, bool buildTrail = false)
            {
                mesh.GetVertices(points);
                mesh.GetUVs(1, layers);
                int vertexCount = points.Count;
                if (buildTrail || tile.patches.Count > 0)
                {
                    mesh.GetTriangles(indices, 0);
                    midpoints.Clear();
                    if (buildTrail)
                        Refine(mesh, new Rect(tile.origin, Vector2.one * Size), .057f, vertexCount, true);
                    else
                        foreach (var patch in tile.patches)
                            Refine(mesh, patch.bounds, patch.spacing, vertexCount);
                }
                bool detailed = mesh == tile.trailDetail;
                bool resampleLive = !buildTrail || tile.relief;
                if (buildTrail) RasterizeSteps(tile);
                var min = tile.disturbed.min;
                var max = tile.disturbed.max;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    if (!buildTrail && i < vertexCount && (p.x < min.x || p.x > max.x || p.z < min.y || p.z > max.y)) continue;
                    var layer = layers[i];
                    if (layer.y <= .001f) continue;
                    if (resampleLive && (!buildTrail || i >= vertexCount))
                        p.y = snow.StreetSurfaceY(p.x, p.z, layer.x, layer.y);
                    if (detailed)
                    {
                        if (buildTrail)
                        {
                            float mask = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, .84f, layer.z));
                            float sink = mask > 0 ? TrailSink(p.x - tile.origin.x, p.z - tile.origin.y) : 0;
                            layer.w = Mathf.Min(Mathf.Max(0, layer.y - .025f), sink * mask);
                            layers[i] = layer;
                        }
                        // A fresh footprint can press further but never double the depression.
                        if (layer.w > 0) p.y = Mathf.Min(p.y, layer.x - layer.w);
                        else if (p.y >= layer.x) p.y = Mathf.Max(p.y, layer.x - layer.w);
                    }
                    points[i] = p;
                }
                if (points.Count > 65535 && mesh.indexFormat != IndexFormat.UInt32)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(points);
                if (buildTrail || points.Count != vertexCount) mesh.SetUVs(1, layers);
                if (points.Count != vertexCount)
                {
                    mesh.SetColors(colours);
                    mesh.SetUVs(0, details);
                    mesh.SetTriangles(indices, 0, false);
                }
                mesh.RecalculateBounds();
                mesh.RecalculateNormals();
            }

            void Refine(Mesh mesh, Rect bounds, float spacing, int vertexCount, bool trail = false)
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
                    float ab = Length(a,b,trail), bc = Length(b,c,trail), ca = Length(c,a,trail);
                    float longest = Mathf.Max(ab, Mathf.Max(bc,ca));
                    if (longest <= limit) continue;
                    // Far from the origin a rounded midpoint can reproduce a thin
                    // triangle indefinitely. Reject altitudes below 0.1 mm, over
                    // three float steps at this map's outermost coordinates.
                    float twiceArea = (v.x-u.x)*(w.z-u.z) - (w.x-u.x)*(v.z-u.z);
                    if (twiceArea * twiceArea <= longest * 1e-8f) continue;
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

            float Length(int a, int b, bool trail)
            {
                if (trail && layers[a].z <= .12f && layers[b].z <= .12f) return 0;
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
