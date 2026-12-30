using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class GarageDents : MonoBehaviour
    {
        internal const int Maximum = 30;
        readonly List<Panel> panels = new();
        int seed, count;

        // Reuse the topology for adjacent slider positions without preparing all
        // 30 impacts on every garage in the city. Keep the first three broad hits together.
        static int PreparedHits(int value) => (value + 2) / 3 * 3;

        internal bool Draw(GUIStyle label, GUIStyle button, out int next, out int pattern)
        {
            GUILayout.Label($"Мятость · {count} из {Maximum}", label);
            next = Mathf.RoundToInt(GUILayout.HorizontalSlider(count, 0, Maximum));
            pattern = seed;
            if (count > 0 && GUILayout.Button("Другие вмятины", button))
                pattern = System.Guid.NewGuid().GetHashCode();
            return next != count || pattern != seed;
        }

        bool fromDisk;

        internal static string BakePath(bool shell, int pattern, int value) =>
            CityBake.PathFor("dents1", $"{shell}|{pattern}|{Mathf.Clamp(value, 0, Maximum)}");

        // The layout stores only the recipe. A restored panel owns the finished
        // mesh, without the per-impact displacement lists used by the slider.
        internal bool ApplyInitial(int pattern, int value)
        {
            value = Mathf.Clamp(value, 0, Maximum);
            if (value == 0) { Apply(pattern, 0); return false; }
            if (seed == pattern && count == value) return fromDisk;
            Clear();
            count = 0;
            var path = BakePath(TryGetComponent<ShellGarage>(out _), pattern, value);
            if (CityBake.Read(path, reader =>
            {
                AddPanels();
                if (reader.ReadInt32() != panels.Count) throw new InvalidDataException();
                foreach (var panel in panels) panel.Read(reader);
            }))
            {
                fromDisk = true;
                seed = pattern;
                count = value;
                return true;
            }
            Clear();
            Apply(pattern, value);
            SaveInitial();
            return false;
        }

        internal void SaveInitial()
        {
            if (count == 0 || fromDisk) return;
            var path = BakePath(TryGetComponent<ShellGarage>(out _), seed, count);
            CityBake.Write(path, writer =>
            {
                writer.Write(panels.Count);
                foreach (var panel in panels) panel.Write(writer);
            });
        }

        void AddPanels()
        {
            if (TryGetComponent<ShellGarage>(out var garage)) panels.Add(new Panel(garage.steel));
            else foreach (var part in GetComponent<MetalGarage>().painted)
                panels.Add(new Panel(part));
        }

        internal void Apply(int pattern, int value)
        {
            value = Mathf.Clamp(value, 0, Maximum);
            if (seed == pattern && count == value) return;
            if (fromDisk || seed != pattern || value == 0) Clear();
            bool rebuild = panels.Count == 0 || PreparedHits(value) != PreparedHits(count);
            seed = pattern;
            count = value;
            if (count == 0) return;
            if (rebuild)
            {
                bool shell = TryGetComponent<ShellGarage>(out _);
                var hits = Generate(seed, shell, PreparedHits(count));
                if (panels.Count == 0) AddPanels();
                foreach (var panel in panels) panel.Build(hits, shell);
            }
            foreach (var panel in panels) panel.Update(count);
        }

        void OnDestroy() => Clear();

        void Clear()
        {
            fromDisk = false;
            foreach (var panel in panels) panel.Release();
            panels.Clear();
        }

        struct Hit
        {
            public Vector3 centre, inward;
            public float width, height, tilt, depth, bend;
            public bool broad;

            public bool Intersects(Bounds bounds)
            {
                var d = bounds.ClosestPoint(centre) - centre;
                float u = (inward.x == 0 ? d.x : d.z) / width;
                float v = Mathf.Max(0, Mathf.Abs(d.y) - Mathf.Abs(tilt)*width - Mathf.Abs(bend)*height) / height;
                float n = Vector3.Dot(d,inward);
                return u*u + v*v + 9*n*n < 1;
            }

            public float Offset(Vector3 delta)
            {
                float across = inward.x == 0 ? delta.x : delta.z;
                float u = across / width;
                float v = (delta.y + across*tilt) / height;
                // Curve the long axis so a buckled sheet doesn't read as a circular impact.
                v += bend*u*u;
                float normal = Vector3.Dot(delta, inward);
                float r = u*u + v*v + 9*normal*normal;
                if (r >= 1) return 0;
                if (broad)
                {
                    float falloff = (1-r)*(1-r);
                    return depth * falloff * (1 + bend*u - .26f*v*v);
                }
                // A compressed crease with a small raised lip where the sheet buckles.
                return depth * (1-r)*(1-r) * (1-2*r) * (1-.32f*Mathf.Abs(u+v));
            }
        }

        static Hit[] Generate(int seed, bool shell, int capacity)
        {
            var random = new System.Random(seed);
            float Range(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
            var hits = new Hit[capacity];
            int retries = 0;
            for (int i = 0; i < hits.Length; i++)
            {
                int face = i % 6;
                bool front = face == 2;
                bool wicket = !shell && front && i%12 != 2;
                bool broad = !wicket && (i < 3 || random.NextDouble() < .68);
                Hit hit = broad
                    ? new Hit { broad = true, width = Range(.73f,1.18f), height = Range(.36f,.61f),
                        tilt = Range(-.38f,.38f), bend = Range(-.55f,.55f), depth = Range(.036f,.065f) }
                    : new Hit { width = Range(.26f,.48f), height = Range(.16f,.32f),
                        tilt = Range(-.46f,.46f), depth = Range(.055f,.095f) };
                if (front || face == 5)
                {
                    hit.inward = front ? Vector3.back : Vector3.forward;
                    if (shell)
                    {
                        hit.width = Mathf.Min(hit.width,.84f);
                        hit.height = Mathf.Min(hit.height,.37f);
                        float room = 1.18f - hit.width;
                        hit.centre = new Vector3(Range(-room,room), Range(.43f,.74f), front ? 2.2f : -2.31f);
                    }
                    else if (front)
                    {
                        hit.width = broad ? .54f : .31f;
                        hit.centre = new Vector3(wicket ? -.77f : Range(hit.width+.04f,1.21f-hit.width),
                            Range(hit.height+.1f,1.95f-hit.height),2.51f);
                    }
                    else
                    {
                        float room = 1.55f-hit.width;
                        hit.centre = new Vector3(Range(-room,room),Range(hit.height+.1f,1.95f-hit.height),-2.55f);
                    }
                }
                else
                {
                    hit.inward = face % 2 == 0 ? Vector3.right : Vector3.left;
                    float z = shell ? Range(-2.27f+hit.width,1.97f-hit.width) : Range(-2.48f+hit.width,2.48f-hit.width);
                    if (shell && Mathf.Abs(z+.51f)<.32f) z += z < -.51f ? -.32f : .32f;
                    float y = Range(hit.height+.08f, (shell ? ShellGarage.RoofHeight(z) : 2.05f)-hit.height-.12f);
                    hit.centre = new Vector3(-hit.inward.x*(shell ? 1.24f : 1.62f), y, z);
                }
                // Keep neighbouring creases distinct even at full strength.
                bool overlaps = false;
                for (int j=0; j<i; j++)
                    if ((hits[j].centre-hit.centre).sqrMagnitude < (broad && hits[j].broad ? .48f : .1f))
                        overlaps = true;
                if (overlaps && retries++ < 24) { i--; continue; }
                retries = 0;
                hits[i] = hit;
            }
            return hits;
        }

        sealed class Panel
        {
            readonly MeshFilter filter;
            readonly Mesh source, mesh;
            Vector3[] original, vertices;
            List<(int index, Vector3 delta)>[] changes;

            public Panel(MeshRenderer part)
            {
                filter = part.GetComponent<MeshFilter>();
                source = filter.sharedMesh;
                mesh = new Mesh { name = source.name + " (dents)" };
            }

            public void Write(BinaryWriter writer) => CityBake.SaveMesh(writer, mesh);

            public void Read(BinaryReader reader)
            {
                CityBake.LoadMesh(reader, mesh);
                filter.sharedMesh = mesh;
            }

            public void Build(Hit[] hits, bool shell)
            {
                // All moving leaves share the closed body's FBX coordinates before pivot transforms.
                var t = filter.transform;
                var toBody = Matrix4x4.TRS(Vector3.zero, t.localRotation, t.localScale);
                var toMesh = toBody.inverse;
                var points = new List<Vector3>(source.vertices);
                for (int i=0; i<points.Count; i++) points[i] = toBody.MultiplyPoint3x4(points[i]);
                var uv = new List<Vector2>(source.uv);
                var indices = new List<int>();
                var midpoints = new Dictionary<(int,int),int>();

                changes = new List<(int, Vector3)>[hits.Length];
                var candidates = new int[hits.Length];
                for (int i=0; i<hits.Length; i++)
                {
                    changes[i] = new();
                    candidates[i] = i;
                }

                void Record(int vertex, int active)
                {
                    for (int k=0; k<active; k++)
                    {
                        int i = candidates[k];
                        var point = points[vertex];
                        float push = hits[i].Offset(point-hits[i].centre);
                        if (push != 0 && hits[i].broad)
                        {
                            // Ease the deformation out at the sill, roof and shell pivot.
                            bool side = hits[i].inward.x != 0;
                            float top = shell ? (side ? ShellGarage.RoofHeight(point.z) : 1.04f) : 2.04f;
                            push *= Mathf.SmoothStep(0,1,Mathf.Min(point.y,top-point.y)/.26f);
                            if (shell && side)
                                push *= Mathf.SmoothStep(0,1,(Mathf.Abs(point.z+.51f)-.09f)/.22f);
                        }
                        if (push != 0) changes[i].Add((vertex,toMesh.MultiplyVector(hits[i].inward*push)));
                    }
                }
                for (int i=0; i<points.Count; i++) Record(i,hits.Length);

                // Refine long edges near possible impacts once. A shared edge always gets the
                // same midpoint, even when the neighbouring triangles are split in a different order.
                void Split(int a, int b, int c, int active)
                {
                    Vector3 x = points[a], y = points[b], z = points[c];
                    float ab = (x-y).sqrMagnitude, bc = (y-z).sqrMagnitude, ca = (z-x).sqrMagnitude;
                    // Broad dents curve gently. Keep the fine spacing for narrow creases.
                    float longestSquared = Mathf.Max(ab,Mathf.Max(bc,ca));
                    const float fine = .072f, coarse = .135f;
                    if (longestSquared > fine*fine)
                    {
                        var bounds = new Bounds(x,Vector3.zero);
                        bounds.Encapsulate(y);
                        bounds.Encapsulate(z);
                        // Partition only this branch's prefix. Both children retain the parent's set.
                        bool refine = false;
                        for (int k=active-1; k>=0; k--)
                        {
                            var hit = hits[candidates[k]];
                            if (hit.Intersects(bounds))
                            {
                                refine |= !hit.broad || longestSquared > coarse*coarse;
                                continue;
                            }
                            active--;
                            (candidates[k], candidates[active]) = (candidates[active], candidates[k]);
                        }
                        if (refine)
                        {
                            if (bc > ab && bc >= ca) (a,b,c) = (b,c,a);
                            else if (ca > ab) (a,b,c) = (c,a,b);
                            var key = a < b ? (a,b) : (b,a);
                            if (!midpoints.TryGetValue(key,out int m))
                            {
                                m = points.Count;
                                midpoints.Add(key,m);
                                points.Add((points[a]+points[b])*.5f);
                                Record(m,active);
                                uv.Add((uv[a]+uv[b])*.5f);
                            }
                            Split(a,m,c,active);
                            Split(m,b,c,active);
                            return;
                        }
                    }
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(c);
                }

                var triangles = source.triangles;
                for (int i=0; i<triangles.Length; i+=3)
                    Split(triangles[i],triangles[i+1],triangles[i+2],hits.Length);

                original = new Vector3[points.Count];
                vertices = new Vector3[points.Count];
                for (int j=0; j<points.Count; j++) original[j] = toMesh.MultiplyPoint3x4(points[j]);
                mesh.Clear();
                mesh.indexFormat = points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.vertices = original;
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(indices,0);
                filter.sharedMesh = mesh;
            }

            public void Update(int count)
            {
                original.CopyTo(vertices,0);
                for (int i=0; i<count; i++)
                    foreach (var change in changes[i]) vertices[change.index] += change.delta;
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }

            public void Release()
            {
                if (filter && filter.sharedMesh == mesh) filter.sharedMesh = source;
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }
    }
}
