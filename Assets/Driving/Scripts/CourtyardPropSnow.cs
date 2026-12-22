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
        float currentDepth;
        internal float VisibleDepth => cover && cover.enabled ? currentDepth : 0f;
        float skirtDepth;
        bool pitchedRoof;
        bool surfaceDirty;
        internal bool ManagedByEditor { get; set; }

        [SerializeField] MeshFilter accumulationSurface;
        [SerializeField] bool automaticSnow;
        [SerializeField] float automaticMaxDepth = .025f;
        WorldAtmosphere weather;

        void Start()
        {
            if (ManagedByEditor) return;
            bool crate = TryGetComponent<MarketCrate>(out _);
            if (!accumulationSurface && !automaticSnow && !crate) return;
            weather = FindFirstObjectByType<WorldAtmosphere>();
            if (crate && !weather) return; // Manual depth in the model viewer.
            if (weather) weather.HouseSnowChanged += ApplyWeather;
            ApplyWeather(weather ? weather.HouseSnowAmount : 1f);
        }

        void ApplyWeather(float amount) => SetDepth(Mathf.Clamp01(amount) * (automaticSnow ? automaticMaxDepth : BenchSnow.MaxDepth));

        internal void SurfaceChanged()
        {
            surfaceDirty = true;
            if (currentDepth > 0) SetDepth(currentDepth);
        }

        internal void Rebuild()
        {
            surfaceDirty = false;
            surface.Clear();
            accumulation.Clear();
            triangles.Clear();

            localUp = transform.InverseTransformVector(Vector3.up);
            var toLocal = transform.worldToLocalMatrix;
            var origin = transform.position;
            var welded = new Dictionary<Vector3Int, int>();
            var rim = new Dictionary<(int, int), (int from, int to, int uses)>();
            var kiosk = accumulationSurface ? GetComponentInParent<KioskSnowWear>() : null;
            var garage = GetComponent<MetalGarage>();
            var shell = GetComponent<ShellGarage>();
            pitchedRoof = garage;
            // Close the gap between the raised seams and the lower canopy rim.
            skirtDepth = shell ? .072f : kiosk ? .042f : 0f;
            int Vertex(Vector3 p, float thickness = 1f)
            {
                var key = Vector3Int.RoundToInt(p * 10000f);
                if (welded.TryGetValue(key, out var index)) return index;
                index = surface.Count;
                welded.Add(key, index);
                var point = origin + p;
                accumulation.Add(kiosk || garage || shell ? thickness : thickness * Mathf.Lerp(.58f, 1f, Mathf.PerlinNoise(p.x * 5f + p.y * 3f, p.z * 5f)));
                surface.Add(toLocal.MultiplyPoint3x4(point));
                return index;
            }

            void Edge(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                rim[key] = rim.TryGetValue(key, out var edge) ? (edge.from, edge.to, edge.uses + 1) : (a, b, 1);
            }

            void Triangle(int ia, int ib, int ic)
            {
                triangles.Add(ia);
                triangles.Add(ib);
                triangles.Add(ic);
                Edge(ia, ib);
                Edge(ib, ic);
                Edge(ic, ia);
            }

            // The slide bed is made of full-width triangles. Clip each at both
            // sides of the worn lane, tapering the snow down to the exposed steel.
            int[] strip = null;
            void SlideEdge(Vector3 a, Vector3 b, Vector3 c, float side)
            {
                int n = 0;
                float Distance(Vector3 p) => side * (p.x - .025f) - (.19f + .014f * Mathf.Sin(p.z * 13f + side));
                void Clip(Vector3 p, Vector3 q)
                {
                    float d = Distance(p), e = Distance(q);
                    if (d >= 0) strip[n++] = Vertex(transform.TransformVector(p));
                    if ((d >= 0) != (e >= 0))
                        strip[n++] = Vertex(transform.TransformVector(Vector3.Lerp(p, q, d / (d - e))), .08f);
                }
                Clip(a, b);
                Clip(b, c);
                Clip(c, a);
                for (int i = 2; i < n; i++) Triangle(strip[0], strip[i - 1], strip[i]);
            }

            if (TryGetComponent<MarketCrate>(out var crate))
                crate.BuildSnow(Vertex, Triangle);
            else if (garage || shell) MetalGarageSnow.Build(transform, shell, !garage || garage.padlock.activeSelf, Vertex, Triangle);
            else if (kiosk) kiosk.BuildRoof(origin, Vertex, Triangle);
            else foreach (var filter in accumulationSurface ? new[] { accumulationSurface } : GetComponentsInChildren<MeshFilter>())
            {
                var source = filter.sharedMesh;
                if (!source || !source.isReadable || source == mesh ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || (!renderer.enabled && filter != accumulationSurface)) continue;

                var points = source.vertices;
                var toWorld = filter.transform.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++) points[i] = toWorld.MultiplyPoint3x4(points[i]) - origin;
                bool mirrored = toWorld.determinant < 0f;
                bool slide = renderer.sharedMaterial && renderer.sharedMaterial.GetTag("SnowProfile", false) == "slide";
                if (slide) strip ??= new int[4];
                var faces = source.triangles;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    Vector3 a = points[faces[i]], b = points[faces[i + 1]], c = points[faces[i + 2]];
                    if (mirrored) (b, c) = (c, b);
                    Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                    if (normal.y < .54f) continue;

                    if (slide)
                    {
                        var u = toLocal.MultiplyVector(a);
                        var v = toLocal.MultiplyVector(b);
                        var w = toLocal.MultiplyVector(c);
                        // The first stair ends at z = -.84. Rails don't span the bed.
                        if (u.z > -.82f && v.z > -.82f && w.z > -.82f &&
                            (u.x < -.2f || v.x < -.2f || w.x < -.2f) &&
                            (u.x > .2f || v.x > .2f || w.x > .2f))
                        {
                            SlideEdge(u, v, w, -1f);
                            SlideEdge(u, v, w, 1f);
                            continue;
                        }
                    }
                    Triangle(Vertex(a), Vertex(b), Vertex(c));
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
                if (accumulationSurface && accumulationSurface.GetComponentInParent<LODGroup>() is LODGroup group)
                    MatchSurfaceLOD(group, accumulationSurface.GetComponent<MeshRenderer>());
            }
        }

        void MatchSurfaceLOD(LODGroup group, Renderer source)
        {
            var levels = group.GetLODs();
            for (int i = 0; i < levels.Length; i++)
            {
                var renderers = levels[i].renderers;
                if (System.Array.IndexOf(renderers, source) < 0) continue;
                System.Array.Resize(ref renderers, renderers.Length + 1);
                renderers[renderers.Length - 1] = cover;
                levels[i].renderers = renderers;
            }
            group.SetLODs(levels);
        }

        internal void SetDepth(float depth)
        {
            currentDepth = depth;
            if (!cover || surfaceDirty) Rebuild();
            cover.enabled = depth > 0f && triangles.Count > 0;
            if (!cover.enabled) return;

            vertices.Clear();
            for (int i = 0; i < surface.Count; i++)
            {
                float lift = .001f + depth * accumulation[i];
                if (pitchedRoof)
                    lift -= MetalGarageSnow.RidgeSettle(surface[i], depth);
                vertices.Add(surface[i] + localUp * lift);
            }
            if (skirtDepth > 0)
                foreach (var point in surface) vertices.Add(point - localUp * skirtDepth);
            else vertices.AddRange(surface);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void OnDestroy()
        {
            if (weather) weather.HouseSnowChanged -= ApplyWeather;
            if (!mesh) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
