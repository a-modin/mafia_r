using System;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    internal sealed partial class CrateImpact : MonoBehaviour
    {
        Rigidbody body;
        BoxCollider shape;
        Action release;
        CrateImpact[] arenaStack;
        DeformableSnow snow;
        const int CrateLayer = 28;
        internal const int CrateMask = 1 << CrateLayer;
        Vector3 lastPrint;
        bool printed, cleared;
        const float CleanupDistance = 45f;
        internal bool Loose => body.useGravity;
        internal bool Dropping { get; private set; }
        internal bool AtRest => body.IsSleeping() ||
            (body.linearVelocity.sqrMagnitude < .0025f && body.angularVelocity.sqrMagnitude < .01f);

        internal void Drop(Vector3 spin)
        {
            Dropping = true;
            snow = null;
            body.isKinematic = false;
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.angularVelocity = spin;
            body.WakeUp();
        }

        void Awake()
        {
            gameObject.layer = CrateLayer;
            shape = GetComponent<BoxCollider>();
            body = GetComponent<Rigidbody>();
        }

        internal void Initialize(Action onHit, bool editing)
        {
            release = onHit;
            ResetPose(transform.position, transform.rotation, editing);
        }

        internal void ResetPose(Vector3 position, Quaternion rotation, bool editing)
        {
            Dropping = false;
            CancelInvoke(nameof(CheckDistance));
            if (cleared)
            {
                cleared = false;
                gameObject.SetActive(true);
            }
            RestoreCrate();
            printed = false;
            snow = null;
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
            if (!editing)
            {
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.Sleep();
            }
        }

        internal static void InitializeStack(CrateImpact[] group)
        {
            foreach (var part in group)
            {
                part.arenaStack = group;
                part.ResetPose(part.transform.position, part.transform.rotation, false);
            }
        }

        internal void Rebind(Action onHit) => release = onHit;

        void TriggerRelease()
        {
            // Delegates are lost during a Play Mode script reload. A detached
            // crate must still fall even when its original owner is unavailable.
            if (release != null) release();
            else if (arenaStack is { Length: > 0 })
            {
                foreach (var part in arenaStack)
                    if (part && !part.Loose) part.Release(null);
            }
            else Release(DeformableSnow.Active);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Dropping || body.isKinematic || !collision.rigidbody || collision.contactCount == 0) return;
            if (collision.rigidbody.TryGetComponent<CrateImpact>(out var other) &&
                (other.Dropping || (!Loose && !other.Loose && collision.relativeVelocity.sqrMagnitude < .01f))) return;
            float powder = !Loose && TryGetComponent<CourtyardPropSnow>(out var cover) ? cover.VisibleDepth : 0f;
            if (!Loose) TriggerRelease();
            if (!Loose) return;

            // Damage depends on the normal speed. PhysX has already resolved the impulse.
            var velocity = collision.relativeVelocity;
            float speed = 0;
            for (int i = 0; i < collision.contactCount; i++)
                speed = Mathf.Max(speed, Mathf.Abs(Vector3.Dot(velocity, collision.GetContact(i).normal)));
            bool intact = !mesh;
            var center = body.worldCenterOfMass;
            if (intact) ApplyDamage(velocity, speed);
            if (!mesh || !collision.rigidbody.TryGetComponent<VehicleController>(out _)) return;

            // Only a fresh fracture owns the whole group. Later contacts affect
            // just the struck board, even if it uses the original crate body.
            SlideOffBumper(collision.rigidbody, speed);
            if (!intact) return;
            foreach (var piece in siblings) piece.SlideOffBumper(collision.rigidbody, speed);

            var motion = Vector3.ProjectOnPlane(collision.rigidbody.linearVelocity, Vector3.up);
            if (powder > 0 && snow)
                snow.ThrowImpactSnow(center, new Vector2(motion.x, motion.z).normalized,
                    Mathf.Min(speed, 9f), powder, .08f, true);
            if (siblings.Length == 3) ScatterSplinters(center, motion);
        }

        void OnCollisionStay(Collision collision)
        {
            if (mesh && collision.rigidbody && collision.rigidbody.TryGetComponent<VehicleController>(out _))
                SlideOffBumper(collision.rigidbody, 0f);
        }

        void SlideOffBumper(Rigidbody car, float impact)
        {
            var travel = Vector3.ProjectOnPlane(car.linearVelocity, Vector3.up);
            float speed = travel.magnitude;
            if (speed < 4f) return;
            var forward = travel / speed;
            var offset = body.worldCenterOfMass - car.worldCenterOfMass;
            if (Vector3.Dot(offset, forward) <= 0f) return;
            var right = Vector3.Cross(Vector3.up, forward);
            float side = Vector3.Dot(offset, right);
            var outward = right * Mathf.Sign(side);
            var v = body.linearVelocity;
            // Redirect a small fraction of the incoming motion. The two sides
            // of a centred split peel apart, a glancing hit favours one edge.
            float spread = Mathf.Min(speed, impact) * Mathf.Lerp(.16f, .24f, Mathf.Abs(side));
            float target = Mathf.Min(5.5f, Mathf.Max(spread, speed * .12f));
            float lateral = Vector3.Dot(v - car.linearVelocity, outward);
            float change = Mathf.Clamp(target - lateral, 0f, target);
            if (impact < 5f) change = Mathf.Min(change, 14f * Time.fixedDeltaTime);
            if (change <= 0f) return;
            body.linearVelocity = v + outward * change;
            body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity +
                Vector3.Cross(Vector3.up, outward) * change, body.maxAngularVelocity);
        }

        internal void ApplyDamage(Vector3 velocity, float speed)
        {
            float kmh = speed * 3.6f;
            if (kmh >= 45f) Split(velocity, kmh >= 70f ? 4 : 2);
            else if (kmh >= 25f && !damaged)
            {
                var crate = GetComponent<MarketCrate>();
                RememberDamage(crate);
                crate.DamageFromImpact();
            }
        }

        internal void Release(DeformableSnow surface)
        {
            if (Application.isPlaying && node == null && !Loose)
                InvokeRepeating(nameof(CheckDistance), 1f, .5f);
            snow = surface;
            body.useGravity = true;
            body.WakeUp();
        }

        void CheckDistance()
        {
            var camera = Camera.main;
            if (!camera || !camera.TryGetComponent<TopDownCamera>(out var follow) || !follow.target) return;
            var player = follow.target.position;
            bool Nearby(CrateImpact part)
            {
                var center = part.body.worldCenterOfMass;
                var delta = center - player;
                delta.y = 0;
                return delta.sqrMagnitude < CleanupDistance * CleanupDistance || follow.SphereReachesView(center, 1f);
            }

            // The original body owns the whole fracture, including sleeping pieces.
            if (Nearby(this)) return;
            if (siblings != null)
                foreach (var piece in siblings)
                    if (piece && piece.node != null && Nearby(piece)) return;

            CancelInvoke(nameof(CheckDistance));
            RestoreCrate();
            cleared = true;
            gameObject.SetActive(false);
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

        void FixedUpdate()
        {
            if (body.isKinematic || body.IsSleeping()) return;
            if (!Loose && (body.linearVelocity.sqrMagnitude > .01f || body.angularVelocity.sqrMagnitude > .01f)) TriggerRelease();
            if (!snow || !snow.isActiveAndEnabled) return;
            var p = body.worldCenterOfMass;
            float depth = snow.SnowSurfaceY(new Vector2(p.x, p.z)) - shape.bounds.min.y;
            if (depth <= .02f) return;
            var v = body.linearVelocity;
            if (v.y <= 0f || v.sqrMagnitude < .25f) PrintOnSnow(snow);
            // Critically damped support from the visible surface, with no spring launch.
            float lift = Mathf.Clamp((depth - .02f) * 230f - v.y * 30f, 0, 60f);
            body.AddForce(Vector3.up * lift - new Vector3(v.x, 0, v.z) * (mesh ? 3f : 5f), ForceMode.Acceleration);
            body.AddTorque(-body.angularVelocity * 4f, ForceMode.Acceleration);
            if (Mathf.Abs(lift - 9.81f) < .6f && v.sqrMagnitude < .0025f && body.angularVelocity.sqrMagnitude < .01f)
                body.Sleep();
        }
    }
}
