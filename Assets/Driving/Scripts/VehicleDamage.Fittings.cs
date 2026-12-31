using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleDamage
    {
        // A bolt often lands in the middle of a large triangle. Interpolate the
        // motion of that exact patch, including after several asymmetric hits.
        [System.Serializable]
        struct SurfaceMount
        {
            public int a, b, c;
            public float u, v;

            public Vector3 Displacement(Panel p)
            {
                Vector3 Shift(int i) => p.vertices[i] - p.rest[i];
                return p.filter.transform.TransformVector(Shift(a)*(1-u-v) + Shift(b)*u + Shift(c)*v);
            }
        }

        // Synchronous main-thread scratch, also used by the first collision.
        // Both plate bolts use one projection and the current, possibly torn mesh.
        static Vector3[] projected = System.Array.Empty<Vector3>();
        static readonly List<int> mountIndices = new();

        static (SurfaceMount left, SurfaceMount right) BindMounts(Panel panel, Matrix4x4 toMount,
            Vector3 leftPoint, Vector3 rightPoint = default, float halfWidth = 0f)
        {
            if (projected.Length < panel.rest.Length)
                projected = new Vector3[Mathf.NextPowerOfTwo(panel.rest.Length)];
            for (int i = 0; i < panel.rest.Length; i++)
                projected[i] = toMount.MultiplyPoint3x4(panel.rest[i]);
            float leftDepth = .15f, rightDepth = .15f;
            SurfaceMount left = default, right = default;
            for (int sub = 0; sub < panel.mesh.subMeshCount; sub++)
            {
                panel.mesh.GetTriangles(mountIndices, sub);
                for (int i = 0; i < mountIndices.Count; i += 3)
                {
                    int a = mountIndices[i], b = mountIndices[i+1], c = mountIndices[i+2];
                    var p = projected[a];
                    var q = projected[b];
                    var r = projected[c];
                    if ((p.y > 0 && q.y > 0 && r.y > 0) || (p.y < 0 && q.y < 0 && r.y < 0)) continue;
                    q -= p;
                    r -= p;
                    float det = q.x*r.y - q.y*r.x;
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    Check(-halfWidth, ref leftDepth, ref left);
                    if (halfWidth > 0) Check(halfWidth, ref rightDepth, ref right);

                    void Check(float x, ref float best, ref SurfaceMount result)
                    {
                        float u = ((x-p.x)*r.y + p.y*r.x)/det;
                        float v = (-p.y*q.x - (x-p.x)*q.y)/det;
                        if (u < 0 || v < 0 || u+v > 1) return;
                        float depth = Mathf.Abs(p.z + q.z*u + r.z*v);
                        if (depth >= best) return;
                        best = depth;
                        result = new SurfaceMount { a = a, b = b, c = c, u = u, v = v };
                    }
                }
            }
            // A recess or an open rail can leave the ray over empty space.
            if (leftDepth == .15f) left.a = ClosestVertex(panel, leftPoint);
            if (halfWidth > 0 && rightDepth == .15f) right.a = ClosestVertex(panel, rightPoint);
            return (left, right);
        }

        [System.Serializable]
        sealed class DoorMount
        {
            public Transform view;
            public Vector3 position, point;
            public Quaternion rotation;
            [SerializeReference] public Panel door;
            public SurfaceMount bolt;

            public void Follow()
            {
                if (!view || door == null || !door.filter || !door.deformed || view.parent != door.filter.transform) return;
                Vector3 Normal(Vector3[] v) => Vector3.Cross(v[bolt.b]-v[bolt.a], v[bolt.c]-v[bolt.a]);
                var n = Normal(door.rest);
                var m = Normal(door.vertices);
                var tilt = n.sqrMagnitude > 1e-12f && m.sqrMagnitude > 1e-12f
                    ? Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(n,m), 30f)
                    : Quaternion.identity;
                var offset = view.parent.InverseTransformVector(bolt.Displacement(door));
                view.SetLocalPositionAndRotation(point + offset + tilt*(position-point), tilt*rotation);
            }
        }

        List<DoorMount> mountsOnDoors = new();

        // The tubular guard and its collider form one rigid fitting. Its pivot
        // is halfway between the mounting brackets, including while hidden.
        [System.Serializable]
        sealed class GuardMount
        {
            public Transform view;
            public Vector3 position;
            public Quaternion rotation;
            public SurfaceMount left, right;
            public float span;

            public GuardMount(Transform guard, Panel bumper, float halfWidth)
            {
                view = guard;
                position = guard.localPosition;
                rotation = guard.localRotation;
                span = 2 * halfWidth;
                var toGuard = guard.worldToLocalMatrix * bumper.filter.transform.localToWorldMatrix;
                (left, right) = BindMounts(bumper, toGuard, guard.TransformPoint(-halfWidth, 0, 0),
                    guard.TransformPoint(halfWidth, 0, 0), halfWidth);
            }

            public void Follow(Panel bumper)
            {
                if (!view) return;
                var a = view.parent.InverseTransformVector(left.Displacement(bumper));
                var b = view.parent.InverseTransformVector(right.Displacement(bumper));
                var axis = rotation * Vector3.right * span;
                view.SetLocalPositionAndRotation(position + (a + b) * .5f,
                    Quaternion.FromToRotation(axis, axis + b - a) * rotation);
            }

            public void Restore()
            {
                if (view) view.SetLocalPositionAndRotation(position, rotation);
            }
        }

        // A light or particle emitter is a transform, so deforming its parent
        // mesh alone does not move it. Keep the original local offset on repair.
        void BindPanelEffects()
        {
            if (zj)
            {
                var bumper = panelState.panels.Find(p => p.filter.name == "Bumper_Front");
                var guard = transform.Find("ZJ/BrushGuard");
                if (guard && bumper != null) bumper.guard = new GuardMount(guard, bumper, .368f);
            }
            void Bind(Renderer lens, Light light)
            {
                if (!lens || !light) return;
                var panel = panelState.panels.Find(p => p.filter.transform == lens.transform);
                if (panel == null) return;
                panel.BindFitting(light.transform, lens.bounds.center);
                var lamp = lamps.Find(l => l.lens == lens);
                if (isE34 && lamp != null) lamp.beam = light;
            }
            foreach (var signal in indicators) Bind(signal.lens, signal.light);
            foreach (var lamp in lamps)
                if (lamp.lens.name == "Headlight" && lamp.support == null) Bind(lamp.lens, lamp.beam);
            if (!TryGetComponent<VehicleEffects>(out var effects)) return;
            void BindPairs(Renderer[] lenses, Light[] lights)
            {
                if (lenses == null || lights == null) return;
                for (int i = 0; i < Mathf.Min(lenses.Length, lights.Length); i++) Bind(lenses[i], lights[i]);
            }
            BindPairs(effects.brakeLenses, effects.brakeLights);
            BindPairs(effects.reverseLenses, effects.reverseLights);
            if (!effects.exhaust) return;
            var pipe = panelState.panels.Find(p => p.filter.name is "Exhaust_Inner" or "Exhaust_Tips" || (zj && p.filter.name == "Trim_Fixed"))
                ?? panelState.panels.Find(p => p.filter.name is "Underbody" or "Undercarriage")
                ?? panelState.panels.Find(p => p.filter.name == "Body");
            pipe?.BindFitting(effects.exhaust.transform, effects.exhaust.transform.position);
        }

        void BindDoorMounts()
        {
            foreach (var mount in mountsOnDoors)
            {
                var parent = mount.view.parent;
                var door = panelState.panels.Find(p => p.filter.transform == parent);
                if (door == null) continue;
                mount.door = door;
                var world = mount.point;
                mount.point = parent.InverseTransformPoint(world);
                // Probe across the car at the socket, not at the mirror's outer edge.
                var projection = Matrix4x4.TRS(world, transform.rotation * Quaternion.Euler(0,90,0), Vector3.one).inverse;
                mount.bolt = BindMounts(door, projection * parent.localToWorldMatrix, world).left;
                var mirror = parts.Find(p => p.view == mount.view);
                if (mirror == null) continue;
                mirror.support = door;
                mirror.mountVertex = ClosestVertex(door, world);
            }
        }
    }
}
