using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleController
    {
        BoxCollider chassisBox, trailerBox;
        static readonly Collider[] crateContacts = new Collider[96];

        void ProtectCrates()
        {
            Sweep(body, ref chassisBox);
            if (articulatedBus && articulatedBus.trailer) Sweep(articulatedBus.trailer, ref trailerBox);
        }

        // Extend just the chassis footprint to the ground for crates. A physical
        // skid plate would interfere with tyres, kerbs and pedestrian collisions.
        static void Sweep(Rigidbody car, ref BoxCollider box)
        {
            if (!box)
            {
                float longest = 0;
                foreach (var candidate in car.GetComponentsInChildren<BoxCollider>())
                {
                    if (candidate.isTrigger || candidate.attachedRigidbody != car) continue;
                    float length = candidate.size.z * Mathf.Abs(candidate.transform.lossyScale.z);
                    if (length <= longest) continue;
                    longest = length;
                    box = candidate;
                }
                if (!box) return;
            }
            var center = box.transform.TransformPoint(box.center);
            var yaw = Quaternion.Euler(0, car.rotation.eulerAngles.y, 0);
            var half = Vector3.Scale(box.size, box.transform.lossyScale) * .5f;
            // Lower the bottom without raising the bumper into the upper crates.
            center.y -= .35f;
            half.y += .35f;
            var delta = car.linearVelocity * Time.fixedDeltaTime;
            var local = Quaternion.Inverse(yaw) * delta;
            var reach = half + new Vector3(Mathf.Abs(local.x), 0, Mathf.Abs(local.z)) * .5f + Vector3.one * .21f;
            int n = Physics.OverlapBoxNonAlloc(center + delta * .5f, reach, crateContacts, yaw, CrateImpact.CrateMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (crateContacts[i].TryGetComponent<CrateImpact>(out var crate))
                    crate.KeepOutside(car, center, half, yaw);
        }
    }

    internal sealed partial class CrateImpact
    {
        Rigidbody pushingCar;
        float lastPush, pushStart, slideSide;

        internal void KeepOutside(Rigidbody car, Vector3 center, Vector3 half, Quaternion yaw)
        {
            if (body.isKinematic || !isActiveAndEnabled) return;
            var p = body.worldCenterOfMass;
            var inverse = Quaternion.Inverse(yaw);
            var offset = inverse * (p - center);
            var radius = shape.bounds.extents;
            if (Mathf.Abs(offset.y) > half.y + radius.y) return;
            float dt = Time.fixedDeltaTime;
            var v = car.GetPointVelocity(p);
            var relative = inverse * (v - body.linearVelocity);
            // Project the rotating crate on the car axes, including its lowest
            // corners. Reject a near miss on the other axis before applying force.
            var rotation = Quaternion.Inverse(body.rotation) * yaw;
            float Radius(Vector3 axis)
            {
                var a = rotation * axis;
                return .5f * Vector3.Dot(new Vector3(Mathf.Abs(a.x), Mathf.Abs(a.y), Mathf.Abs(a.z)), shape.size);
            }
            float dx = Mathf.Abs(offset.x) - half.x - Radius(Vector3.right);
            float dz = Mathf.Abs(offset.z) - half.z - Radius(Vector3.forward);
            float sx = Mathf.Sign(offset.x), sz = Mathf.Sign(offset.z);
            if (dx > Mathf.Max(0, relative.x * sx * dt) + .025f ||
                dz > Mathf.Max(0, relative.z * sz * dt) + .025f) return;
            bool end = dz >= dx;
            float gap = end ? dz : dx;
            var normal = yaw * (end ? Vector3.forward * sz : Vector3.right * sx);
            float speed = Vector3.Dot(v - body.linearVelocity, normal);
            // A loose board gets one glancing kick per pass. Do not pin it to
            // the bumper or transfer the impulse back into the suspension.
            if (mesh && (landed || pushingCar == car))
            {
                bool samePass = pushingCar == car && Time.fixedTime - lastPush < .45f;
                if (!samePass && speed > .1f && Vector3.Dot(v, normal) > .1f)
                {
                    pushingCar = car;
                    lastHit = Time.fixedTime;
                    Launch(normal * (.62f * speed), body.linearVelocity, end ? sx * sz * .6f : 0f);
                }
                if (pushingCar == car) lastPush = Time.fixedTime;
                return;
            }
            if (!Loose && gap < 0 && speed <= .1f) release(normal * .15f);
            bool sliding = end && !mesh && (speed > 0 || gap < .01f) && speed < 5f &&
                SlideAlongBumper(car, yaw * Vector3.right, offset.x, sz, Vector3.Dot(v, normal));
            if (speed > .1f && !sliding)
            {
                bool intact = !mesh;
                var approach = v - body.linearVelocity;
                if (end && intact)
                {
                    // Bias the impulse toward the nearer edge. For a centred
                    // hit, use the crate layout to break symmetry consistently.
                    float side = sx;
                    if (Mathf.Abs(offset.x) < .04f)
                        side = (GetComponent<MarketCrate>().LayoutSeed & 1) == 0 ? 1f : -1f;
                    float spread = Mathf.Lerp(.11f, .16f, Mathf.Abs(offset.x) / half.x);
                    approach += yaw * Vector3.right * (side * spread * speed);
                    slideSide = side;
                }
                Hit(approach, normal, body.linearVelocity);
                if (intact && siblings != null)
                {
                    foreach (var piece in siblings) piece.KeepOutside(car, center, half, yaw);
                    KeepOutside(car, center, half, yaw);
                    return;
                }
            }
            if (!Loose) return;
            // Resolve penetration only along the contact normal.
            float closing = Vector3.Dot(v - body.linearVelocity, normal);
            float allowed = Mathf.Max(-body.maxDepenetrationVelocity, (gap - .01f) / dt);
            if (closing > allowed)
                body.linearVelocity += normal * (closing - allowed);
        }

        bool SlideAlongBumper(Rigidbody car, Vector3 right, float offset, float end, float speed)
        {
            if (speed <= .05f) return false;
            float now = Time.fixedTime;
            float across = Vector3.Dot(body.linearVelocity, right);
            // A tumbling box briefly separates from the bumper between taps.
            if (car != pushingCar || now - lastPush > .45f)
            {
                pushingCar = car;
                pushStart = now;
                slideSide = Mathf.Sign(across);
            }
            // Follow the closer edge, with a dead zone so tiny changes of yaw
            // at the centre cannot reverse the box on every tap.
            if (Mathf.Abs(offset) > .06f) slideSide = Mathf.Sign(offset);
            lastPush = now;
            if (!Loose || now == pushStart) return false;

            // Only sustained pressure turns a box. Ramp up slip as it pivots,
            // without moving its position or applying forces to the vehicle.
            float turn = Mathf.Clamp01((now - pushStart) / .32f);
            float slip = Mathf.Min(speed * .55f, 3f) * turn;
            float delta = Mathf.Clamp(slip - across * slideSide, 0, 24f * Time.fixedDeltaTime);
            body.linearVelocity += right * (slideSide * delta);
            var spin = body.angularVelocity;
            spin.y = Mathf.MoveTowards(spin.y, slideSide * end * Mathf.Min(3f, slip * 2f), 30f * Time.fixedDeltaTime);
            body.angularVelocity = spin;
            return true;
        }
    }
}
