using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Unity.Jobs;
using UnityEngine;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        // The layout and routing data survive a visit. A live tile owns every
        // Unity object needed for drawing and supporting wheels at this location.
        const float PlayerRadius = 132f;
        const int ReadBatch = 16;
        string baselinePath;
        bool driving, streaming;
        internal Vector2 initialCentre;
        readonly HashSet<Tile> resident = new();
        internal int ResidentCount => resident.Count;
        // Stamp visited cells instead of rebuilding a dictionary on every move.
        int planVersion;
        readonly List<Tile> wanted = new(), retire = new();
        readonly Collider[] overlaps = new Collider[48];
        // Reuse at most one batch. A detached reader retains only its own buffers.
        byte[][] roadBuffers;
        Task<System.ArraySegment<byte>[]> incoming;
        Tile[] batch;
        int nextUpload;
        Vector2 lastCentre, lastPlayer;
        float lastRange, nextPlan;
        static readonly Unity.Profiling.ProfilerMarker loadMarker = new("Driving.LoadRoadTile");

        // Only cook separate, immutable contact meshes in the background. The
        // visual surface can change independently while the car approaches.
        struct CookContact : IJob
        {
            public EntityId mesh;
            public MeshColliderCookingOptions options;
            public void Execute() => Physics.BakeMesh(mesh, false, options);
        }

        readonly List<(Tile tile, JobHandle job)> cooking = new();
        void FinishContacts(bool force)
        {
            for (int i = cooking.Count - 1; i >= 0; i--)
            {
                var (tile, job) = cooking[i];
                if (!force && !job.IsCompleted) continue;
                job.Complete();
                cooking.RemoveAt(i);
                tile.cooking = false;
                if (!tile.collider) continue;
                tile.collider.sharedMesh = tile.contact;
                tile.collider.enabled = driving;
            }
        }

        static Vector2 Centre(Tile tile) => tile.origin + Vector2.one * (Size * .5f);
        bool AtStart(Tile tile) => (Centre(tile) - initialCentre).sqrMagnitude <= PlayerRadius * PlayerRadius;

        void CreateSurface(Tile tile)
        {
            var go = new GameObject($"Покрытие {tile.origin.x} / {tile.origin.y}");
            go.transform.SetParent(owner, false);
            // Adding a MeshCollider after the filter can implicitly bind the
            // visible snow surface. Only the packed base should support wheels.
            tile.collider = go.AddComponent<MeshCollider>();
            tile.collider.enabled = false;
            tile.mesh = new Mesh { name = go.name };
            tile.filter = go.AddComponent<MeshFilter>();
            tile.filter.sharedMesh = tile.mesh;
            tile.renderer = go.AddComponent<MeshRenderer>();
            tile.renderer.sharedMaterial = material;
            tile.useDistant = false;
        }

        void ReleaseSurface(Tile tile)
        {
            distantTiles.Remove(tile);
            if (tile.bootTrail) trailTiles.Remove(tile);
            DropTrailDetail(tile);
            tile.collider.enabled = false;
            tile.collider.sharedMesh = null;
            tile.filter.sharedMesh = null;
            tile.renderer.enabled = false;
            Release(tile.renderer.gameObject);
            if (tile.mesh) Release(tile.mesh);
            if (tile.distant) Release(tile.distant);
            if (tile.contact) Release(tile.contact);
            if (tile.bootTrail) Release(tile.bootTrail);
            if (tile.roadPaint) Release(tile.roadPaint);
            tile.filter = null;
            tile.renderer = null;
            tile.collider = null;
            tile.mesh = tile.distant = tile.contact = null;
            if (tile.ruts) Release(tile.ruts);
            tile.ruts = tile.roadPaint = tile.bootTrail = null;
            tile.steps = null;
        }

        void TrackSurface(Tile tile)
        {
            resident.Add(tile);
            if (tile.distant) distantTiles.Add(tile);
            if (tile.bootTrail) trailTiles.Add(tile);
        }

        void ResetRequests()
        {
            FinishContacts(true);
            roadBuffers = null;
            incoming = null;
            batch = null;
            nextUpload = 0;
            wanted.Clear();
            retire.Clear();
            nextPlan = 0;
        }

        internal void StartStreetStreaming()
        {
            ResetRequests();
            resident.Clear();
            distantTiles.Clear();
            trailTiles.Clear();
            streaming = true;
            foreach (var tile in tiles)
            {
                if (!tile.renderer) continue;
                if (!driving && !AtStart(tile)) ReleaseSurface(tile);
                else TrackSurface(tile);
            }
        }

        internal void RestoreStreetDetail()
        {
            if (!streaming) return;
            streaming = false;
            ResetRequests();
            using var input = new BinaryReader(File.OpenRead(baselinePath));
            foreach (var tile in tiles)
                if (!tile.renderer) LoadSurface(tile, input);
            resident.Clear();
        }

        internal void SetEditing(bool editing)
        {
            if (baselinePath == null) return;
            if (editing) RestoreStreetDetail();
            else if (!streaming) StartStreetStreaming();
        }

        // All IO in the steady state runs on the worker. Only abrupt player
        // teleports and switching back to the full editor need synchronous reads.
        void LoadSurface(Tile tile, BinaryReader input, bool backgroundContact = false)
        {
            using var measure = loadMarker.Auto();
            try
            {
                if (input.BaseStream is FileStream) input.BaseStream.Position = tile.baselineOffset;
                long start = input.BaseStream.Position;
                ReadTile(input, tile);
                if (input.BaseStream.Position != start + tile.baselineLength) throw new InvalidDataException();
            }
            catch (System.Exception error)
            {
                Debug.LogWarning($"Rebuilding unreadable street tile: {error.Message}");
                if (tile.renderer) ReleaseSurface(tile);
                CreateSurface(tile);
                buffers[0].tile = tile;
                Flush(1);
                if (painted.TryGetValue(tile, out var paint)) ApplyRoadPaint(tile, paint);
            }
            if (driving && backgroundContact && tile.contact && tile.contact.vertexCount >= 256)
            {
                var job = new CookContact
                {
                    mesh = tile.contact.GetEntityId(),
                    options = tile.collider.cookingOptions
                };
                cooking.Add((tile, job.Schedule()));
                tile.cooking = true;
            }
            else if (driving)
            {
                tile.collider.sharedMesh = tile.contact ? tile.contact : tile.mesh;
                tile.collider.enabled = true;
            }
            if (traffic != null) UpdateTraffic(tile);
            TrackSurface(tile);
        }

        void Visit(Vector2 point, float radius, bool urgent = false)
        {
            float reach = radius + 16;
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            int x0 = Cell(point.x - reach), x1 = Cell(point.x + reach);
            int y0 = Cell(point.y - reach), y1 = Cell(point.y + reach);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var tile = tiles[y * TileCount + x];
                float dx = tile.origin.x + Size * .5f - point.x;
                float dz = tile.origin.y + Size * .5f - point.y;
                float distance = dx * dx + dz * dz;
                if (distance > reach * reach) continue;
                tile.keepVersion = planVersion;
                // ReleaseSurface clears this reference synchronously. Avoid a
                // native Unity object check per cell for every overlapping actor.
                if (tile.renderer is not null || distance > radius * radius) continue;
                float score = distance - (urgent ? 100000 : 0);
                if (tile.requestVersion != planVersion)
                {
                    tile.requestVersion = planVersion;
                    wanted.Add(tile);
                    tile.priority = score;
                }
                else tile.priority = Mathf.Min(tile.priority, score);
            }
        }

        static RectInt SupportCells(Vector3 p, int padding)
        {
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v + StreetPlan.Limit) / Size), 0, TileCount - 1);
            int x = Cell(p.x - padding), z = Cell(p.z - padding);
            return new RectInt(x, z, Cell(p.x + padding) - x + 1, Cell(p.z + padding) - z + 1);
        }

        internal bool Supported(Vector3 position, int padding)
        {
            if (!streaming) return true;
            var cells = SupportCells(position, padding);
            for (int z = cells.yMin; z < cells.yMax; z++)
            for (int x = cells.xMin; x < cells.xMax; x++)
            {
                var tile = tiles[z * TileCount + x];
                if (tile.cooking || !tile.collider) return false;
            }
            return true;
        }

        internal void EnsureSupport(Vector3 position, int padding)
        {
            if (!streaming || Supported(position, padding)) return;
            var cells = SupportCells(position, padding);
            using var input = new BinaryReader(File.OpenRead(baselinePath));
            for (int z = cells.yMin; z < cells.yMax; z++)
            for (int x = cells.xMin; x < cells.xMax; x++)
            {
                var tile = tiles[z * TileCount + x];
                if (tile.cooking) FinishContacts(true);
                if (!tile.renderer) LoadSurface(tile, input);
            }
        }

        // Protect loose crates and debris even when the camera is elsewhere.
        bool Occupied(Tile tile)
        {
            var c = Centre(tile);
            int count = Physics.OverlapBoxNonAlloc(new Vector3(c.x, 1, c.y), new Vector3(6, 6, 6),
                overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            bool occupied = count == overlaps.Length;
            for (int i = 0; i < count; i++)
            {
                var body = overlaps[i].attachedRigidbody;
                if (body && !body.isKinematic) occupied = true;
                overlaps[i] = null;
            }
            return occupied;
        }

        internal void StreamRoads(Vector3 eye, float range, Vector3 focus, List<Vector3> traffic,
            bool reserveForProps = false)
        {
#if UNITY_EDITOR
            using var measureStreamRoads = DriveMarkers.Measure(DrivePart.StreamRoads);
#elif UNITY_STANDALONE_WIN
            using var measureStreamRoads = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.StreamRoads);
#endif
            if (!streaming) return;
            // Count planning against the slice too. A deferred prop or parked
            // car gets a turn before ordinary background uploads. Never defer
            // critical support around the camera, traffic or pedestrians.
            double until = Time.realtimeSinceStartupAsDouble + .0015;
            FinishContacts(false);
            var centre = new Vector2(eye.x, eye.z);
            var player = new Vector2(focus.x, focus.z);
            if (Time.unscaledTime >= nextPlan || (lastCentre - centre).sqrMagnitude >= 16 ||
                (lastPlayer - player).sqrMagnitude >= 16 || Mathf.Abs(range - lastRange) >= 4)
            {
                // A cut to a remote camera has no approach frames. Cover just
                // the centre immediately and queue the surrounding ring as usual.
                if ((lastCentre - centre).sqrMagnitude > 60 * 60) EnsureSupport(eye, 10);
                nextPlan = Time.unscaledTime + .15f;
                lastPlayer = player;
                lastCentre = centre;
                lastRange = range;
                planVersion++;
                wanted.Clear();
                Visit(player, PlayerRadius);
                Visit(centre, range + 30);
                Visit(centre, 30, true);
                foreach (var car in traffic) Visit(new Vector2(car.x, car.z), 55, true);
                foreach (var walker in WalkingPlayer.ActiveWalkers)
                {
                    if (!walker || walker.gameObject.scene != owner.gameObject.scene) continue;
                    var p = walker.transform.position;
                    Visit(new Vector2(p.x, p.z), 16, true);
                }
                retire.Clear();
                foreach (var tile in resident)
                    if (tile.keepVersion != planVersion && !touched.Contains(tile)) retire.Add(tile);
                wanted.Sort((a,b) => b.priority.CompareTo(a.priority));
            }
            if (incoming != null && incoming.IsCompleted)
            {
                if (incoming.IsFaulted)
                {
                    Debug.LogWarning(incoming.Exception.Message);
                    incoming = null;
                    nextPlan = 0;
                }
                else
                {
                    var blocks = incoming.Result;
                    while (nextUpload < batch.Length)
                    {
                        var tile = batch[nextUpload];
                        if (tile.keepVersion != planVersion || tile.renderer)
                        {
                            nextUpload++;
                            continue;
                        }
                        bool urgent = tile.requestVersion == planVersion && tile.priority < 0;
                        if (reserveForProps && !urgent) break;
                        var bytes = blocks[nextUpload++];
                        using var reader = new BinaryReader(new MemoryStream(bytes.Array, bytes.Offset, bytes.Count, false, true));
                        LoadSurface(tile, reader, backgroundContact: !urgent);
                        if (reserveForProps || Time.realtimeSinceStartupAsDouble >= until) break;
                    }
                    if (nextUpload == batch.Length) incoming = null;
                }
            }
            if (cooking.Count != 0) JobHandle.ScheduleBatchedJobs();
            if (incoming == null && wanted.Count > 0) BeginRead();
            if (reserveForProps || Time.realtimeSinceStartupAsDouble >= until) return;
            for (int i = 0; i < 16 && retire.Count > 0; i++)
            {
                var tile = retire[^1];
                retire.RemoveAt(retire.Count - 1);
                if (!tile.cooking && !touched.Contains(tile) && !Occupied(tile))
                {
                    ReleaseSurface(tile);
                    resident.Remove(tile);
                }
                if (Time.realtimeSinceStartupAsDouble >= until) break;
            }
        }

        void BeginRead()
        {
            var next = new List<Tile>(ReadBatch);
            while (next.Count < ReadBatch && wanted.Count > 0)
            {
                var tile = wanted[^1];
                wanted.RemoveAt(wanted.Count - 1);
                if (!tile.renderer) next.Add(tile);
            }
            if (next.Count == 0) return;
            batch = next.ToArray();
            nextUpload = 0;
            string path = baselinePath;
            var reads = new (long offset, int length)[batch.Length];
            for (int i = 0; i < batch.Length; i++)
                reads[i] = (batch[i].baselineOffset, batch[i].baselineLength);
            var buffers = roadBuffers ??= new byte[ReadBatch][];
            incoming = Task.Run(() =>
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.Read | FileShare.Delete);
                var blocks = new System.ArraySegment<byte>[reads.Length];
                for (int i = 0; i < reads.Length; i++)
                {
                    input.Position = reads[i].offset;
                    blocks[i] = CityBake.ReadBlock(input, reads[i].length, buffers[i]);
                    if (blocks[i].Count <= 1024 * 1024) buffers[i] = blocks[i].Array;
                }
                return blocks;
            });
        }
    }
}
