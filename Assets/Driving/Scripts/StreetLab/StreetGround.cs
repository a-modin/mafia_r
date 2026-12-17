using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Driving.Streets
{
    internal sealed class StreetGround
    {
        const int Size = StreetMesh.Size, Resolution = 2048;
        const float Scale = Resolution / (2f * StreetPlan.Limit);
        readonly Material material;
        readonly Texture2D marks;
        Texture2D traffic;
        readonly KerbGrass grass;
        readonly Vector2?[] previous = new Vector2?[4];
        readonly List<Tile> tiles = new();
        // Reuse a small batch of vertex buffers. Mesh uploads stay on Unity's main thread.
        const int BatchSize = 8;
        readonly Buffer[] buffers = new Buffer[BatchSize];

        sealed class Buffer
        {
            internal readonly StreetMesh mesh = new();
            internal Tile tile;
            internal StreetSurface part;
            internal bool detailed;
        }

        Cover? lastCover;

        sealed class Tile
        {
            public Vector2 origin;
            public Mesh mesh;
            public MeshCollider collider;
            public string key;
            public readonly List<Vector4> tufts = new();
        }

        public StreetGround(Transform parent, Shader shader, Texture2D asphalt, Texture2D footway, Texture2D kerbConcrete)
        {
            for (int i = 0; i < BatchSize; i++) buffers[i] = new Buffer();
            material = new Material(shader);
            material.SetTexture("_Asphalt", asphalt);
            material.SetTexture("_Footway", footway);
            material.SetTexture("_KerbConcrete", kerbConcrete);
            grass = new KerbGrass(parent, material);
            marks = new Texture2D(Resolution, Resolution, TextureFormat.R8, false, true)
                { wrapMode = TextureWrapMode.Clamp };
            material.SetTexture("_Tracks", marks);
            material.SetFloat("_Span", StreetPlan.Limit * 2);
            for (int z = -StreetPlan.Limit; z < StreetPlan.Limit; z += Size)
            for (int x = -StreetPlan.Limit; x < StreetPlan.Limit; x += Size)
            {
                var go = new GameObject($"Покрытие {x} / {z}");
                go.transform.SetParent(parent, false);
                var mesh = new Mesh { name = go.name };
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                var collider = go.AddComponent<MeshCollider>();
                collider.enabled = false;
                tiles.Add(new Tile { origin = new Vector2(x,z), mesh = mesh, collider = collider });
            }
        }

        public void Dispose()
        {
            foreach (var tile in tiles) Release(tile.mesh);
            Release(grass.mesh);
            Release(material);
            Release(marks);
            if (traffic) Release(traffic);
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
                buffer.mesh.Build(buffer.part, buffer.tile.origin, buffer.detailed);
            });
            for (int i = 0; i < count; i++)
            {
                var buffer = buffers[i];
                buffer.tile.collider.sharedMesh = null;
                buffer.mesh.Upload(buffer.tile.mesh);
                buffer.tile.tufts.Clear();
                buffer.tile.tufts.AddRange(buffer.mesh.tufts);
            }
        }

        public void Build(StreetPlan plan)
        {
            var surface = new StreetSurface(plan);
            bool changed = lastCover != plan.cover;
            lastCover = plan.cover;
            int count = 0;
            foreach (var tile in tiles)
            {
                var part = surface.Tile(tile.origin + Vector2.one * (Size * .5f), Size * .708f, out var key, out bool detailed);
                if (tile.key == key) continue;
                changed = true;
                tile.key = key;
                var buffer = buffers[count++];
                buffer.tile = tile;
                buffer.part = part;
                buffer.detailed = detailed;
                if (count < BatchSize) continue;
                Flush(count);
                count = 0;
            }
            if (count > 0) Flush(count);
            if (!changed) return;
            grass.Clear();
            if (plan.cover == Cover.Dry)
                foreach (var tile in tiles)
                foreach (var root in tile.tufts) grass.Add(root);
            grass.Upload();
            if (plan.cover == Cover.Packed)
            {
                if (!traffic) traffic = new Texture2D(Resolution, Resolution, TextureFormat.R8, true, true)
                    { wrapMode = TextureWrapMode.Clamp };
                StreetTraffic.Draw(traffic, plan);
                material.SetTexture("_Traffic", traffic);
            }
            else material.SetTexture("_Traffic", Texture2D.blackTexture);
            ClearTracks();
        }

        public void Drive(bool enabled)
        {
            foreach (var tile in tiles)
            {
                tile.collider.enabled = enabled;
                if (enabled && !tile.collider.sharedMesh)
                {
                    tile.mesh.RecalculateBounds();
                    Physics.BakeMesh(tile.mesh.GetEntityId(), false);
                    tile.collider.sharedMesh = tile.mesh;
                }
            }
            System.Array.Clear(previous, 0, previous.Length);
        }

        public void ClearTracks()
        {
            marks.SetPixelData(new byte[Resolution * Resolution], 0);
            marks.Apply(false);
            System.Array.Clear(previous, 0, previous.Length);
        }

        public void Stamp(WheelCollider[] wheels)
        {
            if (lastCover == Cover.Dry) return;
            var pixels = marks.GetRawTextureData<byte>();
            bool dirty = false;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!wheels[i].GetGroundHit(out var hit)) { previous[i] = null; continue; }
                var end = new Vector2(hit.point.x, hit.point.z) * Scale + Vector2.one * (Resolution * .5f - .5f);
                var start = previous[i] ?? end;
                float length = (end - start).magnitude;
                if (previous[i].HasValue && length < .6f) continue;
                previous[i] = end;
                int count = length > Scale * 5 ? 1 : Mathf.Max(1, Mathf.CeilToInt(length));
                for (int j = 1; j <= count; j++)
                {
                    var p = Vector2.Lerp(start, end, (float)j / count);
                    for (int y = (int)p.y - 2; y <= (int)p.y + 3; y++)
                    for (int x = (int)p.x - 2; x <= (int)p.x + 3; x++)
                    {
                        if ((uint)x >= Resolution || (uint)y >= Resolution) continue;
                        int index = x + y * Resolution;
                        float mask = Mathf.Clamp01(2.4f - Vector2.Distance(p, new Vector2(x,y)));
                        pixels[index] = (byte)Mathf.Max(pixels[index], mask * 255);
                    }
                }
                dirty = true;
            }
            if (dirty) marks.Apply(false);
        }
    }
}
