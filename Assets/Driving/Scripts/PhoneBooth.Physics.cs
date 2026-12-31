using UnityEngine;

namespace Driving
{
    public sealed partial class PhoneBooth
    {
        Rigidbody foundation, leaf;
        HingeJoint joint;
        Vector3 pivot;
        bool driving;
        float driveUntil;
        int pushFrame = -1;
        CourtyardPropSnow snow;
        float weatherDepth;
        bool snowShed;
        bool FreeDoor => leaf && !leaf.isKinematic && !InViewer;
        float Swing => Mathf.DeltaAngle(0, hinge.localEulerAngles.y);

        void Awake()
        {
            if (Application.isPlaying) PreparePhysics();
        }

        // Include the ballast under the floor / in the pedestal. Keep gravity and
        // all rotation axes free so the bumper's contact height determines tipping.
        internal Rigidbody PreparePhysics()
        {
            if (foundation) return foundation;
            foundation = gameObject.AddComponent<Rigidbody>();
            foundation.mass = HasDoor ? 1350f : 1050f;
            foundation.linearDamping = .95f;
            foundation.angularDamping = 1.15f;
            foundation.solverIterations = 12;
            foundation.maxDepenetrationVelocity = 3;
            foundation.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (hinge)
            {
                pivot = hinge.localPosition;
                leaf = hinge.gameObject.AddComponent<Rigidbody>();
                leaf.mass = 36f;
                leaf.angularDamping = 3.6f;
                leaf.maxAngularVelocity = 5f;
                leaf.solverIterations = 16;
                leaf.solverVelocityIterations = 5;
                leaf.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                joint = hinge.gameObject.AddComponent<HingeJoint>();
                joint.autoConfigureConnectedAnchor = false;
                joint.connectedBody = foundation;
                joint.axis = Vector3.up;
                joint.anchor = Vector3.up * 1.13f;
                joint.connectedAnchor = pivot + joint.anchor;
                // Zero is the closed stop on the frame. Negative angles swing out.
                // Engage the limit one physics step ahead (5 rad/s at 50 Hz).
                joint.limits = new JointLimits { min = -104, max = 0, contactDistance = 6 };
                joint.useLimits = true;
                leaf.Sleep();
            }
            foundation.centerOfMass = HasDoor ? new Vector3(0,.69f,-.03f) : new Vector3(0,.8f,-.27f);
            foundation.Sleep();
            return foundation;
        }

        internal void SetEditing(bool locked, float opening)
        {
            foundation.isKinematic = locked;
            if (locked && snowShed)
            {
                snowShed = false;
                snow.SetDepth(weatherDepth);
            }
            if (leaf)
            {
                leaf.isKinematic = locked;
                ApplyOpening(opening);
            }
            if (!locked) foundation.Sleep();
        }

        internal void SetSnow(CourtyardPropSnow cover, float depth)
        {
            snow = cover;
            weatherDepth = depth;
            snow.SetDepth(snowShed ? 0f : depth);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!snow || snow.VisibleDepth <= 0 || foundation.isKinematic) return;
            // Friction and the vertical impulse of landing on the pavement
            // must not dislodge the cap each time a map loads.
            Vector3 kick = Vector3.ProjectOnPlane(collision.impulse, Vector3.up) / foundation.mass;
            if (kick.sqrMagnitude > 2f * 2f)
                ShedSnow(-kick, Mathf.InverseLerp(2f, 6f, kick.magnitude));
        }

        void OnCollisionStay()
        {
            if (snow && snow.VisibleDepth > 0 && !foundation.isKinematic && transform.up.y < .82f)
                ShedSnow(Vector3.ProjectOnPlane(Vector3.down, transform.up), .5f);
        }

        void ShedSnow(Vector3 direction, float strength)
        {
            var cap = (MeshRenderer)snow.CoverRenderer;
            LampSnowClump.Release(cap.GetComponent<MeshFilter>(), cap, direction, strength);
            snowShed = true;
            snow.SetDepth(0);
        }

        void AlignLeaf()
        {
            if (!leaf) return;
            driving = joint.useSpring = false;
            hinge.localPosition = pivot;
            leaf.position = transform.TransformPoint(pivot);
            leaf.rotation = transform.rotation * hinge.localRotation;
            if (leaf.isKinematic) return;
            leaf.linearVelocity = leaf.angularVelocity = Vector3.zero;
            leaf.Sleep();
        }

        // A click briefly powers the hinge. Do not prescribe a rotation while
        // the physics solver is resolving contact with a pedestrian or bumper.
        void DriveDoor()
        {
            joint.spring = new JointSpring { targetPosition = -104f * Opening, spring = 560f, damper = 100f };
            driving = joint.useSpring = true;
            driveUntil = Time.time + 1.15f;
            leaf.WakeUp();
        }

        void FixedUpdate()
        {
            if (!FreeDoor || WorldAtmosphere.PhysicsOff) return;
            if (driving && Time.time >= driveUntil)
            {
                driving = joint.useSpring = false;
                travel = 1;
            }
        }

        internal void PushDoor(ControllerColliderHit hit)
        {
            if (!FreeDoor || hit.rigidbody != leaf || pushFrame == Time.frameCount) return;
            var inward = Vector3.ProjectOnPlane(-hit.normal, transform.up).normalized;
            float approach = Vector3.Dot(hit.moveDirection, inward);
            if (approach <= .01f || Mathf.Abs(hit.normal.y) > .75f) return;
            pushFrame = Time.frameCount;
            driving = joint.useSpring = false;
            travel = 1;
            // Multiple edges of the same panel can report the same stride.
            float impulse = Mathf.Min(hit.moveLength * approach * 140f, 230f * Time.deltaTime);
            leaf.AddForceAtPosition(inward * impulse, hit.point, ForceMode.Impulse);
        }
    }
}
