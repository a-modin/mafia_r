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
        internal Mesh CoverMesh => mesh;
        internal Renderer CoverRenderer => cover;
        internal float VisibleDepth => cover && cover.enabled ? currentDepth : 0f;
        float skirtDepth;
        bool pitchedRoof;
        MetalGarageSnow.Level[] garageLevels;
        LODGroup garageLod;
        bool surfaceDirty, topOnly;
        int topIndices;
        internal bool ManagedByEditor { get; set; }

        [SerializeField] MeshFilter accumulationSurface;
        [SerializeField] bool automaticSnow;
        [SerializeField] bool hockeyRink;
        [SerializeField] float automaticMaxDepth = .025f;
        WorldAtmosphere weather;

        void Start()
        {
            if (ManagedByEditor) return;
            bool crate = TryGetComponent<MarketCrate>(out _);
            if (!accumulationSurface && !automaticSnow && !crate) return;
            if (!weather) weather = FindFirstObjectByType<WorldAtmosphere>();
            if (crate && !weather) return; // Manual depth in the model viewer.
            if (weather) weather.HouseSnowChanged += ApplyWeather;
            ApplyWeather(weather ? weather.HouseSnowAmount : 1f);
        }

        void ApplyWeather(float amount) => SetDepth(Mathf.Clamp01(amount) * (automaticSnow ? automaticMaxDepth : BenchSnow.MaxDepth));

        internal void SetAccumulationSurface(MeshFilter source)
        {
            accumulationSurface = source;
            SurfaceChanged();
        }

        internal void SurfaceChanged()
        {
            surfaceDirty = true;
            if (currentDepth > 0) SetDepth(currentDepth);
        }

        void EnsureRenderer(MetalGarage garage, ShellGarage shell, PhoneBooth booth = null)
        {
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
            pitchedRoof = garage;
            if ((garage || shell || booth) && !garageLod)
            {
                cover.sharedMaterial = MetalGarageSnow.AcquireMaterial();
                garageLevels = new[] {
                    new MetalGarageSnow.Level(cover, shell || booth ? 6 : 8, booth ? 6 : shell ? 14 : 8),
                    new MetalGarageSnow.Level(cover, booth ? 2 : 4, booth ? 2 : shell ? 8 : 4)
                };
                garageLod = cover.gameObject.AddComponent<LODGroup>();
                garageLod.SetLODs(new[] {
                    new LOD(booth ? .26f : .58f, new Renderer[] { cover }),
                    new LOD(booth ? .105f : .29f, new Renderer[] { garageLevels[0].renderer }),
                    new LOD(booth ? .0017f : 0, new Renderer[] { garageLevels[1].renderer })
                });
            }
        }

        // A lilac has three separate accumulation surfaces. Their shape
        // depends on the plant's scale and orientation, not its world position.
        internal static string LilacPath(Quaternion q, float scale, float amount) =>
            CityBake.PathFor("lilacSnow1", $"{q.x:R}|{q.y:R}|{q.z:R}|{q.w:R}|{scale:R}|{amount:R}");

        internal static void InitialLilac(GameObject root, string path, float amount, WorldAtmosphere atmosphere = null,
            byte[] ready = null)
        {
            if (amount <= 0) return;
            var parts = root.GetComponentsInChildren<CourtyardPropSnow>(true);
            foreach (var part in parts)
            {
                part.weather = atmosphere;
                part.EnsureRenderer(null, null);
                part.initializedCover = true;
            }
            if (CityBake.Read(path, reader =>
            {
                if (reader.ReadInt32() != parts.Length) throw new System.IO.InvalidDataException();
                foreach (var part in parts) CityBake.LoadMesh(reader, part.mesh);
            }, ready))
            {
                foreach (var part in parts)
                {
                    part.currentDepth = amount * part.automaticMaxDepth;
                    part.surfaceDirty = false;
                    part.restoredCover = true;
                    part.cover.enabled = !part.burning && part.mesh.vertexCount > 0;
                }
                return;
            }
            foreach (var part in parts)
            {
                part.surfaceDirty = true;
                part.ApplyWeather(amount);
            }
            CityBake.Write(path, writer =>
            {
                writer.Write(parts.Length);
                foreach (var part in parts) CityBake.SaveMesh(writer, part.mesh);
            });
        }

        // Initial snow varies with world position, garage type and padlock.
        // Store all three finished LOD meshes. A subsequent weather or lock
        // change can rebuild the editable surface on demand.
        bool restoredCover, initializedCover;

        // The entire drift is a deterministic function of the pose and depth.
        // Restore the exact mesh on arrival. Weather changes still regenerate
        // the editable surface using the original noise and rim functions.
        internal void InitialSubstation(string path, float depth, bool allowWrite, byte[] ready = null)
        {
            EnsureRenderer(null, null);
            initializedCover = true;
            if (CityBake.Read(path, reader => CityBake.LoadMesh(reader, mesh), ready))
            {
                currentDepth = depth;
                surfaceDirty = false;
                restoredCover = true;
                cover.enabled = !burning && depth > 0;
                return;
            }
            surfaceDirty = true;
            SetDepth(depth);
            if (allowWrite) CityBake.Write(path, writer => CityBake.SaveMesh(writer, mesh));
        }

        internal static string RoofPath(Vector3 point, bool shell, bool padlock, float depth) =>
            CityBake.PathFor("garageSnow1", $"{point.x:R}|{point.z:R}|{shell}|{padlock}|{depth:R}");

        internal void InitialRoof(float amount)
        {
            float depth = Mathf.Clamp01(amount) * automaticMaxDepth;
            if (depth <= 0f) return;
            var garage = GetComponent<MetalGarage>();
            var shell = GetComponent<ShellGarage>();
            var path = RoofPath(transform.position, shell, garage && garage.padlock.activeSelf, depth);
            EnsureRenderer(garage, shell);
            if (CityBake.Read(path, reader =>
            {
                CityBake.LoadMesh(reader, mesh);
                foreach (var level in garageLevels) CityBake.LoadMesh(reader, level.mesh);
            }))
            {
                currentDepth = depth;
                surfaceDirty = false;
                restoredCover = true;
                garageLod.localReferencePoint = mesh.bounds.center;
                garageLod.size = mesh.bounds.size.z;
                cover.enabled = !burning;
                foreach (var level in garageLevels) level.renderer.enabled = cover.enabled;
                return;
            }
            surfaceDirty = true;
            SetDepth(depth);
            CityBake.Write(path, writer =>
            {
                CityBake.SaveMesh(writer, mesh);
                foreach (var level in garageLevels) CityBake.SaveMesh(writer, level.mesh);
            });
        }

        internal void Rebuild()
        {
            restoredCover = false;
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
            bool substation = accumulationSurface && GetComponentInChildren<SubstationApron>(true);
            var garage = GetComponent<MetalGarage>();
            var shell = GetComponent<ShellGarage>();
            var signal = GetComponent<TrafficLightModel>();
            var fence = GetComponent<PO2Fence>();
            var booth = GetComponent<PhoneBooth>();
            if (booth) localUp = Vector3.up;
            EnsureRenderer(garage, shell, booth);
            // Close the gap between the raised seams and the lower canopy rim.
            skirtDepth = booth ? .018f : signal ? .005f : shell ? .072f : kiosk ? .042f : substation ? .025f : 0f;
            int Vertex(Vector3 p, float thickness = 1f)
            {
                var key = Vector3Int.RoundToInt(p * 10000f);
                if (welded.TryGetValue(key, out var index)) return index;
                index = surface.Count;
                welded.Add(key, index);
                var point = origin + p;
                accumulation.Add(kiosk || substation || garage || shell || signal || fence || booth ? thickness : thickness * Mathf.Lerp(.58f, 1f, Mathf.PerlinNoise(p.x * 5f + p.y * 3f, p.z * 5f)));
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

            if (hockeyRink) RinkSnow.Build(transform, Vertex, Triangle);
            else if (fence) fence.BuildSnow(Vertex, Triangle);
            else if (signal) signal.BuildSnow(Vertex, Triangle);
            else if (TryGetComponent<MarketCrate>(out var crate))
                crate.BuildSnow(Vertex, Triangle);
            else if (garage || shell || booth)
                MetalGarageSnow.Build(transform, shell, !garage || garage.padlock.activeSelf, Vertex, Triangle, garageLevels, booth);
            else if (kiosk || substation) BuildRoof(kiosk ? kiosk.transform : transform, substation, origin, Vertex, Triangle);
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

            topIndices = triangles.Count;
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
        }

        // A regular grid lets the snow round over the trim independently of the metal mesh.
        static void BuildRoof(Transform roof, bool substation, Vector3 origin, System.Func<Vector3, float, int> vertex,
            System.Action<int, int, int> triangle)
        {
            // Substation dimensions match the felt surface in Tools/Substation/build.py.
            int nx = substation ? 128 : 96, nz = substation ? 88 : 80;
            float halfWidth = substation ? 3.065f : 1.6f;
            float rear = substation ? -2.065f : -1.53f, front = substation ? 2.065f : 1.33f;
            float scale = substation ? 1.7f : 1f;
            var strip = new int[nx + 1];
            var seed = roof.position;
            float sx = 31f + seed.x * .73f, sz = 73f + seed.z * .57f;
            for (int j = 0; j <= nz; j++)
            {
                float z = Mathf.Lerp(rear, front, (float)j / nz);
                float y = substation ? 2.979f : Mathf.Min(2.654f, 2.581f + .055f * z);
                float end = Mathf.Min(z - rear, front - z);
                int previous = 0;
                for (int i = 0; i <= nx; i++)
                {
                    float x = Mathf.Lerp(-halfWidth, halfWidth, (float)i / nx);
                    float u = sx + x / scale, v = sz + z / scale;
                    float banks = Mathf.PerlinNoise(u * 1.3f, v * 1.6f);
                    float lumps = Mathf.PerlinNoise(u * 4.7f, v * 5.2f);
                    float grain = Mathf.PerlinNoise(u * 11f, v * 11f);
                    float edge = Mathf.Min(halfWidth - Mathf.Abs(x), end) / scale;
                    float rim = Mathf.SmoothStep(.35f, 1f, edge / (.11f + .13f * lumps));
                    float ridge = ((x - halfWidth) / scale + .43f + .28f * (banks - .5f)) / .34f;
                    float drift = Mathf.Exp(-ridge * ridge) * (.24f + .65f * banks);
                    if (substation)
                    {
                        // A wider, wind-loaded shoulder stays visible from the overhead camera.
                        float shoulder = (x - 1.65f + .55f * (banks - .5f)) / 1.1f;
                        drift += Mathf.Exp(-shoulder * shoulder) * (.8f + .6f * banks);
                    }
                    float depth = rim * (.38f + .72f * banks + .28f * lumps + .14f * grain + drift);
                    int top = vertex(roof.TransformPoint(new Vector3(x, y, z)) - origin, depth);
                    int above = strip[i];
                    if (i > 0 && j > 0)
                    {
                        triangle(previous, strip[i - 1], top);
                        triangle(previous, top, above);
                    }
                    previous = above;
                    strip[i] = top;
                }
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

        bool burning;
        internal void SetBurning(bool value)
        {
            burning = value;
            if (cover) cover.enabled = !burning && currentDepth > 0 && (restoredCover || triangles.Count > 0);
        }

        // On a distant small spruce the vertical skirts are thinner than a pixel.
        // Keep all top faces and the original vertices used by falling clumps.
        internal void ShowTopOnly(bool value)
        {
            if (value == topOnly) return;
            topOnly = value;
            if (!mesh || mesh.vertexCount == 0) return;
            mesh.SetTriangles(triangles, 0, topOnly ? topIndices : triangles.Count, 0, false);
            SceneMeshView.InvalidateEdges(mesh);
        }

        internal void SetDepth(float depth)
        {
            if ((garageLevels != null || initializedCover) && !surfaceDirty && currentDepth == depth) return;
            currentDepth = depth;
            if (!cover || surfaceDirty || restoredCover) Rebuild();
            cover.enabled = !burning && depth > 0f && triangles.Count > 0;
            if (garageLevels != null)
                foreach (var level in garageLevels) level.renderer.enabled = cover.enabled;
            if (depth <= 0f || triangles.Count == 0) return;

            FillMesh(mesh, depth);
            if (garageLevels != null)
            {
                foreach (var level in garageLevels) level.Update(vertices);
                garageLod.localReferencePoint = mesh.bounds.center;
                garageLod.size = mesh.bounds.size.z;
            }
        }

        internal void FillMesh(Mesh target, float depth)
        {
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

            target.Clear();
            target.SetVertices(vertices);
            target.SetTriangles(triangles, 0);
            target.RecalculateNormals();
            target.RecalculateBounds();
            if (target == mesh && topOnly) target.SetTriangles(triangles, 0, topIndices, 0, false);
        }

        void OnDestroy()
        {
            if (weather) weather.HouseSnowChanged -= ApplyWeather;
            if (garageLevels != null)
            {
                MetalGarageSnow.ReleaseMaterial();
                foreach (var level in garageLevels)
                    if (Application.isPlaying) Destroy(level.mesh);
                    else DestroyImmediate(level.mesh);
            }
            if (!mesh) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
