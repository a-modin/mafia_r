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
            // A post can have several colliders. Deposit once per post and tick.
            const float radius = 3.6f;
            var coated = new HashSet<StreetLampImpact>();
            foreach (var hit in Physics.OverlapSphere(source, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.attachedRigidbody || !hit.attachedRigidbody.TryGetComponent<StreetLampImpact>(out var post)
                    || !coated.Add(post)) continue;
                float range = Vector3.Distance(source, post.transform.position);
                post.DepositSoot(source, strength * Mathf.InverseLerp(radius, 2f, range));
            }

            // Cars and street tiles may share the workshop root. Exclude the
            // emitter itself and rigid bodies, not the rest of the workshop.
            int count = Physics.RaycastNonAlloc(source + Vector3.up, Vector3.down, hits, 5f, ~0, QueryTriggerInteraction.Ignore);
            float distance = float.PositiveInfinity;
            RaycastHit floor = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .55f || hit.distance >= distance || hit.collider.attachedRigidbody ||
                    hit.collider.transform.IsChildOf(transform) || hit.collider is CharacterController) continue;
                distance = hit.distance;
                floor = hit;
            }
            if (float.IsInfinity(distance)) return;
            ScorchPaving(false);
            Vector3 surface = SurfacePoint(floor.point);
            if (!current || (current.centre - surface).sqrMagnitude > 2.25f)
            {
                if (patches.Count >= 24) Destroy(patches.Dequeue().gameObject);
                current = new GameObject("Осевшая зола").AddComponent<GroundAshPatch>();
                current.Place(surface, surface.y > floor.point.y + .03f ? Vector3.up : floor.normal);
                patches.Enqueue(current);
            }
            current.Deposit(strength);
        }

        internal void ScorchPaving(bool blast)
        {
            var car = GetComponentInParent<VehicleDamage>();
            if (!car || !car.TryGetComponent<SnowWheelTracks>(out var tracks)) return;
            var snow = tracks.streetBanks;
            if (!snow || !snow.isActiveAndEnabled || !snow.HasStreetSnow || snow.gameObject.scene != car.gameObject.scene) return;
            var chassis = car.GetComponent<BoxCollider>();
            var size = chassis ? Vector3.Scale(chassis.size, car.transform.lossyScale) : new Vector3(1.8f, 1, 4.2f);
            var centre = chassis ? car.transform.TransformPoint(chassis.center) : car.transform.position;
            var source = transform.TransformPoint(localSource);
            var forward = car.transform.forward;
            var half = new Vector2(size.x, size.z) * .5f;
            if (!blast)
            {
                // Localise an engine fire at the hood until the cabin catches.
                centre = Vector3.Lerp(source, centre, strength);
                half.y *= Mathf.Lerp(.35f, 1f, strength);
            }
            snow.ScorchPaving(new VehicleHeat(new Vector2(centre.x, centre.z), new Vector2(forward.x, forward.z),
                half, strength, blast));
        }

        internal static Vector3 SurfacePoint(Vector3 point)
        {
            var snow = DeformableSnow.Active;
            var basePoint = new Vector3(point.x, DeformableSnow.BaseHeight(point.x, point.z), point.z);
            if (snow && DeformableSnow.Covers(basePoint))
                point.y = Mathf.Max(point.y, snow.SnowSurfaceY(new Vector2(point.x, point.z)));
            return point;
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
            projection.nearClipPlane = 1.55f;
            projection.farClipPlane = 2.4f;
            ash = new Material(Resources.Load<Shader>("GroundAsh"));
            ash.SetVector("_Plane", new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point)));
            projection.material = ash;
        }

        internal void Deposit(float amount)
        {
            density = Mathf.Min(.62f, density + .022f * Mathf.Clamp01(amount));
            projection.orthographicSize = Mathf.Lerp(.85f, 3.6f, Mathf.Sqrt(density));
            ash.SetFloat("_Density", density);
        }

        void OnDestroy() { if (ash) Destroy(ash); }
    }
}
