using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Deposit into stationary patches so driving away leaves the ash on the road.
    internal sealed class GroundAsh : MonoBehaviour
    {
        readonly Queue<GroundAshPatch> patches = new Queue<GroundAshPatch>();
        readonly RaycastHit[] hits = new RaycastHit[16];
        GroundAshPatch current;
        float nextDeposit;
        internal float strength;
        internal Vector3 localSource;

        void Update()
        {
            if (strength <= 0 || Time.time < nextDeposit) return;
            nextDeposit = Time.time + .4f;
            Vector3 source = transform.TransformPoint(localSource);
            int count = Physics.RaycastNonAlloc(source + Vector3.up, Vector3.down, hits, 5f, ~0, QueryTriggerInteraction.Ignore);
            float distance = float.PositiveInfinity;
            RaycastHit floor = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .55f || hit.distance >= distance || hit.collider.attachedRigidbody ||
                    hit.collider.transform.IsChildOf(transform.root) || hit.collider is CharacterController) continue;
                distance = hit.distance;
                floor = hit;
            }
            if (float.IsInfinity(distance)) return;
            if (!current || (current.centre - floor.point).sqrMagnitude > 2.25f)
            {
                if (patches.Count >= 24) Destroy(patches.Dequeue().gameObject);
                current = new GameObject("Осевшая зола").AddComponent<GroundAshPatch>();
                current.Place(floor.point, floor.normal);
                patches.Enqueue(current);
            }
            current.Deposit(strength);
        }
    }

    internal sealed class GroundAshPatch : MonoBehaviour
    {
        internal Vector3 centre;
        Material ash;
        Projector projection;
        float density;

        internal void Place(Vector3 point, Vector3 normal)
        {
            centre = point;
            transform.SetPositionAndRotation(point + normal * 2f, Quaternion.LookRotation(-normal, Vector3.forward));
            projection = gameObject.AddComponent<Projector>();
            projection.orthographic = true;
            projection.aspectRatio = 1.1f;
            float surfaceLayer = DeformableSnow.Active && DeformableSnow.Covers(point) ? DeformableSnow.Active.SnowHeight : 0f;
            projection.nearClipPlane = Mathf.Max(.05f, 1.96f - surfaceLayer);
            projection.farClipPlane = 2.15f;
            ash = new Material(Resources.Load<Shader>("GroundAsh"));
            ash.SetVector("_Plane", new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point)));
            ash.SetFloat("_SurfaceLayer", surfaceLayer);
            projection.material = ash;
        }

        internal void Deposit(float amount)
        {
            density = Mathf.Min(1f, density + .055f * Mathf.Clamp01(amount));
            projection.orthographicSize = Mathf.Lerp(.85f, 3.6f, Mathf.Sqrt(density));
            ash.SetFloat("_Density", density);
        }

        void OnDestroy() { if (ash) Destroy(ash); }
    }
}
