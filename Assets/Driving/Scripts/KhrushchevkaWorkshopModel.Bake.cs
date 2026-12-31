using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Driving
{
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        [Serializable]
        sealed class VentLayout { public WindowVents.Leaf[] leaves; }
        sealed class Piece
        {
            public string group;
            public Material material;
            public Vector3 center;
            public Mesh mesh;
            public bool caster;
        }

        string bakePath, bakedName;
        List<Piece> pieces;
        bool hasShadow;

        internal static string BakePath(KhrushchevkaWorkshop.ModelSettings recipe)
        {
            if (recipe.schoolBays > 0)
                return CityBake.PathFor("school7", $"{recipe.schoolBays}|{KhrushchevkaWorkshop.ResolveSchoolFloors(recipe.schoolFloors)}|{recipe.seed}");
            // Light levels, address, snow and weather are applied by the instance.
            return CityBake.PathFor(recipe.gazoprovod ? "house5" : "house4", $"{recipe.gazoprovod}|{recipe.panelFacade}|{recipe.flatRoof}|" +
                $"{recipe.tripleLandingWindows}|{recipe.seed}|{recipe.entrances}|{recipe.glazing:R}|{recipe.grilles:R}");
        }

        // A building mesh is shared across addresses. Its entrance furniture
        // depends on the house number and must never be baked into that mesh.
        struct BenchPlacement
        {
            public int damage, seed;
            public float yaw, rust;
            public Vector3 offset;
        }

        static string BenchesPath(int seed, int sections) =>
            CityBake.PathFor("entrances1", $"{seed}|{sections}");

        static BenchPlacement[] Benches(int seed, int sections, bool persist)
        {
            var result = new BenchPlacement[sections];
            string path = persist ? BenchesPath(seed, sections) : null;
            if (persist && CityBake.Read(path, reader =>
            {
                for (int i = 0; i < sections; i++)
                    result[i] = new BenchPlacement { damage = reader.ReadInt32(), seed = reader.ReadInt32(),
                        yaw = reader.ReadSingle(), rust = reader.ReadSingle(), offset = CityBake.Vector(reader) };
            })) return result;

            var skipped = Pick(sections, .25f, seed ^ 0x7F32A);
            var order = BenchDamageOrder(seed);
            int next = 0;
            for (int i = 0; i < sections; i++)
            {
                if (skipped[i]) { result[i].damage = -1; continue; }
                var placement = new System.Random(seed ^ (i * 0x72E5 + 0x5A93));
                float angle = (float)placement.NextDouble() * 2f * Mathf.PI;
                float radius = .5f * Mathf.Sqrt((float)placement.NextDouble());
                var random = new System.Random(seed ^ (i * 0x53A9 + 0x371B));
                result[i] = new BenchPlacement
                {
                    offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius,
                    yaw = Mathf.Lerp(-100f, -80f, (float)placement.NextDouble()),
                    damage = order[next++], seed = random.Next(100000),
                    rust = Mathf.Lerp(-.07f, .07f, (float)random.NextDouble())
                };
            }
            if (persist) CityBake.Write(path, writer =>
            {
                foreach (var b in result)
                {
                    writer.Write(b.damage); writer.Write(b.seed); writer.Write(b.yaw);
                    writer.Write(b.rust); CityBake.Vector(writer, b.offset);
                }
            });
            return result;
        }

        internal static void PrimeBenches(KhrushchevkaWorkshop.ModelSettings house, int number,
            GameObject prefab, float snow)
        {
            if (house.schoolBays > 0) return;
            int seed = house.seed ^ (number * 0x4C8AB);
            int sections = house.gazoprovod ? KhrushchevkaWorkshop.NineEntrances : Mathf.Clamp(house.entrances, 3, 8);
            if (!prefab || File.Exists(BenchesPath(seed, sections))) return;
            var scratch = UnityEngine.Object.Instantiate(prefab);
            try
            {
                BenchDetail.SetMinimum(scratch);
                var bench = scratch.GetComponent<BenchMetalWear>();
                foreach (var b in Benches(seed, sections, true))
                {
                    if (b.damage < 0) continue;
                    bench.variantSeed = b.seed;
                    bench.ApplyInitialBoards(b.damage / 4, b.damage % 4);
                    bench.SetSnowDepth(snow * BenchSnow.MaxDepth);
                }
            }
            finally
            {
                scratch.SetActive(false);
                UnityEngine.Object.Destroy(scratch);
            }
        }

        List<Material> Palette()
        {
            var slots = new List<Material>(materials.PreviewInstances())
            {
                materials.plinth, materials.concrete, materials.recess, materials.zinc, materials.iron,
                materials.ivory, materials.timber, materials.window, materials.plinthCap, materials.plinthFoot,
                materials.stepConcrete, materials.canopyConcrete, materials.canopyMetal, materials.entranceDoor
            };
            return slots;
        }

        void PreparePieces(string name)
        {
            if (lighting != null && lighting.grouped && lighting.Rooms.Count > 0) PackInteriors();
            pieces = new(parts.Count);
            hasShadow = shadow != null;
            // Snow drift uses local vertex height. Preserve the unsplit origins
            // while letting each mesh calculate its own tight culling bounds.
            Vector3? snowCenter = SplitNine ? SharedCenter(materials.snow) : null;
            Vector3? jointCenter = SplitNine ? SharedCenter(materials.joint) : null;
            foreach (var pair in parts)
            {
                var shared = pair.Key.material == materials.snow ? snowCenter :
                    pair.Key.material == materials.joint ? jointCenter : null;
                var mesh = pair.Value.ToMesh(pair.Key.group ?? pair.Key.material.name, out var center, shared);
                pieces.Add(new Piece { group = pair.Key.group, material = pair.Key.material, mesh = mesh,
                    center = center, caster = pair.Value == shadow });
            }
            if (bakePath == null) return;
            bakedName = name;
            CityBake.Write(bakePath, WriteHouse);
        }

        Vector3 SharedCenter(Material material)
        {
            Bounds? bounds = null;
            foreach (var pair in parts)
            {
                if (pair.Key.material != material) continue;
                var piece = pair.Value.LocalBounds();
                if (bounds is Bounds combined)
                {
                    combined.Encapsulate(piece);
                    bounds = combined;
                }
                else bounds = piece;
            }
            return bounds.Value.center;
        }

        // Preserve room order so a change of lighting never rebuilds the house.
        void PackInteriors()
        {
            var combined = Part(materials.window, ApartmentLights.InteriorGroup);
            for (int i = 0; i < lighting.Rooms.Count; i++)
            {
                var room = lighting.Rooms[i];
                string group = ApartmentLights.RoomGroup(i);
                room.paneIndices = Append(group, room.on, room.off);
                room.clothIndices = Append(group + ApartmentLights.CurtainSuffix, room.litCloth, room.darkCloth);
            }

            int Append(string group, Material on, Material off)
            {
                if (!parts.Remove((group, on), out var source) && !parts.Remove((group, off), out source))
                    throw new InvalidDataException(group);
                return combined.AppendInterior(source);
            }
        }

        void WriteHouse(BinaryWriter w)
        {
            var palette = Palette();
            int Slot(Material m)
            {
                if (!m) return -1;
                int index = palette.IndexOf(m);
                if (index < 0) throw new InvalidDataException(m.name);
                return index;
            }
            w.Write(bakedName);
            w.Write(JsonUtility.ToJson(new VentLayout { leaves = vents.ToArray() }));
            w.Write(lighting.Rooms.Count);
            foreach (var room in lighting.Rooms)
            {
                w.Write(Slot(room.on)); w.Write(Slot(room.off));
                w.Write(Slot(room.litCloth)); w.Write(Slot(room.darkCloth));
                w.Write(room.paneIndices); w.Write(room.clothIndices);
            }
            w.Write(pieces.Count);
            foreach (var part in pieces)
            {
                w.Write(part.group ?? "");
                w.Write(Slot(part.material));
                w.Write(part.caster);
                CityBake.Vector(w, part.center);
                CityBake.SaveMesh(w, part.mesh);
            }
        }

        void ReadHouse(BinaryReader r)
        {
            foreach (var _ in ReadSteps(r)) { }
        }

        internal GameObject Prepared { get; private set; }

        // Benches contain imported shared assets. Only the meshes created by this
        // builder belong to the instance, including while its root is inactive.
        internal Mesh[] OwnedMeshes()
        {
            var result = new Mesh[pieces.Count];
            for (int i = 0; i < result.Length; i++) result[i] = pieces[i].mesh;
            return result;
        }

        // The city assembles one house at a time. Return the read buffer after
        // all mesh uploads, never while a suspended iterator still uses it.
        const int HouseBufferBytes = 32 * 1024 * 1024;
        static byte[] spareHouse;

        // Grow once behind the loading screen, instead of asking the managed
        // heap for another 20-30 MiB whenever a larger block comes into view.
        internal static void PrepareHouseBuffer()
        {
            var current = System.Threading.Volatile.Read(ref spareHouse);
            if (current == null || current.Length < HouseBufferBytes)
                System.Threading.Interlocked.CompareExchange(ref spareHouse, new byte[HouseBufferBytes], current);
        }

        static ArraySegment<byte> ReadHouseBytes(string path)
        {
            using var input = File.OpenRead(path);
            int size = checked((int)input.Length);
            var buffer = System.Threading.Interlocked.Exchange(ref spareHouse, null);
            return CityBake.ReadBlock(input, size, buffer);
        }

        // Only disk IO runs on a worker. Yield between mesh uploads, renderers and
        // entrances so the city scheduler can stop when this frame's time is spent.
        internal IEnumerable<int> PrepareAsync()
        {
            string path = BakePath(settings.CaptureSettings());
            if (!File.Exists(path)) yield break;
            var bytes = System.Threading.Tasks.Task.Run(() => ReadHouseBytes(path));
            while (!bytes.IsCompleted) yield return -1;
            if (bytes.IsFaulted) { Debug.LogWarning(bytes.Exception.Message); yield break; }
            var data = bytes.Result;
            try
            {
                using var input = new BinaryReader(new MemoryStream(data.Array, data.Offset, data.Count, false, true));
                if (input.BaseStream.Length < 8 || input.ReadInt64() != input.BaseStream.Length) yield break;
                using var steps = ReadSteps(input).GetEnumerator();
                while (true)
                {
                    bool more;
                    try { more = steps.MoveNext(); }
                    catch (Exception e)
                    {
                        Debug.LogWarning(e.Message);
                        DiscardIncompleteBake();
                        yield break;
                    }
                    if (!more) break;
                    yield return 0;
                }
            }
            finally
            {
                if (data.Array.Length <= HouseBufferBytes)
                    System.Threading.Interlocked.Exchange(ref spareHouse, data.Array);
            }
            var root = new GameObject(bakedName);
            root.SetActive(false);
            foreach (var step in AssembleSteps(root)) yield return step;
            Prepared = settings.gazoprovod ? AddNineColliders(root) : root;
        }

        IEnumerable<int> ReadSteps(BinaryReader r)
        {
            var palette = Palette();
            Material Slot()
            {
                int index = r.ReadInt32();
                return index == -1 ? null : palette[index];
            }
            bakedName = r.ReadString();
            var layout = JsonUtility.FromJson<VentLayout>(r.ReadString());
            int count = CityBake.Count(r, 1024);
            var rooms = new ApartmentLights.Room[count];
            for (int i = 0; i < count; i++)
                rooms[i] = new ApartmentLights.Room { on = Slot(), off = Slot(), litCloth = Slot(), darkCloth = Slot(),
                    paneIndices = CityBake.Count(r, 100000), clothIndices = CityBake.Count(r, 100000) };
            int length = CityBake.Count(r, 4096);
            pieces = new(length);
            for (int i = 0; i < length; i++)
            {
                var name = r.ReadString();
                var part = new Piece { group = name.Length == 0 ? null : name, material = Slot(), caster = r.ReadBoolean(),
                    center = CityBake.Vector(r) };
                hasShadow |= part.caster;
                part.mesh = new Mesh { name = part.group ?? part.material.name };
                pieces.Add(part);
                CityBake.LoadMesh(r, part.mesh);
                yield return 0;
            }
            // Reject incomplete ranges before binding any rooms. The caller
            // can then rebuild from the recipe without retaining a partial bake.
            if (rooms.Length > 0)
            {
                var interior = pieces.Find(p => p.group == ApartmentLights.InteriorGroup);
                int total = 0;
                foreach (var room in rooms)
                {
                    if (room.paneIndices % 3 != 0 || room.clothIndices % 3 != 0) throw new InvalidDataException();
                    total += room.paneIndices + room.clothIndices;
                }
                if (interior == null || total != interior.mesh.GetIndexCount(0)) throw new InvalidDataException();
            }
            vents.AddRange(layout.leaves);
            foreach (var stored in rooms)
            {
                var room = lighting.Add(stored.on, stored.off, out _);
                room.litCloth = stored.litCloth;
                room.darkCloth = stored.darkCloth;
                room.paneIndices = stored.paneIndices;
                room.clothIndices = stored.clothIndices;
            }
        }

        void DiscardIncompleteBake()
        {
            if (pieces == null) return;
            foreach (var part in pieces) UnityEngine.Object.Destroy(part.mesh);
            pieces = null;
            hasShadow = false;
        }
    }
}
