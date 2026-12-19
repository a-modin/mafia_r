using System.Collections.Generic;
using UnityEngine;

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
            public Mesh low;
            readonly Vector3[] start;
            readonly ushort[] map;
            readonly Vector3[] scratch;

            public Shape(VehicleLodCatalog.Entry entry)
            {
                var source = entry.source;
                map = new ushort[source.vertexCount];
                System.Buffer.BlockCopy(entry.targets, 0, map, 0, entry.targets.Length);
                start = source.vertices;
                scratch = new Vector3[start.Length];
                low = Instantiate(source);
                low.name = source.name + " LOD1";
                low.vertices = System.Array.ConvertAll(map, index => start[index]);
                for (int slot = 0; slot < source.subMeshCount; slot++)
                {
                    var indices = source.GetTriangles(slot);
                    int count = 0;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        int a = indices[i], b = indices[i+1], c = indices[i+2];
                        if (map[a] == map[b] || map[b] == map[c] || map[a] == map[c]) continue;
                        indices[count++] = a;
                        indices[count++] = b;
                        indices[count++] = c;
                    }
                    low.SetTriangles(indices, 0, count, slot, false);
                }
                low.bounds = source.bounds;
            }

            public void Morph(Mesh mesh, float amount, Vector3[] points)
            {
                points ??= start;
                for (int i = 0; i < scratch.Length; i++)
                    scratch[i] = Vector3.LerpUnclamped(points[i], points[map[i]], amount);
                mesh.SetVertices(scratch, 0, scratch.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
                SceneMeshView.RefreshVertices(mesh, scratch);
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

            public void Apply(float amount)
            {
                if (!filter) return;
                var current = filter.sharedMesh;
                if (current != full && current != Low && current != transition) return;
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
        readonly List<MeshRenderer> engine = new();
        VehicleInteractions controls;
        Transform hood;
        MeshRenderer lid;
        Part hoodPart;
        bool hidden, far, initialized;
        float blend;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            Mode = Detail.Auto;
            foreach (var shape in shapes.Values)
                if (shape.low) Destroy(shape.low);
            shapes.Clear();
            entries.Clear();
            engineMeshes.Clear();
        }

        void Start()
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
            controls = GetComponent<VehicleInteractions>();
            if (controls && controls.panels.Length > 4) hood = controls.panels[4];
            var damage = GetComponent<VehicleDamage>();
            var snow = GetComponent<VehicleSnowCover>();
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                var full = filter.sharedMesh;
                if (!full) continue;
                // The contact film sits millimetres above the pane. Collapsing it
                // independently can push triangles behind the glass.
                if (snow && snow.RearUnderlay && snow.RearUnderlay.transform == filter.transform) continue;
                bool damaged = false;
                var source = damage ? damage.PanelSource(filter, out damaged) : full;
                if (hood && engineMeshes.Contains(source))
                {
                    if (filter.TryGetComponent<MeshRenderer>(out var renderer)) engine.Add(renderer);
                    continue;
                }
                if (filter.name == "Hood") lid = filter.GetComponent<MeshRenderer>();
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
        }

        internal void SnowChanged(MeshFilter filter, Mesh instance, Vector3[] points, Vector3[] normals)
        {
            foreach (var part in parts)
                if (part.filter == filter)
                {
                    part.SetSnow(instance, points, normals);
                    part.Apply(isActiveAndEnabled ? Mathf.SmoothStep(0, 1, blend) : 0);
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
            foreach (var part in parts)
                if (part.filter == filter)
                {
                    part.damaged = damaged;
                    part.Apply(isActiveAndEnabled ? Mathf.SmoothStep(0, 1, blend) : 0);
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
                    lid.gameObject.activeInHierarchy && hood.IsChildOf(transform) && !controls.IsPanelOpen(4) &&
                    Quaternion.Angle(hood.localRotation, controls.ClosedPanelRotation(4)) < .5f &&
                    hoodPart?.damaged != true);
            if (!update) return;
            initialized = true;
            float amount = Mathf.SmoothStep(0, 1, blend);
            foreach (var part in parts) part.Apply(amount);
        }

        void OnDisable()
        {
            HideEngine(false);
            initialized = false;
            foreach (var part in parts) part.Apply(0);
        }

        void OnDestroy()
        {
            foreach (var part in parts) part.Release();
        }
    }
}
