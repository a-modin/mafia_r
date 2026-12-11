using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class CourtyardPropSnow : MonoBehaviour
    {
        readonly List<Vector3> surface = new();
        readonly List<float> accumulation = new();
        readonly List<Vector3> vertices = new();
        readonly List<int> triangles = new();
        Vector3 localUp;
        Mesh mesh;
        MeshRenderer cover;

        [SerializeField] MeshFilter accumulationSurface;
        [SerializeField] bool automaticSnow;
        [SerializeField] float automaticMaxDepth = .025f;
        WorldAtmosphere weather;

        void Start()
        {
            if (!accumulationSurface && !automaticSnow) return;
            weather = FindFirstObjectByType<WorldAtmosphere>();
            if (weather) weather.HouseSnowChanged += ApplyWeather;
            ApplyWeather(weather ? weather.HouseSnowAmount : 1f);
        }

        void ApplyWeather(float amount) => SetDepth(Mathf.Clamp01(amount) * (automaticSnow ? automaticMaxDepth : BenchSnow.MaxDepth));

        internal void Rebuild()
        {
            surface.Clear();
            accumulation.Clear();
            triangles.Clear();

            localUp = transform.InverseTransformVector(Vector3.up);
            var toLocal = transform.worldToLocalMatrix;
            var origin = transform.position;
            var welded = new Dictionary<Vector3Int, int>();
            var rim = new Dictionary<(int, int), (int from, int to, int uses)>();
            var kiosk = accumulationSurface ? GetComponentInParent<KioskSnowWear>() : null;
            int Vertex(Vector3 p)
            {
                var key = Vector3Int.RoundToInt(p * 10000f);
                if (welded.TryGetValue(key, out var index)) return index;
                index = surface.Count;
                welded.Add(key, index);
                var point = origin + p;
                accumulation.Add(kiosk ? kiosk.ShapeRoof(ref point) : Mathf.Lerp(.58f, 1f, Mathf.PerlinNoise(p.x * 5f + p.y * 3f, p.z * 5f)));
                surface.Add(toLocal.MultiplyPoint3x4(point));
                return index;
            }

            void Edge(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                rim[key] = rim.TryGetValue(key, out var edge) ? (edge.from, edge.to, edge.uses + 1) : (a, b, 1);
            }

            foreach (var filter in accumulationSurface ? new[] { accumulationSurface } : GetComponentsInChildren<MeshFilter>())
            {
                var source = filter.sharedMesh;
                if (!source || !source.isReadable || source == mesh ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || (!renderer.enabled && filter != accumulationSurface)) continue;

                var points = source.vertices;
                var toWorld = filter.transform.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++) points[i] = toWorld.MultiplyPoint3x4(points[i]) - origin;
                bool mirrored = toWorld.determinant < 0f;
                var faces = source.triangles;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    Vector3 a = points[faces[i]], b = points[faces[i + 1]], c = points[faces[i + 2]];
                    if (mirrored) (b, c) = (c, b);
                    Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                    if (normal.y < .54f) continue;

                    int ia = Vertex(a), ib = Vertex(b), ic = Vertex(c);
                    triangles.Add(ia);
                    triangles.Add(ib);
                    triangles.Add(ic);
                    Edge(ia, ib);
                    Edge(ib, ic);
                    Edge(ic, ia);
                }
            }

            int count = surface.Count;
            foreach (var edge in rim.Values)
            {
                if (edge.uses != 1) continue;
                triangles.Add(edge.from);
                triangles.Add(edge.from + count);
                triangles.Add(edge.to);
                triangles.Add(edge.to);
                triangles.Add(edge.from + count);
                triangles.Add(edge.to + count);
            }

            if (!cover)
            {
                var visual = new GameObject("Снег на объекте");
                visual.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Снег на объекте площадки", indexFormat = IndexFormat.UInt32 };
                mesh.MarkDynamic();
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                cover = visual.AddComponent<MeshRenderer>();
                cover.sharedMaterial = Resources.Load<Material>("Bench Snow");
                cover.enabled = false;
            }
        }

        internal void SetDepth(float depth)
        {
            if (!cover) Rebuild();
            cover.enabled = depth > 0f && triangles.Count > 0;
            if (!cover.enabled) return;

            vertices.Clear();
            for (int i = 0; i < surface.Count; i++)
                vertices.Add(surface[i] + localUp * (.001f + depth * accumulation[i]));
            vertices.AddRange(surface);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void OnDestroy()
        {
            if (weather) weather.HouseSnowChanged -= ApplyWeather;
            if (mesh) Destroy(mesh);
        }
    }
}
