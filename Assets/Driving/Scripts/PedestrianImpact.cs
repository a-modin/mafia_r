using UnityEngine;

namespace Driving
{
    // The city walkers and the fixed arena targets share one contact calculation.
    // The caller moves the capsule or turns the current pose into a ragdoll.
    internal struct PedestrianImpact
    {
        internal Rigidbody Body;
        internal VehicleController Car;
        internal Vector3 Point, Normal, Velocity, StepAside;
        internal float Speed, Rollover;
        internal bool YieldOnly;
        internal bool NearBody;
        internal bool Severe => Car && Speed >= 30f / 3.6f;

        internal static bool TryFind(Bounds bounds, ref Collider[] candidates, float vehicleKnockdownSpeed,
            WalkingPlayer walker, out PedestrianImpact hit)
        {
            hit = default;
            var groundVelocity = walker ? walker.GroundVelocity : Vector3.zero;
            // Look ahead one physics step before the controller blocks an approaching body.
            var extents = bounds.extents + Vector3.one * (45f * Time.fixedDeltaTime);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(bounds.center, extents, candidates,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) == candidates.Length)
                System.Array.Resize(ref candidates, candidates.Length * 2);

            for (int i = 0; i < count; i++)
            {
                var shape = candidates[i];
                var body = shape.attachedRigidbody;
                // Reuse the impact broad phase to restore full-rate walking near
                // traffic, other walkers or movable props, before actual contact.
                if (body || (shape is CharacterController && walker && shape != walker.controller))
                    hit.NearBody = true;
                if (!body || shape is WheelCollider) continue;
                bool vehicle = body.TryGetComponent<VehicleController>(out var car);
                if (!vehicle)
                {
                    if (!walker) continue;
                    var other = body.GetComponentInParent<WalkingPlayer>();
                    if (!other || other == walker || !other.IsFallen) continue;
                }
                var axis = bounds.center;
                float radius = bounds.extents.x;
                axis.y = Mathf.Clamp(shape.bounds.center.y, bounds.min.y + radius, bounds.max.y - radius);
                var contact = shape.ClosestPoint(axis);
                var offset = axis - contact;
                float distance = offset.magnitude;
                Vector3 normal;
                if (distance > .0001f) normal = offset / distance;
                else
                {
                    // A fast bumper can cross the capsule axis between two physics ticks.
                    if (!vehicle) continue;
                    var travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).normalized;
                    // An overlapping parked car has no approach direction to raycast along.
                    if (travel == Vector3.zero) continue;
                    float reach = shape.bounds.size.magnitude + radius;
                    if (!shape.Raycast(new Ray(axis + travel * reach, -travel), out var crossing, reach)) continue;
                    contact = crossing.point;
                    normal = crossing.normal;
                }
                var velocity = body.GetPointVelocity(contact);
                if (vehicle) velocity.y = 0;
                float impactSpeed = Vector3.Dot(velocity, normal);
                float closingSpeed = Vector3.Dot(velocity - groundVelocity, normal);
                float threshold = vehicle ? vehicleKnockdownSpeed : walker.knockdownSpeed;
                float reachAhead = closingSpeed * Time.fixedDeltaTime;
                if (vehicle)
                {
                    if (impactSpeed <= 0 || closingSpeed <= 0 ||
                        distance > radius + reachAhead + shape.contactOffset) continue;
                    if (impactSpeed < threshold || closingSpeed < threshold || impactSpeed < velocity.magnitude * .45f)
                    {
                        var outward = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
                        var right = body.rotation * Vector3.right;
                        right.y = 0;
                        float sign = Mathf.Sign(Vector3.Dot(axis - body.worldCenterOfMass, right));
                        float step = Mathf.Clamp(radius + reachAhead + shape.contactOffset - distance, 0, .18f);
                        float sidestep = Mathf.Min(1.6f, impactSpeed) * Time.fixedDeltaTime;
                        hit.YieldOnly = true;
                        hit.StepAside = outward * step + right.normalized * (sign * sidestep);
                        return true;
                    }
                }
                if (impactSpeed < threshold || closingSpeed < threshold || distance > radius + reachAhead) continue;
                // A fast frontal bumper strike catches the legs below the centre of mass.
                float frontal = vehicle ? Mathf.InverseLerp(.45f, .9f, Vector3.Dot(body.rotation * Vector3.forward, normal)) : 0f;
                hit.Body = body;
                hit.Car = car;
                hit.Point = contact;
                hit.Normal = normal;
                hit.Velocity = velocity;
                hit.Speed = Mathf.Min(impactSpeed, closingSpeed);
                hit.Rollover = frontal * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 12f, hit.Speed));
                return true;
            }
            return false;
        }
    }
}
