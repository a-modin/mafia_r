using System;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    internal sealed class CrateImpact : MonoBehaviour
    {
        Rigidbody body;
        BoxCollider shape;
        MarketCrate crate;
        int originalBroken, originalMissing;
        bool damaged;
        Action release;
        CrateImpact[] arenaStack;
        DeformableSnow snow;
        const int CrateLayer = 28;
        internal const int CrateMask = 1 << CrateLayer;
        Vector3 lastPrint;
        bool printed, cleared;
        internal bool ManagedByDistricts;
        const float CleanupDistance = 45f;
        internal bool CanBurn => crate && !crate.IsPallet && !Dropping && body && !body.isKinematic && shape.enabled && isActiveAndEnabled;
        internal BoxCollider Shape => shape;
        internal bool Burning => burning && !cleared;
        bool burning;
        internal float Heat, Incoming;
        internal bool Queued;
        const float BurnSeconds = 24f, FadeSeconds = 6f, SmokeSeconds = 7f;
        const float CollapseTime = BurnSeconds - FadeSeconds;
        float burnTime;
        internal GameObject Remains { get; private set; }
        internal bool Smouldering => Remains && burnTime < BurnSeconds + SmokeSeconds;
        internal Bounds FireBounds => Remains
            ? new Bounds(Remains.transform.position + Vector3.up * .04f, new Vector3(.6f, .08f, .4f))
            : shape.bounds;
        internal float Flame => Mathf.SmoothStep(0, 1, burnTime / 3f) *
            Mathf.SmoothStep(0, 1, (BurnSeconds - burnTime) / FadeSeconds);
        internal float Embers => Mathf.SmoothStep(0, 1, (burnTime - BurnSeconds + 3f) / 3f) *
            Mathf.SmoothStep(0, 1, (BurnSeconds + 5f - burnTime) / 5f);
        internal float Visibility => Mathf.SmoothStep(0, 1, (BurnSeconds + SmokeSeconds - burnTime) / 3f);
        internal void Cool(float seconds) => burnTime += seconds;

        internal void Ignite()
        {
            burning = true;
            Heat = burnTime = 0;
            if (TryGetComponent<CourtyardPropSnow>(out var cover)) cover.SetBurning(true);
        }

        internal void Burn(float seconds)
        {
            burnTime += seconds;
            if (burnTime < 16) crate.CharWood(Mathf.Clamp01(.12f + burnTime * .06f));
            var surface = snow ? snow : DeformableSnow.FireSurface(gameObject);
            if (surface && surface.isActiveAndEnabled)
            {
                var bounds = shape.bounds;
                var foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                float melt = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1f, CollapseTime - 1f, burnTime));
                if (surface.MeltUnderCrate(foot, melt))
                {
                    if (!Loose) TriggerRelease();
                    snow = surface;
                    body.WakeUp();
                }
            }
            if (burnTime < CollapseTime) return;
            if (!Loose) TriggerRelease();
            Remains = BurntCrate.LeaveAt(this, surface);
            cleared = true;
            gameObject.SetActive(false);
        }

        void OnDestroy() => RemoveRemains();

        void RemoveRemains()
        {
            if (!Remains) return;
            Remains.SetActive(false);
            Destroy(Remains);
            Remains = null;
        }

        void ResetFire()
        {
            RemoveRemains();
            Heat = Incoming = 0;
            if (!burning) return;
            burning = false;
            if (crate) crate.CharWood(0);
            if (TryGetComponent<CourtyardPropSnow>(out var cover)) cover.SetBurning(false);
        }

        void OnDisable()
        {
            if (!cleared) ResetFire();
        }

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
            if (TryGetComponent(out crate)) crate.EnableLod();
        }

        internal void Initialize(Action onHit, bool editing)
        {
            release = onHit;
            ResetPose(transform.position, transform.rotation, editing);
        }

        internal void ResetPose(Vector3 position, Quaternion rotation, bool editing)
        {
            ResetFire();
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

        internal void HitByBullet()
        {
            if (!Loose) TriggerRelease();
            ApplyDamage(8f);
        }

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
            bool firstContact = !Loose;
            float powder = firstContact && TryGetComponent<CourtyardPropSnow>(out var cover) ? cover.VisibleDepth : 0f;
            if (!Loose) TriggerRelease();
            if (!Loose) return;

            // Damage depends on the normal speed. PhysX has already resolved the impulse.
            var velocity = collision.relativeVelocity;
            float speed = 0;
            for (int i = 0; i < collision.contactCount; i++)
                speed = Mathf.Max(speed, Mathf.Abs(Vector3.Dot(velocity, collision.GetContact(i).normal)));
            ApplyDamage(speed);
            if (!collision.rigidbody.TryGetComponent<VehicleController>(out _)) return;
            SlideOffBumper(collision.rigidbody, speed);
            if (firstContact && powder > 0 && snow && speed * 3.6f >= 45f)
            {
                var motion = collision.rigidbody.linearVelocity;
                snow.ThrowImpactSnow(body.worldCenterOfMass, new Vector2(motion.x, motion.z).normalized,
                    Mathf.Min(speed, 9f), powder, .08f, true);
            }
        }

        void OnCollisionStay(Collision collision)
        {
            if (Loose && !Dropping && collision.rigidbody && collision.rigidbody.TryGetComponent<VehicleController>(out _))
                SlideOffBumper(collision.rigidbody, 0f);
        }

        void SlideOffBumper(Rigidbody car, float impact)
        {
            var travel = Vector3.ProjectOnPlane(car.linearVelocity, Vector3.up);
            float speed = travel.magnitude;
            if (speed < 4f) return;
            // An intact box can catch on a rising bumper or a wheel. Limit only
            // upward separation during vehicle contact, never its horizontal travel.
            var v = body.linearVelocity;
            const float maxLiftSpeed = 6f;
            if (v.y > maxLiftSpeed)
            {
                v.y = maxLiftSpeed;
                body.linearVelocity = v;
            }
            if (!damaged) return;
            var forward = travel / speed;
            var offset = body.worldCenterOfMass - car.worldCenterOfMass;
            if (Vector3.Dot(offset, forward) <= 0f) return;
            var right = Vector3.Cross(Vector3.up, forward);
            float side = Vector3.Dot(offset, right);
            var outward = right * Mathf.Sign(side);
            // Nudge a struck crate towards the nearer edge of the bumper.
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

        internal void ApplyDamage(float speed)
        {
            float kmh = speed * 3.6f;
            if (!crate || kmh < 25f) return;
            // Keep the authored order. Broken and missing boards grow from
            // opposite ends of that order, so a harder hit keeps existing gaps.
            int limit = crate.DamageLimit;
            int target = Mathf.RoundToInt(limit * (kmh >= 70f ? 1f : kmh >= 45f ? .6f : .3f));
            int extra = target - crate.Broken - crate.Missing;
            if (extra <= 0) return;
            if (!damaged)
            {
                originalBroken = crate.Broken;
                originalMissing = crate.Missing;
                damaged = true;
            }
            int broken = Mathf.Clamp((target + 1) / 2, crate.Broken, crate.Broken + extra);
            crate.SetDamage(broken, target - broken);
        }

        void RestoreCrate()
        {
            if (!damaged) return;
            crate.SetDamage(originalBroken, originalMissing);
            damaged = false;
        }

        internal void Release(DeformableSnow surface)
        {
            if (Application.isPlaying && !ManagedByDistricts && !Loose)
                InvokeRepeating(nameof(CheckDistance), 1f, .5f);
            snow = surface;
            body.useGravity = true;
            body.WakeUp();
        }

        void CheckDistance()
        {
            if (Burning) return;
            var camera = Camera.main;
            if (!camera || !camera.TryGetComponent<TopDownCamera>(out var follow) || !follow.target) return;
            var center = body.worldCenterOfMass;
            var delta = center - follow.target.position;
            delta.y = 0;
            if (delta.sqrMagnitude < CleanupDistance * CleanupDistance || follow.SphereReachesView(center, 1f)) return;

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
            float bottom = shape.bounds.min.y;
            float top = Burning && snow.IsStreetGround
                ? snow.StreetStainHeight(new Vector3(p.x, bottom, p.z))
                : snow.SnowSurfaceY(new Vector2(p.x, p.z));
            float depth = top - bottom;
            if (depth <= .02f) return;
            var v = body.linearVelocity;
            if (v.y <= 0f || v.sqrMagnitude < .25f) PrintOnSnow(snow);
            // Critically damped support from the visible surface, with no spring launch.
            float lift = Mathf.Clamp((depth - .02f) * 230f - v.y * 30f, 0, 60f);
            body.AddForce(Vector3.up * lift - new Vector3(v.x, 0, v.z) * 5f, ForceMode.Acceleration);
            body.AddTorque(-body.angularVelocity * 4f, ForceMode.Acceleration);
            if (Mathf.Abs(lift - 9.81f) < .6f && v.sqrMagnitude < .0025f && body.angularVelocity.sqrMagnitude < .01f)
                body.Sleep();
        }
    }
}
