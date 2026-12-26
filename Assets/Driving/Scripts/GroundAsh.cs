using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Deposit into stationary patches so driving away leaves the ash on the road.
    internal sealed class GroundAsh : MonoBehaviour
    {
        // All sources share a bounded set of stationary projectors.
        const int MaxPatches = 32;
        static readonly List<GroundAshPatch> patches = new(MaxPatches);
        readonly HashSet<StreetLampImpact> coated = new();
        Collider[] nearby = new Collider[32];
        readonly RaycastHit[] hits = new RaycastHit[16];
        float nextDeposit;
        internal float strength;
        internal Vector3 localSource;

        void Update()
        {
            if (strength <= 0 || Time.time < nextDeposit) return;
            nextDeposit = Time.time + .4f;
            DepositAt(transform.TransformPoint(localSource), strength);
        }

        internal void DepositAt(Vector3 source, float amount)
        {
            var scene = gameObject.scene;
            // A post can have several colliders. Deposit once per post and tick.
            const float radius = 3.6f;
            coated.Clear();
            int found;
            while ((found = Physics.OverlapSphereNonAlloc(source, radius, nearby, ~0, QueryTriggerInteraction.Ignore)) == nearby.Length)
                System.Array.Resize(ref nearby, nearby.Length * 2);
            for (int i = 0; i < found; i++)
            {
                var hit = nearby[i];
                if (!hit.attachedRigidbody || !hit.attachedRigidbody.TryGetComponent<StreetLampImpact>(out var post)
                    || !coated.Add(post)) continue;
                float range = Vector3.Distance(source, post.transform.position);
                post.DepositSoot(source, amount * Mathf.InverseLerp(radius, 2f, range));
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
            if (strength > 0) ScorchPaving(false);
            var snow = DeformableSnow.FireSurface(gameObject);
            Vector3 surface = floor.point;
            if (snow && snow.IsStreetGround) surface.y = Mathf.Max(surface.y, snow.StreetStainHeight(surface));
            else surface = SurfacePoint(surface);
            bool vehicle = GetComponentInParent<VehicleDamage>();
            var normal = surface.y > floor.point.y + .03f ? Vector3.up : floor.normal;
            for (int i = patches.Count - 1; i >= 0; i--)
            {
                var patch = patches[i];
                if (!patch || patch.gameObject.scene != scene) continue;
                var delta = surface - patch.centre;
                if (Mathf.Abs(delta.y) > .3f || delta.x * delta.x + delta.z * delta.z > .9f * .9f) continue;
                // Keep one deposit as the snow under a stationary fire melts.
                if (delta.y < -.01f && delta.x * delta.x + delta.z * delta.z < .09f)
                    patch.Align(surface, normal);
                patch.Deposit(amount, vehicle);
                return;
            }
            if (patches.Count >= MaxPatches)
            {
                var oldest = patches[0];
                patches.RemoveAt(0);
                if (oldest) Destroy(oldest.gameObject);
            }
            var root = new GameObject("Осевшая зола");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var current = root.AddComponent<GroundAshPatch>();
            current.Place(surface, normal);
            patches.Add(current);
            current.Deposit(amount, vehicle);
        }

        internal static void Forget(GroundAshPatch patch) => patches.Remove(patch);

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
        float density, extent;

        internal void Place(Vector3 point, Vector3 normal)
        {
            projection = gameObject.AddComponent<Projector>();
            projection.orthographic = true;
            projection.aspectRatio = 1.1f;
            projection.nearClipPlane = 1.55f;
            projection.farClipPlane = 2.4f;
            ash = new Material(Resources.Load<Shader>("GroundAsh"));
            projection.material = ash;
            Align(point, normal);
        }

        internal void Align(Vector3 point, Vector3 normal)
        {
            centre = point;
            transform.SetPositionAndRotation(point + normal * 2f, Quaternion.LookRotation(-normal, Vector3.forward));
            ash.SetVector("_Plane", new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point)));
        }

        internal void Deposit(float amount, bool vehicle = false)
        {
            density = Mathf.Min(.92f, density + .034f * Mathf.Clamp01(amount));
            // A smaller fire can add to an existing wreck stain without changing its profile.
            if (vehicle) ash.SetFloat("_Vehicle", 1f);
            extent = Mathf.Max(extent, Mathf.Lerp(.42f, vehicle ? 4.1f : 1.28f, Mathf.Sqrt(density / .92f)));
            projection.orthographicSize = extent;
            ash.SetFloat("_Density", density);
        }

        void OnDestroy()
        {
            GroundAsh.Forget(this);
            if (ash) Destroy(ash);
        }
    }
}
