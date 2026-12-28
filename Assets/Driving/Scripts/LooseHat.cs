using UnityEngine;

namespace Driving
{
    // Lives on the animated visual, shared by city walkers and arena spectators.
    [DisallowMultipleComponent]
    public sealed class LooseHat : MonoBehaviour
    {
        public Transform hat;
        public Vector3 colliderSize = new(.204f, .134f, .220f);
        [Min(.01f)] public float mass = .32f;
        Rigidbody body;
        BoxCollider shape;
        bool dropped;
        internal bool Dropped => dropped;

        internal void Drop(Vector3 impact)
        {
            // Pose sampling outside Play Mode has no physics loop to carry the hat away.
            if (dropped || !hat || !Application.IsPlaying(gameObject)) return;
            dropped = true;
            var owner = transform.parent;
            hat.SetParent(owner.parent, true);
            hat.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            shape = hat.gameObject.AddComponent<BoxCollider>();
            shape.center = Vector3.down * .010f;
            shape.size = colliderSize;
            body = hat.gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.angularDamping = .85f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            foreach (var part in owner.GetComponentsInChildren<Collider>())
                if (part.enabled) Physics.IgnoreCollision(shape, part);

            var away = Vector3.ProjectOnPlane(impact, Vector3.up);
            if (away.sqrMagnitude < .01f) away = -owner.forward;
            var side = Vector3.Cross(Vector3.up, away.normalized);
            body.linearVelocity = Vector3.ClampMagnitude(away, 8f) * .55f + away.normalized * 1.15f
                + side * .65f + Vector3.up * 1.3f;
            if (owner.TryGetComponent<VehicleController>(out var car) && car.body)
                body.linearVelocity += car.body.GetPointVelocity(hat.position);
            body.angularVelocity = side * 6f + owner.forward * 3f;
            enabled = true;
        }

        // Snow is a rendered surface above the solid floor.
        void FixedUpdate()
        {
            if (!body || body.IsSleeping() || body.linearVelocity.y > 0) return;
            var snow = DeformableSnow.FireSurface(gameObject);
            var p = body.position;
            if (!snow || !snow.WithinSnowBounds(p.x, p.z)) return;
            float surface = snow.SnowSurfaceY(new Vector2(p.x, p.z));
            float depth = surface - shape.bounds.min.y;
            if (depth <= 0) return;
            body.position += Vector3.up * depth;
            body.Sleep();
        }

        internal void AdjustSnow(float oldHeight, float height)
        {
            if (!body || !body.IsSleeping() || shape.bounds.min.y > oldHeight + .05f) return;
            body.position += Vector3.up * (height - shape.bounds.min.y);
            body.WakeUp();
        }

        void OnDestroy()
        {
            if (!dropped || !hat) return;
            if (Application.isPlaying) Destroy(hat.gameObject);
            else DestroyImmediate(hat.gameObject);
        }
    }
}
