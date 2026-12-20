using System;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    internal sealed partial class CrateImpact : MonoBehaviour
    {
        Rigidbody body;
        BoxCollider shape;
        Action<Vector3> release;
        DeformableSnow snow;
        const int CrateLayer = 28;
        internal const int CrateMask = 1 << CrateLayer;
        const float MaxLift = 4f;
        bool landed;
        Vector3 lastPrint;
        bool printed;
        float lastHit = float.NegativeInfinity;
        internal static int ActiveCount { get; private set; }
        internal bool Loose => body.useGravity;

        void OnEnable() => ActiveCount++;
        void OnDisable() => ActiveCount--;

        void Awake()
        {
            gameObject.layer = CrateLayer;
            shape = GetComponent<BoxCollider>();
            body = GetComponent<Rigidbody>();
            body.angularDamping = 1.6f;
            body.maxAngularVelocity = 6f;
            body.maxDepenetrationVelocity = 1.6f;
        }

        internal void Initialize(Action<Vector3> onHit, bool editing)
        {
            release = onHit;
            ResetPose(transform.position, transform.rotation, editing);
        }

        internal void ResetPose(Vector3 position, Quaternion rotation, bool editing)
        {
            RestoreCrate();
            printed = false;
            snow = null;
            landed = false;
            pushingCar = null;
            lastHit = float.NegativeInfinity;
            body.mass = 3.2f;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = editing;
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            if (!editing) body.Sleep();
        }

        void OnCollisionEnter(Collision collision)
        {
            HandleContact(collision);
            if (body.isKinematic || !collision.rigidbody) return;
            var other = collision.rigidbody;
            var travel = Vector3.ProjectOnPlane(collision.relativeVelocity, Vector3.up);
            if (Vector3.Dot(travel, body.worldCenterOfMass - other.worldCenterOfMass) < 0f) travel = -travel;
            if (!Loose && other.TryGetComponent<CrateImpact>(out var crate) && crate.Loose)
                release(travel * .5f);
        }

        void OnCollisionStay(Collision collision) => HandleContact(collision);

        void HandleContact(Collision collision)
        {
            if (!Loose) return;
            // A fast fragment can already be bouncing upward by the time
            // PhysX reports the landing. Ignore only the launch contact.
            if (!collision.rigidbody && collision.contactCount > 0 && collision.GetContact(0).normal.y > .5f
                && (body.linearVelocity.y < .1f || mesh && Time.fixedTime - lastHit > .08f))
                Land();
            LimitRise();
        }

        void Land()
        {
            if (landed) return;
            landed = true;
            body.linearDamping = mesh ? 2.5f : 1.6f;
            if (snow) PrintOnSnow(snow);
        }

        internal void PrintOnSnow(DeformableSnow surface)
        {
            var p = body.worldCenterOfMass;
            if (printed && (p - lastPrint).sqrMagnitude < .16f * .16f) return;
            printed = true;
            lastPrint = p;
            // Project the face closest to horizontal, including overturned boxes.
            var x = body.rotation * Vector3.right;
            var y = body.rotation * Vector3.up;
            var z = body.rotation * Vector3.forward;
            var size = shape.size;
            if (Mathf.Abs(x.y) > Mathf.Abs(y.y) && Mathf.Abs(x.y) > Mathf.Abs(z.y))
            {
                x = y;
                size.x = size.y;
            }
            else if (Mathf.Abs(z.y) > Mathf.Abs(y.y))
            {
                z = y;
                size.z = size.y;
            }
            var axis = size.x >= size.z ? x : z;
            var half = new Vector2(Mathf.Max(size.x, size.z), Mathf.Min(size.x, size.z)) * .5f;
            p.y = shape.bounds.min.y;
            surface.QueueCratePrint(p, new Vector2(axis.x, axis.z).normalized, half);
        }

        // The solver can turn a horizontal impact into a vertical kick when
        // the bumper wedges a board against another piece. Clamp it before rendering.
        void LimitRise()
        {
            if (!Loose) return;
            var velocity = body.linearVelocity;
            float limit = mesh && landed ? 1.2f : MaxLift;
            if (velocity.y <= limit) return;
            velocity.y = limit;
            body.linearVelocity = velocity;
        }

        internal void Hit(Vector3 relative, Vector3 normal, Vector3 incoming)
        {
            relative.y = 0;
            float closing = Vector3.Dot(relative, normal);
            if (body.isKinematic || closing < .1f || Time.fixedTime - lastHit < .3f) return;
            lastHit = Time.fixedTime;
            if (!Loose) incoming = Vector3.zero;
            // Friction can transfer only a fraction of the normal impulse
            // along the bumper, even in a high-speed sideswipe.
            var push = normal * closing;
            var impulse = push + Vector3.ClampMagnitude(relative - push, .3f * closing);
            if (!Loose) release(impulse);
            else Launch(impulse, incoming, 0);
            if (!Loose || mesh) return;
            if (closing >= 12f) Split(impulse, incoming, closing >= 20f ? 4 : 2);
            else if (closing >= 5f && !damaged)
            {
                var crate = GetComponent<MarketCrate>();
                RememberDamage(crate);
                crate.DamageFromImpact();
            }
        }

        internal void Scatter(Vector3 travel, int level, DeformableSnow surface)
        {
            snow = surface;
            body.useGravity = true;
            float transfer = 1f / (1f + .35f * Mathf.Abs(level));
            float spread = level == 0 ? 0f : (level & 1) == 0 ? .08f : -.08f;
            Launch(travel * transfer, Vector3.zero, spread);
        }

        void Launch(Vector3 travel, Vector3 incoming, float spread)
        {
            travel.y = 0;
            var lateral = Vector3.Cross(Vector3.up, travel);
            // Separate from the bumper quickly without increasing vertical lift.
            float restitution = landed ? .28f : .55f;
            float lift = Mathf.Min(MaxLift - incoming.y, travel.magnitude * .17f);
            landed = false;
            body.linearDamping = .4f;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.linearVelocity = incoming + travel * (1f + restitution) + lateral * spread + Vector3.up * lift;
            body.angularVelocity = Vector3.ClampMagnitude(lateral * .55f + travel * (spread * 2f), body.maxAngularVelocity);
        }

        void FixedUpdate()
        {
            if (body.isKinematic || body.IsSleeping()) return;
            if (!Loose)
            {
                if (body.linearVelocity.sqrMagnitude > .01f) release(body.linearVelocity);
                return;
            }
            LimitRise();
            if (!snow || !snow.isActiveAndEnabled) return;
            var p = body.worldCenterOfMass;
            float depth = snow.SnowSurfaceY(new Vector2(p.x, p.z)) - shape.bounds.min.y;
            if (landed && body.linearVelocity.sqrMagnitude < .25f)
                PrintOnSnow(snow);
            if (depth <= .02f) return;
            var v = body.linearVelocity;
            if (v.y <= 0f) Land();
            // Critically damped support from the visible surface, with no spring launch.
            float lift = Mathf.Clamp((depth - .02f) * 230f - v.y * 30f, 0, 60f);
            body.AddForce(Vector3.up * lift - new Vector3(v.x, 0, v.z) * 5f, ForceMode.Acceleration);
            body.AddTorque(-body.angularVelocity * 4f, ForceMode.Acceleration);
            if (Mathf.Abs(lift - 9.81f) < .6f && v.sqrMagnitude < .0025f && body.angularVelocity.sqrMagnitude < .01f)
                body.Sleep();
        }
    }
}
