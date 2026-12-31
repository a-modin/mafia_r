using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    [DefaultExecutionOrder(500), DisallowMultipleComponent]
    public sealed class VehicleLod : MonoBehaviour
    {
        internal enum Detail { Auto, Full, Low }
        internal static Detail Mode { get; set; }
        static readonly HashSet<Mesh> engineMeshes = new();
        static readonly Dictionary<Mesh, Shape> shapes = new();
        static readonly Dictionary<Mesh, VehicleLodCatalog.Entry> entries = new();

        // Shared by all cars of this model. Only the index buffers change at the
        // end of the morph, when the removed faces already have zero area.
        sealed class Shape
        {
            public Mesh low, nearSnow, movingShadow;
            int firstShadowSlot;
            readonly Vector3[] start;
            readonly ushort[] map;
            Vector3[] scratch;

            public Shape(VehicleLodCatalog.Entry entry)
            {
                var source = entry.source;
                map = new ushort[source.vertexCount];
                System.Buffer.BlockCopy(entry.targets, 0, map, 0, entry.targets.Length);
                start = source.vertices;
                low = Instantiate(source);
                low.name = source.name + " LOD1";
                bool snow = source.name.StartsWith("Snow ") && source.subMeshCount == 1;
                if (snow)
                {
                    nearSnow = Instantiate(source);
                    nearSnow.name = source.name + " LOD0";
                    // The catalog already preserves the car caps' rims and creases.
                    // Both bus roofs need matching columns at the moving joint.
                    if (VehicleSnowGrid.IsRoof(source)) VehicleSnowGrid.Map(source, map, false);
                    VehicleSnowGrid.Reduce(nearSnow, source, map, true);
                }
                if (snow) VehicleSnowGrid.Map(source, map, true);
                else low.vertices = System.Array.ConvertAll(map, index => start[index]);
                VehicleSnowGrid.Reduce(low, source, map, snow);
            }

            public void Morph(Mesh mesh, float amount, Vector3[] points)
            {
                points ??= start;
                scratch ??= new Vector3[start.Length];
                for (int i = 0; i < scratch.Length; i++)
                    scratch[i] = Vector3.LerpUnclamped(points[i], points[map[i]], amount);
                mesh.SetVertices(scratch, 0, scratch.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
                SceneMeshView.RefreshVertices(mesh, scratch);
            }

            // Only solid materials with an unchanged silhouette can share a
            // caster. Coach hardware and enamel fall back to Diffuse and Standard.
            public Material PrepareMovingShadow(MeshRenderer view, List<Material> slots)
            {
                if (low.subMeshCount < 2 || view.shadowCastingMode != ShadowCastingMode.On) return null;
                view.GetSharedMaterials(slots);
                if (slots.Count != low.subMeshCount) return null;
                int first = 0;
                for (int i = 0; i < slots.Count; i++)
                {
                    var mat = slots[i];
                    if (!mat || mat.renderQueue > 2000) return null;
                    switch (mat.shader.name)
                    {
                        case "Driving/Winter tyre" when i == 0:
                            // Unlike the metal, this surface shader has no fallback.
                            if (mat.FindPass("ShadowCaster") < 0) first = 1;
                            break;
                        case "Standard":
                        case "Driving/Coach hardware":
                        case "Driving/Vehicle enamel":
                            break;
                        default: return null;
                    }
                }
                if (slots.Count - first < 2) return null;
                if (!movingShadow)
                {
                    firstShadowSlot = first;
                    int skip = first == 0 ? 0 : (int)low.GetIndexCount(0);
                    var indices = low.triangles;
                    movingShadow = Instantiate(low);
                    movingShadow.name = low.name + " shadow";
                    movingShadow.subMeshCount = 1;
                    movingShadow.SetTriangles(indices, skip, indices.Length - skip, 0, false);
                    movingShadow.UploadMeshData(true);
                }
                return first == firstShadowSlot ? slots[slots.Count - 1] : null;
            }
        }

        // Each wheel or folding leaf keeps its own pivot. Only merge the
        // material slots in its shadow pass at the settled low detail level.
        sealed class MovingShadow
        {
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Shape shape;
            public Material material;
            bool active;

            public void Restore()
            {
                if (active && renderer) renderer.shadowCastingMode = ShadowCastingMode.On;
                active = false;
            }

            public void Draw()
            {
                // A punctured tyre gets an independently deforming mesh.
                if (!renderer || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy || !filter || filter.sharedMesh != shape.low)
                {
                    Restore();
                    return;
                }
                if (!active)
                {
                    if (renderer.shadowCastingMode != ShadowCastingMode.On) return;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    active = true;
                }
                var rp = new RenderParams(material)
                {
                    layer = renderer.gameObject.layer, shadowCastingMode = ShadowCastingMode.ShadowsOnly
                };
                Graphics.RenderMesh(rp, shape.movingShadow, 0, renderer.localToWorldMatrix);
            }
        }

        sealed class Part
        {
            public MeshFilter filter;
            public Mesh full, transition;
            public Shape shape;
            public bool damaged;

            Mesh settledLow;
            Vector3[] settled;
            Mesh Low => settledLow ? settledLow : shape.low;

            // Snow simulation owns the full mesh. Share topology, never the moving
            // vertices, between cars with different amounts of snow.
            public void SetSnow(Mesh instance, Vector3[] points, Vector3[] normals)
            {
                if (shape.nearSnow && settled == null)
                    instance.SetTriangles(shape.nearSnow.triangles, 0, false);
                full = instance;
                settled = points;
                if (!settledLow) settledLow = Instantiate(shape.low);
                shape.Morph(settledLow, 1, points);
                settledLow.normals = normals;
                settledLow.bounds = instance.bounds;
                if (transition) transition.normals = normals;
            }

            public void Release()
            {
                if (transition) Destroy(transition);
                if (settledLow) Destroy(settledLow);
            }

            public void Apply(float amount, bool distant = false)
            {
                if (!filter) return;
                var current = filter.sharedMesh;
                if (current != full && current != Low && current != transition && current != shape.nearSnow) return;
                if (shape.nearSnow)
                {
                    filter.sharedMesh = distant ? Low : settled == null ? shape.nearSnow : full;
                    return;
                }
                if (damaged || amount <= 0) filter.sharedMesh = full;
                else if (amount >= 1) filter.sharedMesh = Low;
                else
                {
                    if (!transition)
                    {
                        transition = Instantiate(full);
                        transition.MarkDynamic();
                    }
                    shape.Morph(transition, amount, settled);
                    filter.sharedMesh = transition;
                }
            }
        }

        readonly List<Part> parts = new();
        readonly List<MovingShadow> movingShadows = new();
        readonly List<MeshRenderer> engine = new();
        VehicleInteractions controls;
        int engineLidIndex;
        Transform hood;
        MeshRenderer lid;
        Part hoodPart;
        bool hidden, far, initialized;
        TrafficBodyBatch batch;
        bool bodyDamaged;

        internal void SetBodyDamaged(bool damaged)
        {
            bodyDamaged = damaged;
            if (damaged) batch?.Restore();
        }

        // A strike can remove a lens without denting its supporting panel.
        internal void BreakLens(Renderer lens)
        {
            if (!bodyDamaged && batch?.IncludesShadow(lens) == true) SetBodyDamaged(true);
        }
        float blend;
        internal bool DistantSnow => isActiveAndEnabled && far;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            Mode = Detail.Auto;
            foreach (var shape in shapes.Values)
            {
                if (shape.low) Destroy(shape.low);
                if (shape.movingShadow) Destroy(shape.movingShadow);
                if (shape.nearSnow) Destroy(shape.nearSnow);
            }
            shapes.Clear();
            entries.Clear();
            engineMeshes.Clear();
        }

        void Start() => Prepare(gameObject.scene.path is SceneModeSwitch.CourtyardPath or SceneModeSwitch.SparringPath);

        static void LoadCatalog()
        {
            if (entries.Count == 0)
            {
                var catalog = Resources.Load<VehicleLodCatalog>("VehicleLodCatalog");
                if (!catalog) return;
                engineMeshes.UnionWith(catalog.underHood);
                foreach (var entry in catalog.entries)
                    if (entry.source && entry.targets.Length == entry.source.vertexCount * 2)
                        entries[entry.source] = entry;
            }
        }

        // Prepare the shared topology during city loading, before the first
        // district containing each model streams in. No car instances needed.
        internal static void PrepareCityShapes(IEnumerable<GameObject> templates)
        {
            if (!Application.isPlaying) return;
            LoadCatalog();
            var filters = new List<MeshFilter>();
            var slots = new List<Material>();
            foreach (var template in templates)
            {
                if (!template || !template.TryGetComponent<VehicleController>(out _)) continue;
                template.GetComponentsInChildren(true, filters);
                foreach (var filter in filters)
                {
                    var mesh = filter.sharedMesh;
                    if (!mesh || shapes.ContainsKey(mesh) || !entries.TryGetValue(mesh, out var entry)) continue;
                    var shape = new Shape(entry);
                    shapes.Add(mesh, shape);
                    if (mesh.subMeshCount > 1 && (filter.name.StartsWith("Wheel") || filter.name.StartsWith("Door ")) &&
                        filter.TryGetComponent<MeshRenderer>(out var view)) shape.PrepareMovingShadow(view, slots);
                }
            }
        }

        internal static bool IsCatalogMesh(Mesh mesh)
        {
            LoadCatalog();
            return entries.ContainsKey(mesh);
        }

        internal void Prepare(bool batchParkedCar = false)
        {
            if (parts.Count != 0 || engine.Count != 0) return;
            LoadCatalog();
            if (entries.Count == 0) return;
            controls = GetComponent<VehicleInteractions>();
            engineLidIndex = controls && controls.rearEngine ? 5 : 4;
            if (controls && controls.panels.Length > engineLidIndex) hood = controls.panels[engineLidIndex];
            var damage = GetComponent<VehicleDamage>();
            var snow = GetComponent<VehicleSnowCover>();
            bool traffic = TryGetComponent<TrafficDriver>(out var driver);
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                var full = filter.sharedMesh;
                if (!full) continue;
                // Traffic never uses parked-car snow caps (VehicleSnowCover).
                if (traffic && full.name.StartsWith("Snow ", System.StringComparison.Ordinal)) continue;
                // The contact film sits millimetres above the pane. Collapsing it
                // independently can push triangles behind the glass.
                if (snow && snow.RearUnderlay && snow.RearUnderlay.transform == filter.transform) continue;
                bool damaged = false;
                var source = damage ? damage.PanelSource(filter, out damaged) : full;
                if (damaged) bodyDamaged = true;
                if (hood && engineMeshes.Contains(source))
                {
                    if (filter.TryGetComponent<MeshRenderer>(out var renderer)) engine.Add(renderer);
                    continue;
                }
                if (filter.transform == hood) lid = filter.GetComponent<MeshRenderer>();
                var cap = snow ? snow.FindSettling(full) : null;
                if (cap != null) source = cap.Original;
                if (!shapes.TryGetValue(source, out var shape))
                {
                    if (!entries.TryGetValue(source, out var entry)) continue;
                    shapes.Add(source, shape = new Shape(entry));
                }
                var part = new Part { filter = filter, full = full, shape = shape, damaged = damaged };
                if (cap != null) part.SetSnow(full, cap.Points, cap.Normals);
                if (lid && lid.transform == filter.transform) hoodPart = part;
                parts.Add(part);
            }
            var bus = GetComponent<IkarusEquipment>();
            if ((traffic || batchParkedCar || bus) && Application.isPlaying &&
                TryGetComponent<VehicleVisuals>(out var wheels) && wheels.visuals != null)
            {
                var slots = new List<Material>();
                foreach (var part in parts)
                {
                    if (part.shape.low.subMeshCount < 2) continue;
                    var t = part.filter.transform;
                    if (System.Array.IndexOf(wheels.visuals, t) < 0 &&
                        !(bus && (System.Array.IndexOf(bus.jambLeaves, t) >= 0 ||
                                  System.Array.IndexOf(bus.foldingLeaves, t) >= 0))) continue;
                    if (!part.filter.TryGetComponent<MeshRenderer>(out var view)) continue;
                    var material = part.shape.PrepareMovingShadow(view, slots);
                    if (material) movingShadows.Add(new MovingShadow
                        { filter = part.filter, renderer = view, shape = part.shape, material = material });
                }
            }
            if ((traffic || batchParkedCar) && controls && Application.isPlaying &&
                !bodyDamaged && !(damage && damage.HasExploded) && !GetComponent<ArticulatedBus>())
            {
                var low = new Dictionary<MeshFilter, Mesh>();
                foreach (var part in parts) low.Add(part.filter, part.shape.low);
                batch = new TrafficBodyBatch(driver, controls, low, engine);
            }
        }

        internal void SnowChanged(MeshFilter filter, Mesh instance, Vector3[] points, Vector3[] normals)
        {
            foreach (var part in parts)
                if (part.filter == filter)
                {
                    part.SetSnow(instance, points, normals);
                    part.Apply(isActiveAndEnabled ? Mathf.SmoothStep(0, 1, blend) : 0, DistantSnow);
                    return;
                }
        }

        void HideEngine(bool hide)
        {
            if (hide == hidden) return;
            hidden = hide;
            foreach (var renderer in engine)
                if (renderer) renderer.forceRenderingOff = hide;
        }

        internal void SetDamaged(MeshFilter filter, bool damaged)
        {
            if (damaged) SetBodyDamaged(true);
            foreach (var part in parts)
                if (part.filter == filter)
                {
                    part.damaged = damaged;
                    part.Apply(isActiveAndEnabled ? Mathf.SmoothStep(0, 1, blend) : 0, DistantSnow);
                    return;
                }
        }

        internal Mesh FullMesh(MeshFilter filter)
        {
            foreach (var part in parts)
                if (part.filter == filter) return part.full;
            return filter.sharedMesh;
        }

        internal static bool IsFar(Camera camera, Vector3 position, bool wasFar)
        {
            float halfHeight = camera.orthographic ? camera.orthographicSize :
                Vector3.Distance(camera.transform.position, position) * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            // A 1.6 m tall car occupies about 9% of the view at the threshold.
            return halfHeight > (wasFar ? 8f : 10f) * QualitySettings.lodBias;
        }

        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureVehicleLod = DriveMainTrace.Measure(MainPart.VehicleLod);
#endif
            if (parts.Count == 0) return;
            var camera = Camera.main;
            far = Mode == Detail.Low || (Mode == Detail.Auto && camera && IsFar(camera, transform.position, far));
            float target = far ? 1 : 0;
            bool update = !initialized || blend != target;
            if (update)
                blend = initialized ? Mathf.MoveTowards(blend, target, Time.unscaledDeltaTime / .4f) : target;
            // Restore the engine before the hood swings up, including manual
            // positioning and detached or bent lids after a collision.
            if (engine.Count > 0)
                HideEngine(blend >= 1 && hood && controls && lid && lid.enabled &&
                    lid.gameObject.activeInHierarchy && hood.IsChildOf(transform) && !controls.IsPanelOpen(engineLidIndex) &&
                    Quaternion.Angle(hood.localRotation, controls.ClosedPanelRotation(engineLidIndex)) < .5f &&
                    hoodPart?.damaged != true);
            if (update)
            {
                initialized = true;
                float amount = Mathf.SmoothStep(0, 1, blend);
                foreach (var part in parts) part.Apply(amount, far);
            }
            foreach (var shadow in movingShadows)
                if (blend >= 1) shadow.Draw();
                else shadow.Restore();
            if (batch == null) return;
            if (bodyDamaged || (blend > 0 && blend < 1))
                batch.Restore();
            else batch.Draw(blend >= 1, !camera || !camera.TryGetComponent<TopDownCamera>(out var view) ||
                view.SphereReachesView(transform.position, 4f));
        }

        internal void RestoreWheelShadow(Transform wheel)
        {
            foreach (var shadow in movingShadows)
                if (shadow.filter && shadow.filter.transform == wheel) shadow.Restore();
        }

        void OnDisable()
        {
            batch?.Restore();
            foreach (var shadow in movingShadows) shadow.Restore();
            HideEngine(false);
            initialized = false;
            foreach (var part in parts) part.Apply(0);
        }

        void OnDestroy()
        {
            batch?.Dispose();
            foreach (var part in parts) part.Release();
        }
    }
}
