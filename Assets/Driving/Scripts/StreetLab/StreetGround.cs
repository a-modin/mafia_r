using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        const int Size = StreetMesh.Size;
        const int TrackSize = 512, TileCount = 2 * StreetPlan.Limit / Size;
        const float Scale = TrackSize / (float)Size;
        readonly MaterialPropertyBlock block = new();
        readonly List<Tile> changedTracks = new();
        readonly Material material;
        readonly Texture2D snowNoise;
        Texture2D traffic, footpaths;
        readonly KerbGrass grass;
        readonly Transform owner;
        readonly List<ParticleSystem> steam = new();
        readonly List<Tile> tiles = new();
        // Reuse a small batch of vertex buffers. Mesh uploads stay on Unity's main thread.
        const int BatchSize = 8;
        readonly Buffer[] buffers = new Buffer[BatchSize];

        sealed class Buffer
        {
            internal readonly StreetMesh mesh = new();
            internal Tile tile;
        }

        Cover? lastCover;
        StreetSurface surface;
        internal List<StreetIron> Iron => surface.iron;
        internal bool RoomForLid(StreetIron part) => part.RoomForLid(surface);
        internal bool FitsIron(StreetIron part, int ignore) => part.Fits(surface, ignore);
        internal bool HasSnow => lastCover.HasValue && lastCover != Cover.Dry;
        internal Vector2 BankProfile(Vector2 point)
        {
            if (!HasSnow) return Vector2.zero;
            var sample = surface.Sample(point);
            float loose = sample.bed - sample.drive;
            return loose > .001f ? new Vector2(sample.bed, loose) : Vector2.zero;
        }
        internal float HeightAt(Vector2 point) => surface.Sample(point).drive;

        Tile TileAt(Vector2 p)
        {
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            return tiles[Cell(p.y) * TileCount + Cell(p.x)];
        }

        internal bool CanDetour(Vector2 p, float waist)
        {
            if (!StreetPlan.Inside(p)) return false;
            var sample = TileAt(p).part.Sample(p);
            return sample.asphalt < .1f && sample.bed - sample.drive <= waist;
        }

        internal bool OnKerbApproach(WheelHit hit)
        {
            var p = hit.point;
            var tile = TileAt(new Vector2(p.x, p.z));
            return tile.collider == hit.collider && tile.part.Sample(new Vector2(p.x, p.z)).kerbApproach;
        }

        sealed class Tile
        {
            public List<Vector2Int> walks;
            public Vector2 origin;
            public readonly StreetMesh.Border border = new();
            public StreetSurface part;
            public bool detailed;
            public Mesh mesh, contact;
            public Mesh relief, trailDetail, distant;
            public bool useDistant, melted;
            public int reliefLod, trailLod;
            public MeshFilter filter;
            public Rect disturbed, unmapped;
            public bool pending;
            public List<(Rect bounds, float spacing)> patches;
            public float[] refinement;
            public MeshRenderer renderer;
            public Texture2D marks, soot, bootTrail, displacement, roadPaint;
            public List<(Vector2 point, Vector2 axis, float depth)> steps;
            public bool bakeTrail;
            public bool dirty;
            public MeshCollider collider;
            public string key;
            public readonly List<Vector4> tufts = new();
        }

        public StreetGround(Transform parent, Shader shader, Texture2D asphalt, Texture2D footway, Texture2D kerbConcrete)
        {
            for (int i = 0; i < BatchSize; i++) buffers[i] = new Buffer();
            owner = parent;
            material = new Material(shader);
            snowNoise = CreateSnowNoise();
            material.SetTexture("_SnowNoise", snowNoise);
            material.SetTexture("_Traffic", Texture2D.blackTexture);
            material.SetTexture("_Asphalt", asphalt);
            material.SetTexture("_Footway", footway);
            material.SetTexture("_KerbConcrete", kerbConcrete);
            material.SetTexture("_SoleRelief", Resources.Load<Texture2D>("FootpathSoleRelief"));
            const float half = StreetPlan.Limit;
            material.SetVector("_RoadFieldMap", new Vector4(half, half, .5f / half, .5f / half));
            grass = new KerbGrass(parent, material);
            material.SetFloat("_Span", StreetPlan.Limit * 2);
            for (int z = -StreetPlan.Limit; z < StreetPlan.Limit; z += Size)
            for (int x = -StreetPlan.Limit; x < StreetPlan.Limit; x += Size)
            {
                var go = new GameObject($"Покрытие {x} / {z}");
                go.transform.SetParent(parent, false);
                var mesh = new Mesh { name = go.name };
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                var collider = go.AddComponent<MeshCollider>();
                collider.enabled = false;
                var tile = new Tile { origin = new Vector2(x,z), mesh = mesh, filter = filter, collider = collider, renderer = renderer };
                if (x > -StreetPlan.Limit) tile.border.Link(2, tiles[tiles.Count - 1].border);
                if (z > -StreetPlan.Limit) tile.border.Link(0, tiles[tiles.Count - 2 * StreetPlan.Limit / Size].border);
                tiles.Add(tile);
            }
        }

        // A single 85 KiB mipmapped table serves the entire courtyard. The
        // sampler filters out grains smaller than a pixel as the camera rises.
        static Texture2D CreateSnowNoise()
        {
            var texture = new Texture2D(256, 256, TextureFormat.R8, true, true)
                { name = "Snow grains", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var values = texture.GetRawTextureData<byte>();
            uint seed = 381027;
            int count = texture.width * texture.height;
            for (int i = 0; i < count; i++)
            {
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                values[i] = (byte)(seed >> 24);
            }
            texture.Apply(true, true);
            return texture;
        }

        public void Dispose()
        {
            foreach (var tile in tiles)
            {
                if (tile.roadPaint) Release(tile.roadPaint);
                if (tile.bootTrail) Release(tile.bootTrail);
                if (tile.renderer) Release(tile.renderer.gameObject);
                if (tile.marks) Release(tile.marks);
                if (tile.displacement) Release(tile.displacement);
                if (tile.soot) Release(tile.soot);
                Release(tile.mesh);
                Release(tile.distant);
                Release(tile.relief);
                Release(tile.trailDetail);
                Release(tile.contact);
            }
            foreach (var plume in steam) if (plume) Release(plume.gameObject);
            steam.Clear();
            if (grass.root) Release(grass.root);
            Release(grass.mesh);
            Release(snowNoise);
            Release(material);
            if (traffic) Release(traffic);
            if (footpaths) Release(footpaths);
        }

        static void Release(Object asset)
        {
            if (Application.isPlaying) Object.Destroy(asset);
            else Object.DestroyImmediate(asset);
        }

        void Flush(int count)
        {
            Parallel.For(0, count, i =>
            {
                var buffer = buffers[i];
                var tile = buffer.tile;
                buffer.mesh.Build(tile.part, tile.origin, tile.detailed, tile.border);
            });
            for (int i = 0; i < count; i++)
            {
                var buffer = buffers[i];
                buffer.tile.collider.sharedMesh = null;
                buffer.mesh.Upload(buffer.tile.mesh);
                if (buffer.tile.detailed || HasSnow)
                {
                    if (!buffer.tile.contact) buffer.tile.contact = new Mesh { name = "Street contact" };
                    buffer.mesh.UploadContact(buffer.tile.contact);
                }
                else if (buffer.tile.contact)
                {
                    Release(buffer.tile.contact);
                    buffer.tile.contact = null;
                }
                buffer.tile.walks?.Clear();
                if (buffer.tile.detailed) buffer.mesh.CollectWalks(buffer.tile.walks ??= new());
                buffer.tile.tufts.Clear();
                buffer.tile.tufts.AddRange(buffer.mesh.tufts);
                var tile = buffer.tile;
                if (tile.useDistant) tile.filter.sharedMesh = tile.mesh;
                tile.useDistant = false;
                if (HasSnow && tile.detailed && buffer.mesh.PrepareDistantSnow(tile.part))
                {
                    if (!tile.distant) tile.distant = new Mesh { name = "Distant street snow" };
                    buffer.mesh.Upload(tile.distant);
                }
                else if (tile.distant)
                {
                    Release(tile.distant);
                    tile.distant = null;
                }
            }
        }

        internal PedestrianMap WalkingMap()
        {
            var map = new PedestrianMap();
            foreach (var tile in tiles)
                if (tile.walks != null) map.Add(tile.walks);
            return map;
        }

        public void Build(StreetPlan plan)
        {
            string oldTraffic = surface?.TrafficKey;
            surface = new StreetSurface(plan);
            bool changed = lastCover != plan.cover;
            lastCover = plan.cover;
            int count = 0;
            foreach (var tile in tiles)
            {
                var part = surface.Tile(tile.origin + Vector2.one * (Size * .5f), Size * .708f, out var key, out bool detailed);
                // Reuse the mesh, but don't pin an older plan's entire footpath field.
                tile.part = part;
                if (tile.key == key) continue;
                changed = true;
                tile.key = key;
                tile.bakeTrail = true;
                tile.detailed = detailed;
                buffers[count++].tile = tile;
                if (count < BatchSize) continue;
                Flush(count);
                count = 0;
            }
            if (count > 0) Flush(count);
            UpdateCrosswalks(plan);
            if (!changed) return;
            count = 0;
            foreach (var tile in tiles)
            {
                if (!tile.border.Gather()) continue;
                buffers[count++].tile = tile;
                if (count < BatchSize) continue;
                Flush(count);
                count = 0;
            }
            if (count > 0) Flush(count);
            SyncSteam();
            grass.Clear();
            if (plan.cover == Cover.Dry)
                foreach (var tile in tiles)
                foreach (var root in tile.tufts) grass.Add(root);
            grass.Upload();
            if (oldTraffic != surface.TrafficKey)
            {
                if (traffic) Release(traffic);
                float span = StreetPlan.Limit * 2f;
                traffic = surface.TrafficKey != null ? StreetTraffic.Bake(plan, out span) : null;
                material.SetFloat("_Span", span);
                material.SetTexture("_Traffic", traffic ? traffic : Texture2D.blackTexture);
            }
            if (surface.PathPixels != null)
            {
                const int size = StreetSurface.PathSize;
                if (!footpaths) footpaths = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
                    { name = "Painted footpaths", wrapMode = TextureWrapMode.Clamp };
                footpaths.SetPixels32(surface.PathPixels);
                footpaths.Apply(false);
            }
            material.SetTexture("_Footpaths", surface.PathPixels != null ? footpaths : Texture2D.blackTexture);
            ClearTracks();
            BakeTrails(plan);
        }

        // Permanent steps use the live sole rasterizer, but survive track trimming.
        void BakeTrails(StreetPlan plan)
        {
            foreach (var tile in tiles)
            {
                if (!tile.bakeTrail || !tile.bootTrail) continue;
                Release(tile.bootTrail);
                tile.bootTrail = null;
                BindBase(tile);
                tile.steps = null;
            }
            if (HasSnow)
                foreach (var street in plan.items)
                    if (street.kind == Feature.BootTrail)
                        foreach (var run in street.Runs()) WalkTrail(run);
            distantTiles.Clear();
            trailTiles.Clear();
            foreach (var tile in tiles)
            {
                if (tile.bootTrail) trailTiles.Add(tile);
                if (tile.distant) distantTiles.Add(tile);
                if (!tile.bakeTrail) continue;
                tile.bakeTrail = false;
                if (!tile.bootTrail) continue;
                tile.bootTrail.Apply(true, true);
                BindBase(tile);
            }
        }

        void BindBase(Tile tile)
        {
            block.Clear();
            if (tile.roadPaint) BindPaint(tile);
            if (tile.bootTrail)
            {
                block.SetTexture("_BootTrail", tile.bootTrail);
                block.SetVector("_TrackOrigin", new Vector4(tile.origin.x, tile.origin.y, 1f / Size, 1));
            }
            tile.renderer.SetPropertyBlock(block.isEmpty ? null : block);
        }

        void WalkTrail(Street street)
        {
            // Short, overlapping strides in both directions break up the sole outlines.
            var random = new System.Random(Mathf.RoundToInt(street.a.x * 173 + street.a.y * 593));
            float Jitter() => (float)random.NextDouble() * 2 - 1;
            float spread = Mathf.Clamp01((street.width - .12f) / .46f);
            int passes = Mathf.Max(4, Mathf.RoundToInt(street.width * 16));
            for (int pass = 0; pass < passes; pass++)
            {
                bool left = pass % 2 == 0;
                float lane = (pass / (passes - 1f) - .5f) * Mathf.Max(0, street.width - .41f);
                float drift = 0;
                float next = .15f + .14f * Jitter();
                bool stamped = false;
                for (int i = 1; i < street.stroke.Length; i++)
                {
                    var start = street.stroke[i - 1];
                    var delta = street.stroke[i] - start;
                    float length = delta.magnitude;
                    var axis = delta.normalized;
                    var right = new Vector2(axis.y, -axis.x);
                    while (next < length)
                    {
                        float sign = left ? -1 : 1;
                        drift = Mathf.Clamp(.78f * drift + .065f * Jitter(), -.11f, .11f);
                        var point = start + axis * next + right * (lane + spread * (drift + sign * .11f + .042f * Jitter()));
                        var forward = (axis + right * (.12f * sign + .48f * Jitter())).normalized;
                        if ((pass & 2) != 0) forward = -forward;
                        Paint(point, true, forward, left, trailWidth: street.width);
                        left = !left;
                        stamped = true;
                        next += SnowFootprints.StepDistance * (.53f + .21f * Jitter());
                    }
                    next -= length;
                }
                if (!stamped) Paint(street.a + Vector2.right * lane, true, Vector2.up, left, trailWidth: street.width);
            }
        }

        public void Drive(bool enabled)
        {
            foreach (var tile in tiles)
            {
                tile.collider.enabled = enabled;
                if (enabled && !tile.collider.sharedMesh)
                {
                    var contact = tile.contact ? tile.contact : tile.mesh;
                    contact.RecalculateBounds();
                    Physics.BakeMesh(contact.GetEntityId(), false);
                    tile.collider.sharedMesh = contact;
                }
            }
        }

        public void ClearTracks()
        {
            foreach (var tile in tiles) ClearTracks(tile);
            changedTracks.Clear();
            pendingRelief.Clear();
        }

        internal void TrimTracks(Vector3 focus, Plane[] planes)
        {
            foreach (var tile in tiles)
            {
                if (tile.marks == null && tile.soot == null && tile.relief == null && !tile.pending) continue;
                if (!tile.melted && !DeformableSnow.KeepRegion(tile.origin, focus, planes)) ClearTracks(tile);
            }
            changedTracks.RemoveAll(tile => !tile.dirty);
            pendingRelief.RemoveAll(tile => !tile.pending);
        }

        void ClearTracks(Tile tile)
        {
            DropTrailDetail(tile);
            if (tile.useDistant) tile.filter.sharedMesh = tile.mesh;
            tile.useDistant = false;
            if (tile.relief && !tile.distant) distantTiles.Remove(tile);
            tile.pending = tile.dirty = false;
            tile.patches = null;
            tile.refinement = null;
            tile.reliefLod = 0;
            tile.unmapped = default;
            if (tile.relief)
            {
                tile.filter.sharedMesh = tile.mesh;
                Release(tile.relief);
                tile.relief = null;
            }
            if (tile.melted || tile.marks || tile.soot || tile.displacement)
            {
                tile.melted = false;
                BindBase(tile);
            }
            if (tile.marks) Release(tile.marks);
            if (tile.soot) Release(tile.soot);
            if (tile.displacement) Release(tile.displacement);
            tile.marks = tile.soot = tile.displacement = null;
        }

        internal int FlushTracks(Camera view = null)
        {
            if (changedTracks.Count == 0) return 0;
            if (view) GeometryUtility.CalculateFrustumPlanes(view, trailPlanes);
            // Paint into CPU memory even off screen. Keep a single queued entry
            // until the tile comes into view, then upload all accumulated prints.
            int pending = 0;
            for (int i = 0; i < changedTracks.Count; i++)
            {
                var tile = changedTracks[i];
                if (view && !GeometryUtility.TestPlanesAABB(trailPlanes, tile.renderer.bounds))
                {
                    changedTracks[pending++] = tile;
                    continue;
                }
                tile.marks.Apply(true);
                tile.dirty = false;
            }
            int uploaded = changedTracks.Count - pending;
            changedTracks.RemoveRange(pending, uploaded);
            return uploaded;
        }

        internal void ScorchPaving(VehicleHeat heat)
        {
            if (!HasSnow) return;
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            for (int row = Cell(heat.min.y); row <= Cell(heat.max.y); row++)
            for (int col = Cell(heat.min.x); col <= Cell(heat.max.x); col++)
            {
                var tile = tiles[row * TileCount + col];
                heat.Apply(ref tile.soot, tile.renderer, tile.origin, Size, p =>
                {
                    var s = tile.part.Sample(p);
                    return s.snow < .1f ? 0 : s.snowDepth;
                });
            }
        }

        internal float SnowDepth(Vector3 contact, bool forAudio = false)
        {
            if (!HasSnow) return 0;
            var s = surface.Sample(new Vector2(contact.x, contact.z));
            if (s.snow < .1f) return 0;
            // A thin film still takes a footprint, but the sole hits the hard
            // surface. A bank or a pile painted over the path is loose again.
            if (forAudio && s.snowDepth < .08f &&
                (s.asphalt >= .5f || s.pavement >= .5f || s.kerb >= .5f || s.trail >= .45f)) return 0;
            return s.snowDepth;
        }

        internal void StampBoot(Vector3 point, Vector3 forward, bool left)
        {
            if (SnowDepth(point) <= 0) return;
            var axis = new Vector2(forward.x, forward.z);
            Paint(new Vector2(point.x, point.z), true, axis.sqrMagnitude > .001f ? axis.normalized : Vector2.up, left);
        }

        internal void StampPaw(Vector3 point, Vector2 axis)
        {
            if (WorldAtmosphere.SnowTracksOff || SnowDepth(point) <= 0) return;
            Paint(new Vector2(point.x, point.z), false, axis, false, paw: true);
        }

        // A broad rear pad and two pairs of toes. Feather the edges over a
        // texel so the small toes survive diagonal steps on the 512² mask.
        static float PawPressure(float along, float across)
        {
            static float Pad(float x, float y) => Mathf.Clamp01(1.45f - x * x - y * y);
            float side = Mathf.Abs(across);
            float heel = Pad(side / .034f, (along + .026f) / .025f);
            float inner = Pad((side - .016f) / .015f, (along - .036f) / .021f);
            float outer = Pad((side - .043f) / .015f, (along - .010f) / .019f);
            return Mathf.Max(heel, Mathf.Max(inner, outer));
        }

        internal void StampCrate(Vector3 point, Vector2 axis, Vector2 half)
        {
            if (!HasSnow) return;
            var center = new Vector2(point.x, point.z);
            var sample = surface.Sample(center);
            if (sample.snow < .1f || sample.snowDepth <= 0 || point.y > sample.height + .03f) return;
            Paint(center, false, axis, false, crate: half);
        }

        // Paint a swept contact patch rather than overlapping discs every 6 cm.
        // Carry the tread phase across physics steps, turns and tile boundaries.
        const float Pitch = .105f;
        internal float StampTyre(Vector2 start, Vector2 end, float travel = 0, float skid = 0, bool onRim = false)
        {
            var delta = end - start;
            float length = delta.magnitude;
            var axis = length > .0001f ? delta / length : Vector2.up;
            int count = Mathf.Max(1, Mathf.CeilToInt(length / .4f));
            float step = length / count;
            for (int i = 0; i < count; i++)
                Paint(start + axis * (step * i), false, axis, false, step, travel + step * i, skid, onRim: onRim);
            return Mathf.Repeat(travel + length, Pitch);
        }

        // A footprint can straddle four tiles. Only upload touched tiles once
        // per frame. Red stores tyres and green stores boots, paws and crates.
        void Paint(Vector2 point, bool boot, Vector2 axis, bool left, float length = 0, float travel = 0,
            float skid = 0, Vector2 crate = default, float trailWidth = 0, bool onRim = false, bool paw = false)
        {
            bool authored = trailWidth > 0;
            bool box = crate.x > 0;
            float reach = box ? crate.magnitude : authored ? .30f : boot ? .17f : paw || onRim ? .077f : .137f;
            int channel = boot || box || paw ? 1 : 0;
            var end = point + axis * length;
            var low = Vector2.Min(point, end) - Vector2.one * reach;
            var high = Vector2.Max(point, end) + Vector2.one * reach;
            int Cell(float value) => Mathf.Clamp(Mathf.FloorToInt((value + StreetPlan.Limit) / Size), 0, TileCount - 1);
            for (int row = Cell(low.y); row <= Cell(high.y); row++)
            for (int col = Cell(low.x); col <= Cell(high.x); col++)
            {
                var tile = tiles[row * TileCount + col];
                bool changed = false;
                if (authored)
                {
                    if (!tile.bakeTrail) continue;
                    // Store only the placements. A single scratch grid serves all close tiles.
                    var steps = tile.steps ??= new();
                    float press = (.031f + .056f * Mathf.PerlinNoise(point.x * 4.1f + 32, point.y * 4.1f + 17))
                        * Mathf.Clamp01(trailWidth / Street.DefaultBootWidth);
                    steps.Add((point - tile.origin, axis, press));
                    if (!tile.bootTrail)
                    {
                        tile.bootTrail = new Texture2D(TrackSize, TrackSize, TextureFormat.R8, true, true)
                            { name = "Тропинка", wrapMode = TextureWrapMode.Clamp };
                        tile.bootTrail.GetPixelData<byte>(0).AsSpan().Clear();
                    }
                }
                else if (!tile.marks)
                {
                    tile.marks = new Texture2D(TrackSize, TrackSize, TextureFormat.RG16, true, true)
                        { wrapMode = TextureWrapMode.Clamp };
                    tile.marks.GetPixelData<byte>(0).AsSpan().Clear();
                    changed = true;
                    tile.renderer.GetPropertyBlock(block);
                    block.SetTexture("_Tracks", tile.marks);
                    block.SetVector("_TrackOrigin", new Vector4(tile.origin.x, tile.origin.y, 1f / Size, tile.bootTrail ? 1 : 0));
                    tile.renderer.SetPropertyBlock(block);
                }
                var pixels = authored ? tile.bootTrail.GetPixelData<byte>(0) : tile.marks.GetPixelData<byte>(0);
                var p = (point - tile.origin) * Scale - Vector2.one * .5f;
                var a = (low - tile.origin) * Scale;
                var b = (high - tile.origin) * Scale;
                int x0 = Mathf.Max(0, (int)a.x), x1 = Mathf.Min(TrackSize - 1, (int)b.x);
                int y0 = Mathf.Max(0, (int)a.y), y1 = Mathf.Min(TrackSize - 1, (int)b.y);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x - p.x) / Scale, dy = (y - p.y) / Scale;
                    float along = dx * axis.x + dy * axis.y;
                    float across = dx * axis.y - dy * axis.x;
                    float mask;
                    if (box)
                    {
                        float edge = Mathf.Min(crate.x - Mathf.Abs(along), crate.y - Mathf.Abs(across));
                        // Soft compression with a darker rim under the frame.
                        mask = Mathf.Clamp01(edge * 45f) * (.5f + .38f * Mathf.Clamp01(2f - edge * 24f));
                    }
                    else if (paw) mask = PawPressure(along, across);
                    else if (boot)
                    {
                        mask = DeformableSnow.SoleDepth(along, across, left) / .02f;
                        if (authored)
                        {
                            // Shuffling through powder drags loose grains behind the heel.
                            float drag = (along + .055f) / .225f;
                            float side = across / .106f;
                            float scuff = Mathf.Clamp01(1 - drag * drag - side * side);
                            mask = .32f * mask + .42f * scuff;
                        }
                    }
                    else if (onRim)
                    {
                        // A bare rim cuts a narrow, continuous rut even when rolling freely.
                        float over = along - Mathf.Clamp(along, 0, length);
                        mask = Mathf.Clamp01((reach * reach - across * across - over * over) * 280f);
                    }
                    else
                    {
                        float over = along - Mathf.Clamp(along, 0, length);
                        float r2 = across * across + over * over;
                        if (r2 >= reach * reach) continue;
                        // Two shoulders and diagonal grooves in the existing R8
                        // channel. A locked wheel smears the pattern away.
                        float side = Mathf.Abs(across);
                        float phase = (travel + along - side * .64f) / Pitch;
                        float slot = Mathf.Abs(phase - Mathf.Floor(phase + .5f));
                        float groove = Mathf.Clamp01((.25f - slot) * 8);
                        float rib = Mathf.Clamp01(1 - Mathf.Abs(side - .047f) * 68);
                        float tread = Mathf.Max(groove, rib) * (1 - skid);
                        mask = Mathf.Clamp01((reach * reach - r2) * 112) * (1 - .42f * tread);
                    }
                    if (mask <= 0) continue;
                    int index = x + y * TrackSize;
                    if (!authored) index = 2 * index + channel;
                    if (authored) pixels[index] = (byte)(pixels[index] + (255 - pixels[index]) * mask);
                    else
                    {
                        byte value = (byte)(mask * 255);
                        if (value <= pixels[index]) continue;
                        pixels[index] = value;
                        changed = true;
                    }
                }
                if (!changed || tile.dirty) continue;
                tile.dirty = true;
                changedTracks.Add(tile);
            }
        }
    }
}
