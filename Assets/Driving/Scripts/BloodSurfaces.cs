using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // One broad phase for the whole spray. Vehicle hulls and door sensors only
    // select candidates. The nearest actual panel, including glass, catches the drop.
    internal sealed class BloodSurfaces
    {
        Collider[] nearby = new Collider[32];
        RaycastHit[] hits = new RaycastHit[8];
        readonly HashSet<Component> assemblies = new();
        readonly HashSet<Collider> skip = new();
        readonly List<MeshRenderer> parts = new();
        readonly List<(MeshRenderer part, Bounds bounds, Mesh mesh, MeshPick.Panel triangles)> panels = new();
        readonly List<MeshPick.Panel> scratch = new();
        int used;
        bool checkColliders;

        internal void Prepare(Bounds flight)
        {
            assemblies.Clear();
            skip.Clear();
            panels.Clear();
            used = 0;
            checkColliders = false;
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(flight.center, flight.extents + Vector3.one * .65f,
                nearby, Quaternion.identity, ~0, QueryTriggerInteraction.Collide)) == nearby.Length)
                System.Array.Resize(ref nearby, count * 2);
            for (int i = 0; i < count; i++)
            {
                var shape = nearby[i];
                if (shape is CharacterController || BulletTrace.Person(shape))
                {
                    skip.Add(shape);
                    continue;
                }
                var owner = BulletTrace.Assembly(shape);
                if (!owner) owner = shape.GetComponentInParent<MetalGarage>();
                if (!owner) owner = shape.GetComponentInParent<ShellGarage>();
                if (!owner && shape.attachedRigidbody) owner = shape.attachedRigidbody;
                if (!owner && !shape.TryGetComponent<MeshRenderer>(out _) && shape.transform.childCount > 0)
                    owner = shape;
                if (!owner && shape.isTrigger && shape.GetComponentInParent<BulletSurface>()) owner = shape;
                // A directly collidable GPU-only mesh can still receive a projected
                // mark at the physics hit. Never paint the enclosing vehicle box.
                if (!owner || (shape.TryGetComponent<MeshFilter>(out var direct) && direct.sharedMesh &&
                    !direct.sharedMesh.isReadable && shape.TryGetComponent<MeshRenderer>(out _)))
                {
                    if (!shape.isTrigger && shape.bounds.Intersects(flight)) checkColliders = true;
                    continue;
                }
                skip.Add(shape);
                if (!assemblies.Add(owner)) continue;
                owner.GetComponentsInChildren(parts);
                foreach (var part in parts)
                {
                    if (!part.enabled || TrafficBodyBatch.Hidden(part) || BulletMarks.IsGlassFilm(part)) continue;
                    Bounds bounds = part.bounds;
                    if (!bounds.Intersects(flight) || !part.TryGetComponent<MeshFilter>(out var filter) ||
                        !filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                    panels.Add((part, bounds, filter.sharedMesh, null));
                }
            }
        }

        internal bool First(Vector3 start, Vector3 delta, out RaycastHit hit, out MeshRenderer surface, out int slot)
        {
            hit = default;
            surface = null;
            slot = -1;
            float length = delta.magnitude;
            if (length < 1e-6f) return false;
            var ray = new Ray(start, delta / length);
            float nearest = length + .000001f;
            int count = 0;
            while (checkColliders && (count = Physics.RaycastNonAlloc(ray, hits, length, ~0, QueryTriggerInteraction.Ignore)) == hits.Length)
                System.Array.Resize(ref hits, count * 2);
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.distance >= nearest || skip.Contains(h.collider)) continue;
                var panel = h.collider.GetComponent<MeshRenderer>();
                if (panel && (!panel.enabled || TrafficBodyBatch.Hidden(panel))) continue;
                hit = h;
                nearest = h.distance;
                surface = panel;
            }
            for (int i = 0; i < panels.Count; i++)
            {
                var panel = panels[i];
                if (!panel.bounds.IntersectRay(ray, out float t) || t > nearest) continue;
                // Lazy, per Advance: animated panels and bent bodywork cannot
                // retain the previous frame's geometry or transform.
                if (panel.triangles == null)
                {
                    if (used == scratch.Count) scratch.Add(new MeshPick.Panel());
                    panel.triangles = scratch[used++];
                    panel.triangles.Read(panel.mesh, panel.part.transform.worldToLocalMatrix);
                    panels[i] = panel;
                }
                float distance = nearest;
                if (!panel.triangles.Closer(ray, ref distance, out var normal, out int sub) ||
                    PaneFracture.Open(panel.part, ray.GetPoint(distance))) continue;
                nearest = distance;
                surface = panel.part;
                slot = sub;
                hit = new RaycastHit { point = ray.GetPoint(nearest), normal = normal, distance = nearest };
            }
            return surface || hit.collider;
        }

        // Draw the struck triangles with the stain coordinates in panel space.
        // Clipping happens on the panel itself, including curved edges and holes.
        const int Capacity = 16, MaxBatches = 64;
        sealed class Batch
        {
            public MeshRenderer renderer;
            public MeshFilter panel;
            public VehicleDamage car;
            public int revision, slot, count;
            public readonly Vector4[] x = new Vector4[Capacity], y = new Vector4[Capacity],
                depth = new Vector4[Capacity], data = new Vector4[Capacity];
            public readonly MaterialPropertyBlock block = new();
            public bool dirty;
            public Bounds region;
            public bool Valid => renderer && panel && panel.sharedMesh &&
                (!car || car.GlassRevision == revision && !car.IsGlassBroken(renderer));
        }

        readonly List<Batch> batches = new();
        Material material;
        internal int Count { get; private set; }

        internal void Add(MeshRenderer surface, int slot, Vector3 point, Vector3 normal, Vector3 along,
            float radius, float slide, float seed)
        {
            if (!surface.TryGetComponent<MeshFilter>(out var panel) || !panel.sharedMesh) return;
            Batch batch = null;
            for (int i = batches.Count - 1; i >= 0; i--)
            {
                var b = batches[i];
                if (b.panel == panel && b.slot == slot && b.count < Capacity && b.Valid) { batch = b; break; }
            }
            if (batch == null)
            {
                if (batches.Count == MaxBatches)
                {
                    batch = batches[0];
                    Count -= batch.count;
                    batches.RemoveAt(0);
                }
                else batch = new Batch();
                batch.renderer = surface;
                batch.panel = panel;
                batch.slot = slot;
                batch.count = 0;
                batch.car = surface.GetComponentInParent<VehicleDamage>();
                batch.revision = batch.car ? batch.car.GlassRevision : 0;
                batches.Add(batch);
            }
            var rotation = Quaternion.LookRotation(normal, Vector3.Cross(normal, along));
            var map = Matrix4x4.TRS(point, rotation, Vector3.one).inverse * panel.transform.localToWorldMatrix;
            int n = batch.count++;
            batch.x[n] = map.GetRow(0);
            batch.y[n] = map.GetRow(1);
            batch.depth[n] = map.GetRow(2);
            batch.data[n] = new Vector4(radius, slide, seed, Time.time);
            // Bound the whole batch in panel space, including the largest
            // allowed slider settings. No need to shade the rest of a wall.
            float r = radius * (seed > 100f ? FightSettings.BlotSize.MaxFactor : 1f);
            float tail = Mathf.Min(.14f, slide * r / radius) * (seed > 100f ? FightSettings.BlotTail.MaxFactor : 1f);
            var toPanel = map.inverse;
            var centre = toPanel.MultiplyPoint3x4(Vector3.right * (tail * .5f));
            var extent = Abs(toPanel.MultiplyVector(Vector3.right * (r + tail * .5f))) +
                Abs(toPanel.MultiplyVector(Vector3.up * r)) + Abs(toPanel.MultiplyVector(Vector3.forward * .009f));
            if (n == 0) batch.region = new Bounds(centre, 2f * extent);
            else batch.region.Encapsulate(new Bounds(centre, 2f * extent));
            batch.dirty = true;
            Count++;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        internal void Trim(Vector3 focus, Plane[] planes)
        {
            for (int i = batches.Count - 1; i >= 0; i--)
            {
                var batch = batches[i];
                if (batch.Valid && NearbyActors.Keep(batch.renderer.bounds, focus, planes)) continue;
                Count -= batch.count;
                batches.RemoveAt(i);
            }
        }

        internal void Draw()
        {
            if (batches.Count == 0) return;
            if (!material)
            {
                material = new Material(Resources.Load<Shader>("BoxingBlood"));
                material.EnableKeyword("SURFACE_BLOOD");
            }
            material.SetVector("_BlotScale", new Vector4(FightSettings.BlotSize.Factor, FightSettings.BlotTail.Factor, 0, 0));
            for (int i = batches.Count - 1; i >= 0; i--)
            {
                var b = batches[i];
                if (!b.Valid)
                {
                    Count -= b.count;
                    batches.RemoveAt(i);
                    continue;
                }
                if (!b.renderer.enabled || !b.renderer.gameObject.activeInHierarchy || TrafficBodyBatch.Hidden(b.renderer)) continue;
                if (b.dirty)
                {
                    b.block.SetInt("_Blots", b.count);
                    b.block.SetVector("_BlotMin", b.region.min);
                    b.block.SetVector("_BlotMax", b.region.max);
                    b.block.SetVectorArray("_BlotX", b.x);
                    b.block.SetVectorArray("_BlotY", b.y);
                    b.block.SetVectorArray("_BlotDepth", b.depth);
                    b.block.SetVectorArray("_BlotData", b.data);
                    b.dirty = false;
                }
                var mesh = b.panel.sharedMesh;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    if (b.slot < 0 || b.slot == sub)
                        Graphics.DrawMesh(mesh, b.panel.transform.localToWorldMatrix, material, b.panel.gameObject.layer,
                            null, sub, b.block, ShadowCastingMode.Off, false);
            }
        }

        internal void Clear()
        {
            batches.Clear();
            Count = 0;
        }

        internal void Dispose()
        {
            if (!material) return;
            if (Application.isPlaying) Object.Destroy(material);
            else Object.DestroyImmediate(material);
        }
    }
}
