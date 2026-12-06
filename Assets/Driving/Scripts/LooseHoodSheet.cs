using UnityEngine;

namespace Driving
{
    // Only fitted to a hood whose hinges have already torn free.
    internal sealed class LooseHoodSheet : MonoBehaviour
    {
        Rigidbody body, chassis;
        static PhysicsMaterial slidingMetal;
        PhysicsMaterial groundMaterial;
        float slideSide;
        BoxCollider metal, wheelApproach;
        Collider support;
        Vector3 groundPoint, groundNormal;

        internal void Initialize(Rigidbody lid, BoxCollider shape, Rigidbody donor)
        {
            body = lid;
            metal = shape;
            chassis = donor;
            groundMaterial = metal.sharedMaterial;
            // WheelColliders use suspension rays. Detect the approaching chassis slightly
            // before a tire reaches the folds, while keeping the road collision solid.
            wheelApproach = gameObject.AddComponent<BoxCollider>();
            wheelApproach.isTrigger = true;
            wheelApproach.center = metal.center;
            wheelApproach.size = metal.size + new Vector3(.3f, 1.2f, .3f);
            wheelApproach.enabled = false;
        }

        void OnCollisionEnter(Collision collision) => TrackGround(collision);
        void OnCollisionStay(Collision collision) => TrackGround(collision);

        void TrackGround(Collision collision)
        {
            if (!wheelApproach) return;
            if (chassis && collision.rigidbody == chassis)
            {
                for (int i = 0; i < collision.contactCount; i++)
                {
                    var normal = collision.GetContact(i).normal;
                    if (normal.y < .65f) continue;
                    SlideOffChassis(normal);
                    break;
                }
                return;
            }
            if (collision.rigidbody && !collision.rigidbody.isKinematic) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.normal.y < .65f) continue;
                if (chassis)
                {
                    chassis = null;
                    metal.sharedMaterial = groundMaterial;
                }
                support = collision.collider;
                groundPoint = contact.point;
                groundNormal = contact.normal;
                wheelApproach.enabled = true;
                return;
            }
        }

        void SlideOffChassis(Vector3 normal)
        {
            // A torn, folded panel balances on a narrow edge. Its box collider
            // otherwise rests flat on the chassis box and stays there indefinitely.
            var right = chassis.transform.right;
            var relative = body.linearVelocity - chassis.GetPointVelocity(body.worldCenterOfMass);
            if (slideSide == 0f)
            {
                if (!slidingMetal)
                    slidingMetal = new PhysicsMaterial("Loose hood on bodywork") {
                        staticFriction = .045f, dynamicFriction = .035f,
                        frictionCombine = PhysicsMaterialCombine.Minimum, hideFlags = HideFlags.HideAndDontSave
                    };
                metal.sharedMaterial = slidingMetal;
                float lateral = Vector3.Dot(relative, right);
                float towardsEdge = Vector3.Dot(body.worldCenterOfMass - chassis.worldCenterOfMass, right);
                if (Mathf.Abs(right.y) > .1f) towardsEdge = -right.y;
                if (Mathf.Abs(lateral) > .25f) towardsEdge = lateral;
                slideSide = Mathf.Sign(towardsEdge);
            }
            if (Vector3.ProjectOnPlane(relative, normal).sqrMagnitude > 1.5f * 1.5f) return;
            var tangent = Vector3.ProjectOnPlane(right * slideSide, normal).normalized;
            float missingSpeed = 1.1f - Vector3.Dot(relative, tangent);
            if (missingSpeed > 0f)
                body.AddForce(tangent * Mathf.Min(missingSpeed, 4f * Time.fixedDeltaTime), ForceMode.VelocityChange);
        }

        void OnCollisionExit(Collision collision)
        {
            if (support != collision.collider) return;
            support = null;
            wheelApproach.enabled = false;
        }

        void OnTriggerEnter(Collider other) => TryPress(other);
        void OnTriggerStay(Collider other) => TryPress(other);

        void TryPress(Collider other)
        {
            if (!support || other.isTrigger || !other.attachedRigidbody ||
                !other.attachedRigidbody.TryGetComponent<VehicleController>(out var car)) return;
            foreach (var wheel in car.wheels)
            {
                if (!wheel || !wheel.enabled) continue;
                wheel.GetWorldPose(out var center, out _);
                float reach = wheel.radius * Mathf.Abs(wheel.transform.lossyScale.y) + .15f;
                var travel = Vector3.ProjectOnPlane(car.body.GetPointVelocity(center), groundNormal);
                var ahead = center + Vector3.ClampMagnitude(travel * .12f, .85f);
                if ((metal.ClosestPoint(center) - center).sqrMagnitude > reach * reach &&
                    (metal.ClosestPoint(ahead) - ahead).sqrMagnitude > reach * reach) continue;
                PressFlat();
                return;
            }
        }

        void PressFlat()
        {
            const float thickness = .022f;
            var scale = transform.localScale;
            var oldCenter = body.position + body.rotation * Vector3.Scale(metal.center, scale);
            var up = body.rotation * Vector3.up;
            if (Vector3.Dot(up, groundNormal) < 0f) up = -up;
            var flat = Quaternion.FromToRotation(up, groundNormal) * body.rotation;
            // Keep the lower face on the supporting plane whichever way the hood landed.
            var center = oldCenter + groundNormal * (thickness * .5f - Vector3.Dot(oldCenter - groundPoint, groundNormal));
            scale.y = thickness / Mathf.Max(.001f, metal.size.y);
            transform.localScale = scale;
            body.rotation = flat;
            body.position = center - flat * Vector3.Scale(metal.center, scale);
            metal.contactOffset = .004f;
            wheelApproach.enabled = false;
            support = null;
            body.WakeUp();
            Destroy(wheelApproach);
            wheelApproach = null;
            Destroy(this);
        }
    }
}
