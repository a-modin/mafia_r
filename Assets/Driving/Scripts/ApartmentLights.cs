using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed class ApartmentLights
    {
        internal sealed class Room
        {
            internal MeshRenderer backing, curtain;
            internal Material on, off, litCloth, darkCloth;
            internal bool lit;
            internal int paneIndices, clothIndices;

            internal void Set(bool value)
            {
                lit = value;
                if (!backing) return;
                backing.sharedMaterial = value ? on : off;
                if (curtain) curtain.sharedMaterial = value ? litCloth : darkCloth;
            }
        }

        readonly List<Room> rooms = new();
        internal IReadOnlyList<Room> Rooms => rooms;
        readonly Dictionary<string, Action<MeshRenderer>> bindings = new();
        readonly System.Random random;
        readonly int seed;
        int target, count, last = -1;
        float delay;

        internal static string RoomGroup(int index) => $"Комната {index + 1}";
        internal const string CurtainSuffix = " · шторы";
        internal const string InteriorGroup = "Окна квартир и шторы";
        internal readonly bool grouped;
        MeshRenderer interior;
        Mesh mesh;
        int[] indices;

        internal ApartmentLights(int seed, bool grouped = false)
        {
            this.seed = seed;
            this.grouped = grouped;
            random = new System.Random(seed ^ 0x7552);
        }

        internal Room Add(Material on, Material off, out string group)
        {
            var room = new Room { on = on, off = off };
            group = RoomGroup(rooms.Count);
            rooms.Add(room);
            if (grouped) return room;
            bindings.Add(group, r => room.backing = r);
            bindings.Add(group + CurtainSuffix, r => room.curtain = r);
            return room;
        }

        internal void Bind(string group, MeshRenderer renderer)
        {
            if (group == InteriorGroup)
            {
                interior = renderer;
                mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                indices = mesh.triangles;
                return;
            }
            if (group != null && bindings.TryGetValue(group, out var bind))
            {
                bind(renderer);
                bindings.Remove(group);
            }
        }

        internal void SetTarget(float fraction)
        {
            var selected = KhrushchevkaWorkshopModel.Pick(rooms.Count, fraction, seed ^ 0x52A1);
            for (int i = 0; i < rooms.Count; i++) rooms[i].Set(selected[i]);
            UpdateInterior();
            count = target = Mathf.RoundToInt(Mathf.Clamp01(fraction) * rooms.Count);
            last = -1;
            Schedule();
        }

        // City interiors share one baked vertex buffer. Repartition only its
        // indices when the user changes the percentage of illuminated windows.
        void UpdateInterior()
        {
            if (!interior) return;
            var materials = new List<Material>();
            var faces = new List<List<int>>();
            int offset = 0;
            foreach (var room in rooms)
            {
                AddFaces(room.lit ? room.on : room.off, room.paneIndices);
                AddFaces(room.lit ? room.litCloth : room.darkCloth, room.clothIndices);
            }
            mesh.subMeshCount = faces.Count;
            for (int i = 0; i < faces.Count; i++) mesh.SetTriangles(faces[i], i, false);
            interior.SetSharedMaterials(materials);

            void AddFaces(Material material, int length)
            {
                if (length == 0) return;
                int slot = materials.IndexOf(material);
                if (slot < 0)
                {
                    slot = materials.Count;
                    materials.Add(material);
                    faces.Add(new List<int>());
                }
                int end = offset + length;
                while (offset < end) faces[slot].Add(indices[offset++]);
            }
        }

        // Use the original pane ranges, even after SetTarget has regrouped the
        // triangles by material. This also works for houses loaded from a bake.
        internal MeshFilter CreateGarlands()
        {
            var selected = KhrushchevkaWorkshopModel.Pick(rooms.Count, .2f, seed ^ 0x4129);
            var rng = new System.Random(seed ^ 0x7193);
            var panes = mesh.vertices;
            var rhythm = new System.Random(seed ^ 0x54B3);
            var blink = new List<Vector2>();
            var points = new List<Vector3>();
            var offsets = new List<Vector3>();
            var colors = new List<Color>();
            var faces = new List<int>();
            Color[] palette = { new(1f, .56f, .19f), new(.38f, .66f, 1f),
                new(1f, .1f, .055f), new(.08f, .88f, .36f) };
            int start = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                int first = start, end = first + rooms[i].paneIndices;
                start = end + rooms[i].clothIndices;
                if (!selected[i] || first == end) continue;
                var pane = new Bounds(panes[indices[first]], Vector3.zero);
                for (int k = first + 1; k < end; k++) pane.Encapsulate(panes[indices[k]]);
                // Between the pleated curtains and the glass, in interior-local space.
                bool endWall = pane.size.x < pane.size.z;
                var normal = endWall ? Vector3.right : Vector3.forward;
                var span = endWall ? Vector3.back * pane.size.z : Vector3.right * pane.size.x;
                float side = Mathf.Sign(Vector3.Dot(pane.center + interior.transform.localPosition, normal));
                var top = pane.center + normal * (side * .065f) + Vector3.up * (pane.extents.y - .1f);
                int style = rng.Next(3), tone = rng.Next(4);
                float sag = .12f + .16f * (float)rng.NextDouble();
                float radius = .084f + .023f * (float)rng.NextDouble();
                bool curtain = rhythm.Next(4) != 0;
                int columns = curtain ? rhythm.Next(6, 9) : 10;
                int rows = curtain ? 6 : 1;
                float interval = .85f + .3f * (float)rhythm.NextDouble();
                float phase = (float)rhythm.NextDouble();
                bool wholeStrands = rhythm.Next(3) == 0 && columns % 2 == 0;
                if (curtain) radius *= .85f;
                for (int column = 0; column < columns; column++)
                {
                    float t = (column + .5f) / columns;
                    float drop = curtain ? .055f * (float)rhythm.NextDouble()
                        : style == 2 ? sag * (.25f + .75f * (float)rng.NextDouble())
                        : sag * Mathf.Abs(Mathf.Sin((style + 1) * Mathf.PI * t));
                    float length = pane.size.y - .2f - .09f * (float)rhythm.NextDouble();
                    for (int row = 0; row < rows; row++)
                    {
                        float depth = curtain ? Mathf.Lerp(drop, length, row / (float)(rows - 1)) : drop;
                        var point = top + span * (t - .5f) - Vector3.up * depth;
                        var color = palette[tone < 2 ? tone : (tone + column + 2 * row) % 4];
                        // Even row counts keep both circuits equal, including odd-width curtains.
                        int circuit = (column + (wholeStrands ? 0 : row)) % 2;
                        AddBulb(point, color, radius, new Vector2(interval, phase + circuit));
                    }
                }
            }

            void AddBulb(Vector3 point, Color color, float radius, Vector2 timing)
            {
                int n = points.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    points.Add(point);
                    colors.Add(color);
                    blink.Add(timing);
                    offsets.Add(new Vector3(corner % 2 * 2 - 1, corner / 2 * 2 - 1, radius));
                }
                faces.Add(n); faces.Add(n + 1); faces.Add(n + 2);
                faces.Add(n + 2); faces.Add(n + 1); faces.Add(n + 3);
            }
            var lights = new Mesh { name = "Гирлянды в окнах" };
            lights.SetVertices(points);
            lights.SetColors(colors);
            lights.SetUVs(0, offsets);
            lights.SetUVs(1, blink);
            lights.SetTriangles(faces, 0);
            lights.bounds = mesh.bounds;
            var child = new GameObject(lights.name);
            child.transform.SetParent(interior.transform, false);
            var filter = child.AddComponent<MeshFilter>();
            filter.sharedMesh = lights;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("WindowGarland");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return filter;
        }

        void Schedule() => delay = 12f + 18f * (float)random.NextDouble();

        internal void Tick(float elapsed, float night)
        {
            if (night < .35f || target == 0 || target == rooms.Count) return;
            delay -= elapsed;
            if (delay > 0) return;
            Schedule();
            bool turnOn = count < target || (count == target && random.Next(2) == 0);
            int chosen = -1, candidates = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (i == last || rooms[i].lit == turnOn) continue;
                if (random.Next(++candidates) == 0) chosen = i;
            }
            if (chosen < 0) chosen = last;
            rooms[chosen].Set(turnOn);
            UpdateInterior();
            count += turnOn ? 1 : -1;
            last = chosen;
        }
    }
}
