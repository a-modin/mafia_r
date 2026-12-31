using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        readonly List<Tile> pendingRelief = new();
        // Keep the zoom-in catch-up bounded even on a long motorway drive.
        const int DeferredLimit = 4;
        readonly List<Tile> deferredRelief = new(DeferredLimit);
        internal int DeferredReliefCount => deferredRelief.Count;
        readonly SnowBrush brush = new();
        readonly TrailPressure trailPressure = new();
        readonly List<Tile> visibleDisplacement = new();
        int displacementCursor;

        readonly HashSet<Tile> distantTiles = new();
        internal bool HasSnowLod => distantTiles.Count != 0 || HasTrailTiles;

        static readonly int TextureBlend = Shader.PropertyToID("_SnowTextureBlend");

        static float TrackBlend(Camera camera, bool detailedSnow)
        {
            if (detailedSnow) return 0;
            // The street datum is y=0. Orthographic zoom changes the visible span instead.
            float height = camera.orthographic ? camera.orthographicSize * 2 : camera.transform.position.y;
            const float start = TopDownCamera.VehicleHeightMetres;
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, start + 3, height));
        }

        static int TrackLod(float distance, int current)
        {
            if (distance > (current >= 3 ? 32 : 36)) return 3;
            if (distance > (current >= 2 ? 14 : 17)) return 2;
            return distance > (current >= 1 ? 7 : 9) ? 1 : 0;
        }

        internal void UpdateSnowLod(Camera camera, DeformableSnow snow, bool detailedSnow = false)
        {
#if UNITY_EDITOR
            using var measureStreetSnowLod = DriveMainTrace.Measure(MainPart.StreetSnowLod);
#endif
            if (!camera) return;
            float blend = TrackBlend(camera, detailedSnow);
            material.SetFloat(TextureBlend, blend);
            if (blend < 1 && snow)
                while (deferredRelief.Count != 0) ApplyRelief(deferredRelief[^1], snow);
            var eye = camera.transform.position;
            float span = camera.orthographic ? camera.orthographicSize * 2 : 0;
            GeometryUtility.CalculateFrustumPlanes(camera, trailPlanes);
            Tile next = null;
            int nextLod = 0;
            float closest = float.PositiveInfinity;
            visibleDisplacement.Clear();
            foreach (var tile in distantTiles)
            {
                if (!tile.mesh) continue;
                var bounds = tile.renderer.bounds;
                if (!tile.melted && blend > 0 && tile.unmapped.width > 0 && snow && GeometryUtility.TestPlanesAABB(trailPlanes, bounds))
                    visibleDisplacement.Add(tile);
                float distance = bounds.SqrDistance(eye);
                float range = span > 0 ? span : Mathf.Sqrt(distance);
                // Untouched terrain can switch earlier. A live groove needs displaced
                // vertices until the height-based transition is complete.
                bool distant = tile.relief ? !tile.melted && blend >= 1 : range > (tile.useDistant ? 14 : 17);
                if (blend >= 1) DropTrailDetail(tile);
                if (!tile.trailDetail && tile.useDistant != distant)
                {
                    tile.useDistant = distant;
                    tile.filter.sharedMesh = distant ? (tile.distant ? tile.distant : tile.mesh)
                        : (tile.relief ? tile.relief : tile.mesh);
                }
                if (!tile.relief || distant || !snow || distance >= closest) continue;
                int lod = TrackLod(range, tile.reliefLod);
                if (lod == tile.reliefLod || !GeometryUtility.TestPlanesAABB(trailPlanes, bounds)) continue;
                next = tile;
                nextLod = lod;
                closest = distance;
            }
            // A camera cut can reveal many previously untouched displacement
            // textures. Rotate through the dirty regions so new tracks cannot
            // starve older ones. Each upload still includes the border samples.
            if (visibleDisplacement.Count > 0)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + .0015;
                for (int i = 0; i < visibleDisplacement.Count; i++)
                {
                    if (displacementCursor >= visibleDisplacement.Count) displacementCursor = 0;
                    UpdateDisplacement(visibleDisplacement[displacementCursor++], snow);
                    if (streaming && Application.isPlaying && Time.realtimeSinceStartupAsDouble >= deadline) break;
                }
                visibleDisplacement.Clear();
            }
            // Rebuild at most one live tile per frame. The others keep their previous
            // geometry while waiting, including after a jump in camera height.
            if (next != null)
            {
                DropTrailDetail(next);
                Release(next.relief);
                next.reliefLod = nextLod;
                next.relief = Object.Instantiate(nextLod >= 2 && next.distant ? next.distant : next.mesh);
                next.relief.MarkDynamic();
                brush.Apply(next, snow, next.relief, rebuild: true);
                next.useDistant = false;
                next.filter.sharedMesh = next.relief;
            }
            UpdateTrailDetail(camera, snow, blend >= 1);
        }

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

        internal void UpdateTrailDetail(Camera camera, DeformableSnow snow)
        {
            if (!camera || trailTiles.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(camera, trailPlanes);
            UpdateTrailDetail(camera, snow, TrackBlend(camera, false) >= 1);
        }

        void UpdateTrailDetail(Camera camera, DeformableSnow snow, bool textureOnly)
        {
            Vector3 eye = camera.transform.position;
            float orthoSpan = camera.orthographic ? camera.orthographicSize * 2 : 0;
            Tile next = null;
            int nextLod = 0;
            float closest = float.PositiveInfinity;
            foreach (var tile in trailTiles)
            {
                var bounds = tile.renderer.bounds;
                float distance = bounds.SqrDistance(eye);
                float range = orthoSpan > 0 ? orthoSpan : Mathf.Sqrt(distance);
                bounds.Expand(tile.trailDetail ? 8 : 2);
                if (textureOnly || !GeometryUtility.TestPlanesAABB(trailPlanes, bounds))
                {
                    DropTrailDetail(tile);
                    continue;
                }
                int lod = TrackLod(range, tile.trailDetail ? tile.trailLod : 0);
                if ((tile.trailDetail && tile.trailLod == lod) || distance >= closest) continue;
                nextLod = lod;
                next = tile;
                closest = distance;
            }
            // Bound the work on a camera jump. Start with the nearest visible tile.
            if (next == null) return;
            // Keep the existing mesh (and painted tracks) until this tile is ready.
            float[] prepared = null;
            if (streaming && Application.isPlaying && !trailPressure.TryPrepare(next.steps, out prepared)) return;
            DropTrailDetail(next);
            next.trailLod = nextLod;
            next.trailDetail = Object.Instantiate(next.relief ? next.relief : nextLod >= 2 && next.distant ? next.distant : next.mesh);
            next.trailDetail.MarkDynamic();
            brush.Apply(next, snow, next.trailDetail, true, prepared: prepared);
            next.useDistant = false;
            next.filter.sharedMesh = next.trailDetail;
        }

        // Both the wheel sweep and the legs can touch more than one tile.
        // Combine all changes before updating each visible mesh once per frame.
        internal void Disturb(Vector2 min, Vector2 max, float spacing, bool melt = false)
        {
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            min -= Vector2.one * spacing;
            max += Vector2.one * spacing;
            for (int z = Cell(min.y); z <= Cell(max.y); z++)
            for (int x = Cell(min.x); x <= Cell(max.x); x++)
            {
                var tile = tiles[z * TileCount + x];
                if (!tile.renderer) continue;
                // Keep actual clearance for the boards, even when tracks elsewhere become textures.
                // Distance-based triangle reduction still applies to the relief mesh.
                if (melt && !tile.melted)
                {
                    tile.melted = true;
                    tile.renderer.GetPropertyBlock(block);
                    block.SetFloat(TextureBlend, 0f);
                    tile.renderer.SetPropertyBlock(block);
                }
                bool existing = tile.pending || deferredRelief.Contains(tile);
                if (!tile.pending)
                {
                    touched.Add(tile);
                    pendingRelief.Add(tile);
                    tile.pending = true;
                }
                if (!existing) tile.disturbed = new Rect(min, max - min);
                else
                {
                    tile.disturbed.min = Vector2.Min(tile.disturbed.min, min);
                    tile.disturbed.max = Vector2.Max(tile.disturbed.max, max);
                }
                RequestRefinement(tile, min - tile.origin, max - tile.origin, spacing);
            }
        }

        // A leg can cut a continuous trench between sole prints. Store the
        // depression and the raised lip separately so mip filtering keeps both.
        // Include one sample beyond each edge for a continuous slope across tiles.
        void UpdateDisplacement(Tile tile, DeformableSnow snow)
        {
            const float pitch = DeformableSnow.GrooveStep;
            const int grid = (int)(Size / pitch) + 3;
            if (!tile.displacement)
            {
                tile.displacement = new Texture2D(grid, grid, TextureFormat.RG16, true, true)
                {
                    name = "Snow depressions and ridges",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear
                };
                tile.displacement.GetPixelData<byte>(0).AsSpan().Clear();
                tile.renderer.GetPropertyBlock(block);
                block.SetTexture("_SnowRelief", tile.displacement);
                block.SetVector("_ReliefMap", new Vector4(tile.origin.x, tile.origin.y, 1f/(grid*pitch), 1.5f/grid));
                tile.renderer.SetPropertyBlock(block);
            }
            var pixels = tile.displacement.GetPixelData<byte>(0).AsSpan();
            var origin = Vector2Int.RoundToInt(tile.origin / pitch) - Vector2Int.one;
            var min = Vector2Int.FloorToInt(tile.unmapped.min / pitch) - origin;
            var max = Vector2Int.CeilToInt(tile.unmapped.max / pitch) - origin;
            int first = Mathf.Max(0, min.x);
            int width = Mathf.Max(0, Mathf.Min(grid-1, max.x) - first + 1);
            System.Span<float> row = stackalloc float[width];
            for (int z = Mathf.Max(0,min.y); z <= Mathf.Min(grid-1,max.y); z++)
            {
                snow.StreetDisplacementRow(origin.x + first, origin.y + z, row);
                int k = (z*grid + first)*2;
                for (int x = 0; x < width; x++, k += 2)
                {
                    float change = row[x];
                    pixels[k] = (byte)Mathf.Clamp(-change * (255f/.32f), 0, 255);
                    pixels[k+1] = (byte)Mathf.Clamp(change * (255f/.08f), 0, 255);
                }
            }
            tile.displacement.Apply(true);
            tile.unmapped = default;
        }

        internal void FlushRelief(DeformableSnow snow)
        {
#if UNITY_EDITOR
            using var measureStreetRelief = DriveMainTrace.Measure(MainPart.StreetRelief);
#endif
            foreach (var tile in pendingRelief)
            {
                if (!tile.relief)
                {
                    distantTiles.Add(tile);
                    tile.relief = Object.Instantiate(tile.mesh);
                    tile.relief.MarkDynamic();
                    if (!tile.trailDetail && !tile.useDistant) tile.filter.sharedMesh = tile.relief;
                }
                // Keep just the dirty bounds while using geometry. A texture is
                // only allocated and uploaded when a visible tile needs it.
                if (tile.unmapped.width == 0) tile.unmapped = tile.disturbed;
                else
                {
                    tile.unmapped.min = Vector2.Min(tile.unmapped.min, tile.disturbed.min);
                    tile.unmapped.max = Vector2.Max(tile.unmapped.max, tile.disturbed.max);
                }
                tile.pending = false;
                // The distant pass shows the displacement texture. Merge
                // successive edits to the unused close mesh, preserving all
                // patches and flushing before it can become visible again.
                if (tile.useDistant && !tile.melted && !tile.trailDetail)
                {
                    if (deferredRelief.Contains(tile)) continue;
                    if (deferredRelief.Count == DeferredLimit) ApplyRelief(deferredRelief[0], snow);
                    deferredRelief.Add(tile);
                }
                else ApplyRelief(tile, snow);
            }
            if (pendingRelief.Count == 0 && deferredRelief.Count > 0) ApplyRelief(deferredRelief[0], snow);
            pendingRelief.Clear();
        }

        void ApplyRelief(Tile tile, DeformableSnow snow)
        {
            deferredRelief.Remove(tile);
            brush.Apply(tile, snow, tile.relief);
            if (tile.trailDetail) brush.Apply(tile, snow, tile.trailDetail);
            tile.patches?.Clear();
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

        const float TrailPitch = DeformableSnow.GrooveStep;
        // The one-sample border keeps the smoothing kernel identical at tile seams.
        const int TrailGrid = (int)(Size / TrailPitch) + 3;

        // One reusable grid for the whole streamed city. Only the main thread reads
        // the completed grid and it consumes it before submitting another request.
        internal sealed class TrailPressure
        {
            readonly List<(Vector2 point, Vector2 axis, float depth)> snapshot = new();
            List<(Vector2 point, Vector2 axis, float depth)> source;
            float[] grid;
            Task pending;

            internal bool TryPrepare(List<(Vector2 point, Vector2 axis, float depth)> steps, out float[] ready)
            {
                ready = null;
                if (pending != null)
                {
                    if (!pending.IsCompleted) return false;
                    if (pending.IsFaulted)
                    {
                        Debug.LogException(pending.Exception);
                        pending = null;
                        return true; // Fall back to the synchronous workshop path.
                    }
                    // Painting replaces the list or appends steps. Unloading drops it.
                    if (steps == source && steps.Count == snapshot.Count)
                    {
                        ready = grid;
                        return true;
                    }
                }
                source = steps;
                snapshot.Clear();
                snapshot.AddRange(steps);
                grid ??= new float[TrailGrid * TrailGrid];
                pending = Task.Run(() => RasterizeSteps(snapshot, grid));
                return false;
            }

            internal static void RasterizeSteps(List<(Vector2 point, Vector2 axis, float depth)> steps, float[] pressure)
            {
                System.Array.Clear(pressure, 0, pressure.Length);
                foreach (var (centre, axis, depth) in steps)
                {
                    var point = centre + Vector2.one * TrailPitch;
                    const float reach = .26f;
                    int x0 = Mathf.Max(0, Mathf.CeilToInt((point.x - reach) / TrailPitch));
                    int x1 = Mathf.Min(TrailGrid - 1, Mathf.FloorToInt((point.x + reach) / TrailPitch));
                    int z0 = Mathf.Max(0, Mathf.CeilToInt((point.y - reach) / TrailPitch));
                    int z1 = Mathf.Min(TrailGrid - 1, Mathf.FloorToInt((point.y + reach) / TrailPitch));
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x * TrailPitch - point.x, dz = z * TrailPitch - point.y;
                        float sink = DeformableSnow.TrailPress(dx * axis.x + dz * axis.y,
                            dx * axis.y - dz * axis.x, depth);
                        ref float old = ref pressure[z * TrailGrid + x];
                        if (sink > 0) old = Mathf.Max(old, sink);
                        else if (old <= 0) old = Mathf.Min(old, sink);
                    }
                }
            }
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

            float[] pressure, scratch;

            float Packed(int k) => .32f * pressure[k] + .17f *
                (pressure[k-1] + pressure[k+1] + pressure[k-TrailGrid] + pressure[k+TrailGrid]);

            float TrailSink(float x, float z)
            {
                x = Mathf.Clamp(x / TrailPitch + 1, 1, TrailGrid - 2);
                z = Mathf.Clamp(z / TrailPitch + 1, 1, TrailGrid - 2);
                int i = Mathf.Min((int)x, TrailGrid - 3), j = Mathf.Min((int)z, TrailGrid - 3);
                int k = j * TrailGrid + i;
                return Mathf.Lerp(Mathf.Lerp(Packed(k), Packed(k+1), x-i),
                    Mathf.Lerp(Packed(k+TrailGrid), Packed(k+TrailGrid+1), x-i), z-j);
            }

            internal void Apply(Tile tile, DeformableSnow snow, Mesh mesh, bool buildTrail = false, bool rebuild = false,
                float[] prepared = null)
            {
                mesh.GetVertices(points);
                mesh.GetUVs(1, layers);
                int vertexCount = points.Count;
                if (buildTrail || rebuild || tile.patches.Count > 0)
                {
                    mesh.GetTriangles(indices, 0);
                    midpoints.Clear();
                    if (buildTrail || rebuild)
                        Refine(tile, mesh, new Rect(tile.origin, Vector2.one * Size), .057f, vertexCount, buildTrail, rebuild);
                    else
                        foreach (var patch in tile.patches)
                            Refine(tile, mesh, patch.bounds, patch.spacing, vertexCount);
                }
                bool detailed = mesh == tile.trailDetail;
                bool resampleLive = !buildTrail || tile.relief;
                if (buildTrail)
                {
                    pressure = prepared ?? (scratch ??= new float[TrailGrid * TrailGrid]);
                    if (prepared == null) TrailPressure.RasterizeSteps(tile.steps, pressure);
                }
                var min = tile.disturbed.min;
                var max = tile.disturbed.max;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    if (!buildTrail && !rebuild && i < vertexCount && (p.x < min.x || p.x > max.x || p.z < min.y || p.z > max.y)) continue;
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

            // Reuse the contact cells when changing density. No replay of individual
            // wheel sweeps, and no refinement of the untouched part of the tile.
            static float ContactSpacing(Tile tile, Vector3 u, Vector3 v)
            {
                int x0 = CellIndex(Mathf.Min(u.x,v.x) - tile.origin.x);
                int x1 = CellIndex(Mathf.Max(u.x,v.x) - tile.origin.x);
                int z0 = CellIndex(Mathf.Min(u.z,v.z) - tile.origin.y);
                int z1 = CellIndex(Mathf.Max(u.z,v.z) - tile.origin.y);
                float best = float.PositiveInfinity;
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float step = tile.refinement[z * Cells + x];
                    if (step > 0 && step < best) best = step;
                }
                return best;
            }

            void Refine(Tile tile, Mesh mesh, Rect bounds, float spacing, int vertexCount, bool trail = false, bool rebuild = false)
            {
                left = bounds.xMin;
                right = bounds.xMax;
                bottom = bounds.yMin;
                top = bounds.yMax;
                int lod = trail ? tile.trailLod : tile.reliefLod;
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
                    float longest = Mathf.Max(ab, Mathf.Max(bc,ca));
                    if (longest <= 0) continue;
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

                float Length(int a, int b)
                {
                    if (trail && layers[a].z <= .12f && layers[b].z <= .12f) return 0;
                    if (layers[a].y + layers[b].y <= .001f) return 0;
                    var u = points[a];
                    var v = points[b];
                    if (u.x < left && v.x < left || u.x > right && v.x > right ||
                        u.z < bottom && v.z < bottom || u.z > top && v.z > top) return 0;
                    float x = u.x - v.x, z = u.z - v.z;
                    float length = x*x + z*z;
                    if (length <= spacing * spacing) return 0;
                    float step = rebuild ? ContactSpacing(tile, u, v) : spacing;
                    // Adjacent tiles can have different LODs. Always split their
                    // common edges at the original contact resolution.
                    bool border = x == 0 && (u.x == tile.origin.x || u.x == tile.origin.x + Size) ||
                                  z == 0 && (u.z == tile.origin.y || u.z == tile.origin.y + Size);
                    if (!border && lod > 0)
                    {
                        bool narrow = step < .1f;
                        float minimum = lod == 1 ? (narrow ? .085f : .16f)
                            : lod == 2 ? (narrow ? .115f : .20f) : (narrow ? .155f : .25f);
                        step = Mathf.Max(step, minimum);
                    }
                    return length > step * step ? length : 0;
                }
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
