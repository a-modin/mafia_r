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
        StreetTraffic.Tracks traffic;
        Texture2D footpaths;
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
            internal bool hasDistant;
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
            var sample = LocalSample(point);
            float loose = sample.bed - sample.drive;
            return loose > .001f ? new Vector2(sample.bed, loose) : Vector2.zero;
        }
        // Each tile already has all routes reaching its borders, including
        // off-screen tiles. Use the same spatial filter as the collision mesh.
        SurfacePoint LocalSample(Vector2 point)
        {
            var local = StreetPlan.Inside(point) ? TileAt(point).part : null;
            return (local ?? surface).Sample(point);
        }

        internal float HeightAt(Vector2 point) => LocalSample(point).drive;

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
            public List<ParkingSpace> parking;
            public List<Vector2Int> walks;
            public Vector2 origin;
            public readonly StreetMesh.Border border = new();
            public StreetSurface part;
            public bool detailed;
            public Mesh mesh, contact;
            public long baselineOffset;
            public int baselineLength;
            public int keepVersion, requestVersion;
            public float priority;
            public Mesh relief, trailDetail, distant;
            public bool useDistant, melted;
            public int reliefLod, trailLod;
            public MeshFilter filter;
            public Rect disturbed, unmapped;
            public bool pending;
            public List<(Rect bounds, float spacing)> patches;
            public float[] refinement;
            public MeshRenderer renderer;
            public Texture2D marks, soot, bootTrail, displacement, roadPaint, ruts;
            public Vector4 rutMap;
            public List<(Vector2 point, Vector2 axis, float depth)> steps;
            public bool bakeTrail;
            public bool dirty, tracksBound;
            public RectInt dirtyPixels;
            public MeshCollider collider;
            public bool cooking;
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
            for (int z = -StreetPlan.Limit; z < StreetPlan.Limit; z += Size)
            for (int x = -StreetPlan.Limit; x < StreetPlan.Limit; x += Size)
            {
                var tile = new Tile { origin = new Vector2(x, z) };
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
            FinishContacts(true);
            foreach (var tile in tiles)
            {
                if (tile.roadPaint) Release(tile.roadPaint);
                if (tile.ruts) Release(tile.ruts);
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
            traffic = null;
            if (footpaths) Release(footpaths);
        }

        static void Release(Object asset)
        {
            if (!asset) return;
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
            bool needsDistant = false;
            for (int i = 0; i < count; i++)
            {
                var buffer = buffers[i];
                needsDistant |= buffer.tile.detailed;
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
            }

            // The distant pass reuses the sample grid and mutates the vertex buffers.
            // Run it after all full meshes have been uploaded, before reusing the batch.
            bool snow = HasSnow;
            if (snow && needsDistant)
                Parallel.For(0, count, i =>
                {
                    var buffer = buffers[i];
                    buffer.hasDistant = buffer.tile.detailed && buffer.mesh.PrepareDistantSnow(buffer.tile.part);
                });
            for (int i = 0; i < count; i++)
            {
                var buffer = buffers[i];
                var tile = buffer.tile;
                if (snow && tile.detailed && buffer.hasDistant)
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
            foreach (var _ in BuildSteps(plan)) { }
        }

        // Each yield follows a completed batch, with no mesh jobs left in flight.
        internal IEnumerable<float> BuildSteps(StreetPlan plan, string cachePath = null)
        {
            if (baselinePath != null)
            {
                RestoreStreetDetail();
                baselinePath = null;
            }
            bool initial = surface == null;
            string oldTraffic = surface?.TrafficKey;
            surface = new StreetSurface(plan);
            var tracks = oldTraffic != surface.TrafficKey && surface.TrafficKey != null
                ? StreetTraffic.PrepareAsync(plan, tiled: true) : null;
            var streets = initial ? new List<Tile>() : null;
            var bake = initial ? cachePath ?? BakeFile(plan) : null;
            bool restored = initial && bake != null && CityBake.Read(bake, ReadBase);
            if (restored)
            {
                baselinePath = bake;
                Debug.Log("City bake loaded: local street surfaces, snow and contact meshes");
            }
            else if (initial)
            {
                foreach (var tile in tiles)
                {
                    if (tile.renderer) ReleaseSurface(tile);
                    CreateSurface(tile);
                }
            }
            bool changed = lastCover != plan.cover;
            lastCover = plan.cover;
            int count = 0, visited = 0;
            foreach (var tile in tiles)
            {
                visited++;
                var part = surface.Tile(tile.origin + Vector2.one * (Size * .5f), Size * .708f, out var key, out bool detailed);
                // Reuse the mesh, but don't pin an older plan's entire footpath field.
                tile.part = part;
                if (tile.key == key) continue;
                changed = true;
                tile.key = key;
                tile.bakeTrail = true;
                tile.detailed = detailed;
                if (restored) continue;
                if (initial && detailed)
                {
                    streets.Add(tile);
                    continue;
                }
                buffers[count++].tile = tile;
                if (count < BatchSize) continue;
                Flush(count);
                count = 0;
                yield return (initial ? .2f : .8f) * visited / tiles.Count;
            }
            if (count > 0) Flush(count);

            // On first load nearly all road tiles need neighbours' edge vertices.
            // Determine those requests together, without uploading temporary meshes.
            if (initial && !restored)
            {
                for (int start = 0; start < streets.Count; start += BatchSize)
                {
                    int length = Mathf.Min(BatchSize, streets.Count - start);
                    Parallel.For(0, length, i =>
                    {
                        var tile = streets[start + i];
                        buffers[i].mesh.PrepareGrid(tile.part, tile.origin, true, tile.border);
                    });
                    yield return .2f + .3f * (start + length) / streets.Count;
                }
            }
            UpdateRoadPaint(plan, restored);
            if (!changed && oldTraffic == surface.TrafficKey) yield break;
            count = visited = 0;
            foreach (var tile in tiles)
            {
                visited++;
                if (restored) break;
                bool edgeChanged = tile.border.Gather();
                if (!edgeChanged && !(initial && tile.detailed)) continue;
                buffers[count++].tile = tile;
                if (count < BatchSize) continue;
                Flush(count);
                count = 0;
                yield return initial ? .5f + .5f * visited / tiles.Count : .8f + .2f * visited / tiles.Count;
            }
            if (count > 0) Flush(count);
            SyncSteam();
            grass.Clear();
            if (plan.cover == Cover.Dry)
                foreach (var tile in tiles)
                foreach (var root in tile.tufts) grass.Add(root);
            grass.Upload();
            if (surface.PathPixels != null)
            {
                const int size = StreetSurface.PathSize;
                if (!footpaths) footpaths = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
                    { name = "Painted footpaths", wrapMode = TextureWrapMode.Clamp };
                footpaths.SetPixels32(surface.PathPixels);
                footpaths.Apply(false);
            }
            material.SetTexture("_Footpaths", surface.PathPixels != null ? footpaths : Texture2D.blackTexture);
            if (!restored)
            {
                ClearTracks();
                BakeTrails(plan);
                if (bake != null && CityBake.Write(bake, WriteBase)) baselinePath = bake;
            }
            if (baselinePath != null) StartStreetStreaming();
            if (oldTraffic != surface.TrafficKey)
            {
                traffic = tracks?.GetAwaiter().GetResult();
                foreach (var tile in tiles)
                    if (tile.renderer) UpdateTraffic(tile);
            }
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
                tile.bootTrail.Apply(true, false);
                BindBase(tile);
            }
        }

        // Only occupied spaces participate. Keep them separate from persistent tyre marks.
        internal sealed class ParkingSpace
        {
            internal readonly Vector4 pose, extent;
            internal readonly Vector2 low, high;

            internal bool Contains(BoxCollider hull)
            {
                if (!hull) return false;
                var t = hull.transform;
                var p = t.TransformPoint(hull.center);
                var delta = new Vector2(p.x - pose.x, p.z - pose.y);
                return delta.sqrMagnitude < .36f && t.forward.x * pose.z + t.forward.z * pose.w > .98f;
            }

            internal ParkingSpace(BoxCollider hull)
            {
                var t = hull.transform;
                var p = t.TransformPoint(hull.center);
                var axis = new Vector2(t.forward.x, t.forward.z).normalized;
                var half = Vector3.Scale(hull.size, t.lossyScale) * .5f;
                pose = new Vector4(p.x, p.z, axis.x, axis.y);
                extent = new Vector4(half.x, half.z, 0, 0);
                var reach = new Vector2(Mathf.Abs(axis.y) * half.x + Mathf.Abs(axis.x) * half.z,
                    Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.z) + Vector2.one * .25f;
                low = new Vector2(p.x, p.z) - reach;
                high = new Vector2(p.x, p.z) + reach;
            }
        }

        // Two vectors per body. A street tile is ten metres across.
        readonly Vector4[] parkingData = new Vector4[48];
        internal void SetParking(ParkingSpace space, bool occupied)
        {
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            for (int z = Cell(space.low.y); z <= Cell(space.high.y); z++)
            for (int x = Cell(space.low.x); x <= Cell(space.high.x); x++)
            {
                var tile = tiles[z * TileCount + x];
                if (occupied) (tile.parking ??= new()).Add(space);
                else if (tile.parking != null && tile.parking.Remove(space) && tile.parking.Count == 0)
                    tile.parking = null;
                if (!tile.renderer) continue;
                if (tile.parking == null && !tile.marks && !tile.soot && !tile.displacement)
                {
                    BindBase(tile);
                    continue;
                }
                tile.renderer.GetPropertyBlock(block);
                BindParking(tile);
                tile.renderer.SetPropertyBlock(block);
            }
        }

        void BindParking(Tile tile)
        {
            int count = Mathf.Min(tile.parking?.Count ?? 0, parkingData.Length / 2);
            block.SetFloat("_ParkingCount", count);
            System.Array.Clear(parkingData, 0, parkingData.Length);
            for (int i = 0; i < count; i++)
            {
                parkingData[2*i] = tile.parking[i].pose;
                parkingData[2*i+1] = tile.parking[i].extent;
            }
            block.SetVectorArray("_ParkingData", parkingData);
        }

        void UpdateTraffic(Tile tile)
        {
            bool hadPage = tile.ruts;
            if (hadPage) Release(tile.ruts);
            tile.ruts = traffic?.Page(tile.origin, out tile.rutMap);
            if (hadPage || tile.ruts) BindBase(tile);
        }

        void BindBase(Tile tile)
        {
            block.Clear();
            if (tile.ruts)
            {
                block.SetTexture("_Traffic", tile.ruts);
                block.SetVector("_TrafficMap", tile.rutMap);
            }
            if (tile.parking != null) BindParking(tile);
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
            foreach (var _ in DriveSteps(enabled)) { }
        }

        internal IEnumerable<float> DriveSteps(bool enabled)
        {
            FinishContacts(true);
            driving = enabled;
            int visited = 0;
            foreach (var tile in tiles)
            {
                if (!tile.collider) continue;
                tile.collider.enabled = enabled;
                var contact = tile.contact ? tile.contact : tile.mesh;
                if (enabled && tile.collider.sharedMesh != contact)
                {
                    contact.RecalculateBounds();
                    Physics.BakeMesh(contact.GetEntityId(), false);
                    tile.collider.sharedMesh = contact;
                }
                if (++visited % 128 == 0) yield return (float)visited / tiles.Count;
            }
        }

        // Only touched tiles can carry runtime state. Authored boot trails
        // and road markings are part of the baseline and stay intact.
        readonly HashSet<Tile> touched = new();
        readonly List<Tile> expired = new();

        public void ClearTracks()
        {
            foreach (var tile in tiles) if (tile.renderer) ClearTracks(tile);
            touched.Clear();
            changedTracks.Clear();
            pendingRelief.Clear();
            deferredRelief.Clear();
        }

        internal void TrimTracks(Vector3 focus, Plane[] planes, bool forgetMelt = false)
        {
            expired.Clear();
            foreach (var tile in touched)
                if ((!tile.melted || forgetMelt) && !DeformableSnow.KeepRegion(tile.origin, focus, planes))
                    expired.Add(tile);
            foreach (var tile in expired)
            {
                ClearTracks(tile);
                touched.Remove(tile);
            }
            changedTracks.RemoveAll(tile => !tile.dirty);
            pendingRelief.RemoveAll(tile => !tile.pending);
        }

        void ClearTracks(Tile tile)
        {
            deferredRelief.Remove(tile);
            DropTrailDetail(tile);
            if (tile.useDistant && tile.mesh) tile.filter.sharedMesh = tile.mesh;
            tile.useDistant = !tile.mesh;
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
            tile.tracksBound = false;
        }

        void BindTracks(Tile tile)
        {
            tile.renderer.GetPropertyBlock(block);
            block.SetTexture("_Tracks", tile.marks);
            block.SetVector("_TrackOrigin", new Vector4(tile.origin.x, tile.origin.y, 1f / Size, tile.bootTrail ? 1 : 0));
            tile.renderer.SetPropertyBlock(block);
            tile.tracksBound = true;
        }

        internal int FlushTracks(Camera view = null)
        {
#if UNITY_EDITOR
            using var measureStreetTracks = DriveMainTrace.Measure(MainPart.StreetTracks);
#endif
            if (changedTracks.Count == 0) return 0;
            if (view) GeometryUtility.CalculateFrustumPlanes(view, trailPlanes);
            // A corner can reveal many accumulated tracks at once. Keep the queue
            // in FIFO order so a continuously stamped tile cannot starve the rest.
            // A camera-less flush is still a full barrier for callers and tests.
            bool limited = streaming && view;
            double until = limited ? Time.realtimeSinceStartupAsDouble + .0007 : double.PositiveInfinity;
            int pending = 0, uploaded = 0;
            for (int i = 0; i < changedTracks.Count; i++)
            {
                var tile = changedTracks[i];
                if (view && !GeometryUtility.TestPlanesAABB(trailPlanes, tile.renderer.bounds))
                {
                    changedTracks[pending++] = tile;
                    continue;
                }
                UploadTracks(tile.marks, tile.dirtyPixels);
                if (!tile.tracksBound) BindTracks(tile);
                tile.dirty = false;
                uploaded++;
                if (limited && (uploaded == 4 || Time.realtimeSinceStartupAsDouble >= until))
                {
                    // Pending entries were compacted above. Remove just the holes,
                    // leaving any untouched tail in the same list.
                    break;
                }
            }
            changedTracks.RemoveRange(pending, uploaded);
            return uploaded;
        }

        // A wheel usually changes just a few hundred of the 512² pixels. Keep
        // the full RG16 chain, but filter only the parents of changed texels.
        static void UploadTracks(Texture2D marks, RectInt dirty)
        {
            if (dirty.width * dirty.height > TrackSize * TrackSize / 16)
            {
                // Large accumulated edits are faster with Unity's native filter.
                marks.Apply(true);
                return;
            }
            int x0 = dirty.xMin, x1 = dirty.xMax, y0 = dirty.yMin, y1 = dirty.yMax;
            // RG16 has tightly packed levels, largest first. One view avoids
            // entering Unity for each mip on every visible wheel contact.
            var data = marks.GetRawTextureData<byte>().AsSpan();
            var source = data.Slice(0, TrackSize * TrackSize * 2);
            int size = TrackSize;
            while (size > 1)
            {
                data = data.Slice(source.Length);
                x0 >>= 1;
                y0 >>= 1;
                x1 = (x1 + 1) >> 1;
                y1 = (y1 + 1) >> 1;
                int stride = size * 2;
                size >>= 1;
                var target = data.Slice(0, size * size * 2);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int src = y * 2 * stride + x * 4;
                    int dst = (y * size + x) * 2;
                    // Match Unity's linear box filter, including truncation after
                    // each horizontal pair before the vertical average.
                    for (int channel = 0; channel < 2; channel++)
                    {
                        int i = src + channel;
                        int a = (source[i] + source[i + 2]) >> 1;
                        int b = (source[i + stride] + source[i + stride + 2]) >> 1;
                        target[dst + channel] = (byte)((a + b) >> 1);
                    }
                }
                source = target;
            }
            marks.Apply(false);
        }

        internal void ScorchPaving(VehicleHeat heat)
        {
            if (!HasSnow) return;
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            for (int row = Cell(heat.min.y); row <= Cell(heat.max.y); row++)
            for (int col = Cell(heat.min.x); col <= Cell(heat.max.x); col++)
            {
                var tile = tiles[row * TileCount + col];
                if (!tile.renderer) continue;
                touched.Add(tile);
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
            var s = LocalSample(new Vector2(contact.x, contact.z));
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
            var sample = LocalSample(center);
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
                if (!tile.renderer) continue;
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
                    touched.Add(tile);
                    tile.marks = new Texture2D(TrackSize, TrackSize, TextureFormat.RG16, true, true)
                        { wrapMode = TextureWrapMode.Clamp };
                    tile.marks.GetRawTextureData<byte>().AsSpan().Clear();
                    changed = true;
                    // A queued texture has no initialized GPU mip chain yet.
                    if (!streaming) BindTracks(tile);
                }
                // Borrow the mip only for this paint call. Avoid checking the native
                // texture handle again on every read and write inside the raster loop.
                var pixels = (authored ? tile.bootTrail.GetPixelData<byte>(0) : tile.marks.GetPixelData<byte>(0)).AsSpan();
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
                if (!changed) continue;
                if (tile.dirty)
                {
                    x0 = Mathf.Min(x0, tile.dirtyPixels.xMin);
                    y0 = Mathf.Min(y0, tile.dirtyPixels.yMin);
                    x1 = Mathf.Max(x1, tile.dirtyPixels.xMax - 1);
                    y1 = Mathf.Max(y1, tile.dirtyPixels.yMax - 1);
                }
                tile.dirtyPixels = new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
                if (tile.dirty) continue;
                tile.dirty = true;
                changedTracks.Add(tile);
            }
        }
    }
}
