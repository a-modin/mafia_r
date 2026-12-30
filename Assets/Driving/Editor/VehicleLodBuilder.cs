using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Driving
{
    public static class VehicleLodBuilder
    {
        const string Path = "Assets/Driving/Resources/VehicleLodCatalog.asset";

        [MenuItem("Driving/Rebuild vehicle LOD")]
        public static void Build()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<VehicleLodCatalog>(Path);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<VehicleLodCatalog>();
                AssetDatabase.CreateAsset(catalog, Path);
            }
            var entries = new List<VehicleLodCatalog.Entry>();
            var underHood = new List<Mesh>();
            var seen = new HashSet<Mesh>();
            foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Driving/Models" }))
            {
                var car = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(id));
                if (!car || !car.GetComponent<VehicleController>()) continue;
                bool bus = car.TryGetComponent<ArticulatedBus>(out _);
                foreach (var filter in car.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    if (!mesh || !filter.GetComponent<MeshRenderer>() || !seen.Add(mesh)) continue;
                    string path = AssetDatabase.GetAssetPath(mesh);
                    if (path.EndsWith("/W140 Engine.fbx") || path.EndsWith("/VAZ2107 Engine.asset") ||
                        path.EndsWith("/W140 Engine Bay.fbx") || filter.name == "BayAccessories" ||
                        path == "Assets/Driving/Models/UAZ31512/Meshes/EngineBay.asset")
                    {
                        underHood.Add(mesh);
                        continue;
                    }
                    bool snow = filter.name.StartsWith("Снег") || filter.name.Contains("snow");
                    // Keep the articulated bus glazing, lights and running gear independent.
                    // The entrance steps and chassis include the passenger deck.
                    if (bus && !snow && filter.name is not ("Body" or "Interior" or "Chassis" or "Hatch")
                        && !filter.name.StartsWith("Door ") && !filter.name.StartsWith("Entry ")) continue;
                    bool panel = filter.name is "Body" or "Hood" or "Trunk" || filter.name.StartsWith("Door_");
                    if (!mesh.isReadable || mesh.vertexCount > ushort.MaxValue ||
                        mesh.triangles.Length < (snow || panel ? 600 : 1050)) continue;
                    var map = Collapse(mesh, snow, panel || (bus && !snow));
                    if (map == null) continue;
                    var bytes = new byte[map.Length * 2];
                    System.Buffer.BlockCopy(map, 0, bytes, 0, bytes.Length);
                    entries.Add(new VehicleLodCatalog.Entry { source = mesh, targets = bytes });
                }
            }
            catalog.entries = entries;
            catalog.underHood = underHood;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"Prepared {entries.Count} vehicle meshes");
        }

        // Collapse connected edges only. Coincident vertices move together across UV
        // and material seams, but keep their individual texture coordinates and normals.
        static ushort[] Collapse(Mesh mesh, bool snow, bool panel)
        {
            var p = mesh.vertices;
            var faces = mesh.triangles;
            var weld = new Dictionary<Vector3,int>();
            var root = new int[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                if (!weld.TryGetValue(p[i], out root[i])) weld[p[i]] = root[i] = i;
            }
            var planes = new List<Vector3>[p.Length];
            var edges = new Dictionary<(int,int),int>();
            void Edge(int a, int b)
            {
                var key = a < b ? (a,b) : (b,a);
                edges.TryGetValue(key, out int count);
                edges[key] = count + 1;
            }
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = root[faces[i]], b = root[faces[i+1]], c = root[faces[i+2]];
                var n = Vector3.Cross((p[b]-p[a]).normalized, (p[c]-p[a]).normalized).normalized;
                (planes[a] ??= new()).Add(n);
                (planes[b] ??= new()).Add(n);
                (planes[c] ??= new()).Add(n);
                Edge(a,b); Edge(b,c); Edge(c,a);
            }
            // Keep the snow rim fixed against adjacent caps. On metal panels allow
            // sliding along straight open edges, never across a panel gap.
            var border = new List<int>[p.Length];
            foreach (var ((a,b),count) in edges)
                if (count == 1)
                {
                    (border[a] ??= new()).Add(b);
                    (border[b] ??= new()).Add(a);
                }

            float limit = snow ? .19f : panel ? .16f : Mathf.Min(.075f, mesh.bounds.size.magnitude * .055f);
            float maxError = snow ? .009f : panel ? .017f : limit * .16f;
            float target = snow ? .17f : panel ? .27f : .30f;
            var radius = new float[p.Length];
            var candidates = new List<(float cost,int from,int to)>();
            void Offer(int a, int b)
            {
                if (a == b) return;
                if (border[a] != null)
                {
                    if (!panel || border[a].Count != 2 || !border[a].Contains(b)) return;
                    var first = (p[border[a][0]] - p[a]).normalized;
                    var second = (p[border[a][1]] - p[a]).normalized;
                    if (Vector3.Dot(first, second) > -.985f) return;
                }
                Vector3 delta = p[b]-p[a];
                float length = delta.magnitude;
                if (length + radius[a] > limit) return;
                float error = 0;
                foreach (var n in planes[a]) error = Mathf.Max(error, Mathf.Abs(Vector3.Dot(n,delta)));
                if (error <= maxError) candidates.Add((error + length * .06f,a,b));
            }
            int remaining = faces.Length / 3;
            for (int pass = 0; pass < 12 && remaining > faces.Length / 3 * target; pass++)
            {
                candidates.Clear();
                foreach (var (a,b) in edges.Keys)
                {
                    Offer(root[a],root[b]);
                    Offer(root[b],root[a]);
                }
                if (candidates.Count == 0) break;
                candidates.Sort();
                var used = new bool[p.Length];
                foreach (var (_,a,b) in candidates)
                {
                    if (used[a] || used[b]) continue;
                    used[a] = used[b] = true;
                    root[a] = b;
                    radius[b] = Mathf.Max(radius[b],radius[a] + Vector3.Distance(p[a],p[b]));
                    planes[b].AddRange(planes[a]);
                }
                for (int i = 0; i < p.Length; i++) root[i] = root[root[i]];
                remaining = 0;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    int a = root[faces[i]], b = root[faces[i+1]], c = root[faces[i+2]];
                    if (a != b && b != c && c != a) remaining++;
                }
            }
            return remaining < faces.Length * .30f ? System.Array.ConvertAll(root, i => (ushort)i) : null;
        }
    }
}
