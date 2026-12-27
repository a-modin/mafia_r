using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Unit-scale physics bodies allow imported bones to keep their original scale and hierarchy.
    internal sealed class WalkerRagdoll
    {
        static readonly HumanBodyBones[] requiredBones = {
            Hips, Spine, Head,
            LeftUpperLeg, LeftLowerLeg, LeftFoot, RightUpperLeg, RightLowerLeg, RightFoot,
            LeftUpperArm, LeftLowerArm, LeftHand, RightUpperArm, RightLowerArm, RightHand
        };
        static readonly string[] genericBoneNames = {
            "Hips", "Spine", "Head",
            "Left_UpperLeg", "Left_LowerLeg", "Left_Foot", "Right_UpperLeg", "Right_LowerLeg", "Right_Foot",
            "Left_UpperArm", "Left_LowerArm", "Left_Hand", "Right_UpperArm", "Right_LowerArm", "Right_Hand"
        };

        internal static bool HasSkeleton(Animator animator) => TryBindSkeleton(animator, out _);

        internal static bool TryBindSkeleton(Animator animator, out Transform[] bones)
        {
            bones = null;
            if (!animator) return false;
            var mapped = new Transform[(int)LastBone];
            var hierarchy = animator.isHuman ? null : animator.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < requiredBones.Length; i++)
            {
                Transform bone = null;
                if (animator.isHuman) bone = animator.GetBoneTransform(requiredBones[i]);
                else
                    foreach (var candidate in hierarchy)
                        if (candidate.name == genericBoneNames[i]) { bone = candidate; break; }
                if (!bone) return false;
                mapped[(int)requiredBones[i]] = bone;
            }
            bones = mapped;
            return true;
        }

        static PhysicsMaterial slidingMaterial;
        float slideUntil;
        float bumperTime;
        float initialContactTime;
        // The project-wide limit is shared with wheels and allows nearly eight turns per second.
        const float MaxBodyAngularSpeed = 9f;
        float normalSeparationLimit;
        readonly PhysicsMaterial bodyMaterial;
        readonly GameObject root;
        readonly SnowFootprints footprints;
        readonly List<Part> parts = new();
        struct Part
        {
            public Transform bone;
            public Rigidbody body;
            public CapsuleCollider collider;
            public Quaternion rotationOffset, localRotation;
            public Vector3 previousSnowContact, previousSnowEnd;
            public bool snowContact;
            public Vector3 localPosition;
        }

        // Only a grounded, prone NPC bypasses the normal chassis and tyre solver.
        const int ProneLayer = 29;
        internal const int ProneMask = 1 << ProneLayer;
        internal bool Prone { get; private set; }
        const float MaxImpactLift = 4.15f;
        readonly bool severeNpcStrike;
        float fallTime;
        float lastPass = float.NegativeInfinity;
        static readonly RaycastHit[] supportHits = new RaycastHit[16];

        internal void UpdateProne(float dt)
        {
            fallTime += dt;
            // Reduce shared momentum without damping the relative motion of the limbs.
            if (severeNpcStrike && !Prone && fallTime < 1.5f)
            {
                var velocity = parts[0].body.linearVelocity;
                var change = new Vector3(-velocity.x * dt, -Mathf.Max(0, velocity.y - MaxImpactLift), -velocity.z * dt);
                foreach (var part in parts) part.body.linearVelocity += change;
            }
            if (fallTime < .55f) return;
            var hips = parts[0].body;
            var head = headBody;
            bool low = Mathf.Abs(head.worldCenterOfMass.y - hips.worldCenterOfMass.y) < .42f &&
                Mathf.Abs(hips.linearVelocity.y) < 1.5f;
            if (low && Prone && hips.IsSleeping()) return;
            bool grounded = false;
            if (low)
            {
                int n = Physics.RaycastNonAlloc(hips.worldCenterOfMass, Vector3.down, supportHits,
                    .42f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var hit = supportHits[i];
                    if (hit.rigidbody || hit.normal.y < .5f) continue;
                    grounded = true;
                    break;
                }
            }
            if (Prone == grounded) return;
            Prone = grounded;
            foreach (var part in parts)
            {
                part.body.gameObject.layer = Prone ? ProneLayer : 0;
                if (!severeNpcStrike) continue;
                part.body.linearDamping = Prone ? 9f : 0f;
                // Stop sliding on the hood material as soon as the ground supports the body.
                if (Prone) part.collider.sharedMaterial = bodyMaterial;
            }
        }

        internal bool BeginPass(Vector3 travel)
        {
            bool entering = Time.fixedTime - lastPass > .15f;
            lastPass = Time.fixedTime;
            if (!entering) return false;
            var nudge = Vector3.ClampMagnitude(travel * .18f, .65f);
            foreach (var part in parts) part.body.AddForce(nudge, ForceMode.VelocityChange);
            return true;
        }

        public float Mass { get; private set; }
        public Transform Pelvis => parts[0].body.transform;

        Rigidbody headBody;

        public WalkerRagdoll(WalkingPlayer walker, Vector3 velocity, Vector3 contact, float rollover = 0f, bool severeNpcStrike = false)
            : this(walker, walker.animator, velocity, contact, rollover, severeNpcStrike) { }

        // The idle spectator has a rig but no walking controller or combat AI.
        internal WalkerRagdoll(Component owner, Animator animator, Vector3 velocity, Vector3 contact,
            float rollover = 0f, bool severeNpcStrike = false, bool supportFeet = false)
        {
            this.severeNpcStrike = severeNpcStrike;
            footprints = owner.GetComponent<SnowFootprints>();
            root = new GameObject("Fallen player");
            root.transform.SetParent(owner.transform, false);
            if (TryBindSkeleton(animator, out var bones))
            {
                Transform Bone(HumanBodyBones id) => bones[(int)id];
                var hips = Bone(Hips);
                var spine = Bone(Spine);
                var head = Bone(Head);
                var pelvis = Add(hips, spine.position, null, .14f, 13);
                var torso = Add(spine, head.position, pelvis, .14f, 18);
                headBody = Add(head, head.position + (head.position - hips.position) * .25f, torso, .095f, 5);
                Limb(LeftUpperLeg, LeftLowerLeg, LeftFoot, pelvis, .08f, 8);
                Limb(RightUpperLeg, RightLowerLeg, RightFoot, pelvis, .08f, 8);
                Limb(LeftUpperArm, LeftLowerArm, LeftHand, torso, .055f, 3);
                Limb(RightUpperArm, RightLowerArm, RightHand, torso, .055f, 3);

                void Limb(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end, Rigidbody parent, float radius, float mass)
                {
                    bool leg = upper == LeftUpperLeg || upper == RightUpperLeg;
                    var proximal = Bone(upper);
                    var middle = Bone(lower);
                    var tip = Bone(end);
                    var first = Add(proximal, middle.position, parent, radius, mass);
                    Transform toe = null;
                    if (leg && supportFeet)
                        toe = animator.isHuman ? animator.GetBoneTransform(end == LeftFoot ? LeftToes : RightToes)
                            : tip.Find(end == LeftFoot ? "Left_Toes" : "Right_Toes");
                    float footMass = toe ? 1.1f : 0f;
                    var second = Add(middle, tip.position, null, radius * .8f, mass * .6f - footMass);
                    if (toe) AddFoot(tip, toe, second, footMass, end == LeftFoot);
                    var upperDirection = (middle.position - proximal.position).normalized;
                    var lowerDirection = (tip.position - middle.position).normalized;
                    // A knee folds behind the thigh, an elbow folds in front of the upper arm.
                    var bendAxis = Vector3.Cross(upperDirection, owner.transform.forward * (leg ? -1 : 1));
                    if (bendAxis.sqrMagnitude < .01f)
                        bendAxis = owner.transform.right * (leg ? 1 : -1);
                    var poseAxis = Vector3.Cross(upperDirection, lowerDirection);
                    if (poseAxis.sqrMagnitude > .01f)
                        bendAxis = Vector3.Dot(poseAxis, bendAxis) < 0 ? -poseAxis : poseAxis;
                    bendAxis.Normalize();
                    float flexion = Vector3.SignedAngle(upperDirection, lowerDirection, bendAxis);
                    float maxFlexion = leg ? 135f : 145f;
                    // Unity measures hinge travel from the pose in which the joint was created.
                    var hinge = second.gameObject.AddComponent<HingeJoint>();
                    hinge.axis = second.transform.InverseTransformDirection(bendAxis);
                    hinge.connectedBody = first;
                    hinge.limits = new JointLimits { min = -flexion, max = Mathf.Min(179f, maxFlexion - flexion) };
                    hinge.useLimits = true;
                    // Zero is the pose at impact. A light spring resists flailing without locking the limb.
                    hinge.spring = new JointSpring { spring = leg ? .12f : .025f, damper = leg ? .06f : .012f, targetPosition = 0f };
                    hinge.useSpring = true;
                }
            }
            else if (owner is WalkingPlayer walker)
            {
                // The scene builder's block character uses pivots in place of a humanoid avatar.
                var torsoBone = walker.visual.Find("Torso");
                var torso = Add(torsoBone, torsoBone.position + walker.transform.up * .28f, null, .16f, 24);
                var head = walker.visual.Find("Head");
                headBody = Add(head, head.position + walker.transform.up * .12f, torso, .14f, 5);
                foreach (var leg in walker.legs) Add(leg, leg.position - leg.up * .72f, torso, .09f, 10);
                foreach (var arm in walker.arms) Add(arm, arm.position - arm.up * .51f, torso, .07f, 4);
            }

            RegisterContacts(true);
            Physics.SyncTransforms();
            Rigidbody nearest = null;
            float distance = float.PositiveInfinity;
            var translation = velocity * Mathf.Lerp(.65f, .22f, rollover);
            var playground = owner.GetComponentInParent<PlaygroundPopulation>();
            var contactMaterial = playground ? playground.BodyMaterial : null;
            bodyMaterial = contactMaterial;
            float lift = severeNpcStrike ? Mathf.Min(MaxImpactLift, velocity.magnitude * .34f)
                : Mathf.Min(5.7f, velocity.magnitude * .42f);
            translation.y += lift * rollover;
            if (playground && rollover > 0)
            {
                // During the initial leg sweep the vertical bumper face must let the body rise.
                contactMaterial = playground.BumperMaterial;
                bumperTime = .22f;
            }
            if (!contactMaterial && rollover > 0)
            {
                if (!slidingMaterial)
                    slidingMaterial = new PhysicsMaterial("Ragdoll on bodywork")
                    {
                        staticFriction = .04f, dynamicFriction = .025f,
                        frictionCombine = PhysicsMaterialCombine.Minimum,
                        hideFlags = HideFlags.HideAndDontSave
                    };
                contactMaterial = slidingMaterial;
                slideUntil = Time.time + 1.5f;
            }
            var spin = Vector3.Cross(velocity.normalized, Vector3.up) * (Mathf.Min(5.5f, velocity.magnitude * .40f) * rollover);
            var pivot = parts[0].body.worldCenterOfMass;
            normalSeparationLimit = parts[0].body.maxDepenetrationVelocity;
            initialContactTime = rollover < 1f && velocity.sqrMagnitude > 0f ? 1.1f : 0f;
            foreach (var part in parts)
            {
                if (initialContactTime > 0f)
                {
                    // Keep the solver from ejecting or spinning overlapping limbs on a gentle hit.
                    part.body.maxAngularVelocity = Mathf.Lerp(1.4f, MaxBodyAngularSpeed, rollover);
                    part.body.maxDepenetrationVelocity = Mathf.Lerp(1f, normalSeparationLimit, rollover);
                }
                // Start the linked bodies rotating together so the legs lead and the torso rolls back.
                part.body.linearVelocity = translation + Vector3.Cross(spin, part.body.worldCenterOfMass - pivot);
                part.body.angularVelocity = spin;
                if (contactMaterial) part.collider.sharedMaterial = contactMaterial;
                float d = (part.body.worldCenterOfMass - contact).sqrMagnitude;
                if (d < distance) { nearest = part.body; distance = d; }
            }
            if (animator && animator.TryGetComponent<LooseHat>(out var hat)) hat.Drop(velocity);
            // At low speeds the bumper itself tips the legs. An extra off-centre kick
            // on a small limb can spin the whole chain before the first contact is solved.
            if (rollover > 0f)
                nearest.AddForceAtPosition(velocity * (.35f * rollover * nearest.mass), contact, ForceMode.Impulse);
        }

        internal void ShotImpulse(Vector3 point, Vector3 direction)
        {
            var closest = parts[0].body;
            foreach (var part in parts)
                if ((part.body.worldCenterOfMass - point).sqrMagnitude < (closest.worldCenterOfMass - point).sqrMagnitude)
                    closest = part.body;
            closest.AddForceAtPosition(direction * 3f, point, ForceMode.Impulse);
        }

        void AddFoot(Transform ankle, Transform toe, Rigidbody shin, float mass, bool left)
        {
            // The ankle is the joint pivot, not the bottom of the shoe. Run the
            // capsule along the sole in the pose at impact, including lifted feet.
            Vector3 down = ankle.position - shin.position;
            Vector3 heel = ankle.position + down * .12f;
            Vector3 front = toe.position + (toe.position - ankle.position) * .15f - down * .11f;
            // The ball joint lies toward the big toe. Centre the rounded toe cap over the shoe.
            Vector3 right = Vector3.Cross(front - heel, down).normalized;
            front += right * (down.magnitude * (left ? -.035f : .035f));
            heel -= (front - heel) * .16f;
            Vector3 sole = front - heel;
            float radius = down.magnitude * .205f;
            var body = Add(ankle, ankle.position + sole, shin, radius, mass);
            var shape = body.GetComponent<CapsuleCollider>();
            shape.center = Quaternion.Inverse(body.rotation) * ((front + heel) * .5f - ankle.position);
            shape.height = sole.magnitude + 2f * radius;
            var joint = body.GetComponent<CharacterJoint>();
            if (right != Vector3.zero)
                joint.swingAxis = Quaternion.Inverse(body.rotation) * Vector3.Cross(sole, down).normalized;
            joint.lowTwistLimit = new SoftJointLimit { limit = -12f };
            joint.highTwistLimit = new SoftJointLimit { limit = 12f };
            joint.swing1Limit = new SoftJointLimit { limit = 32f };
            joint.swing2Limit = new SoftJointLimit { limit = 14f };
        }

        Rigidbody Add(Transform bone, Vector3 end, Rigidbody parent, float radius, float mass)
        {
            var segment = end - bone.position;
            var part = new GameObject(bone.name);
            part.transform.SetParent(root.transform, false);
            var rotation = Quaternion.FromToRotation(Vector3.up, segment.normalized);
            part.transform.SetPositionAndRotation(bone.position, rotation);
            var shape = part.AddComponent<CapsuleCollider>();
            shape.center = Vector3.up * (segment.magnitude * .5f);
            shape.radius = radius;
            shape.height = Mathf.Max(radius * 2, segment.magnitude);
            var body = part.AddComponent<Rigidbody>();
            body.mass = mass;
            body.angularDamping = .45f;
            body.maxAngularVelocity = MaxBodyAngularSpeed;
            Mass += mass;
            body.solverIterations = 16;
            body.solverVelocityIterations = 4;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (parent)
            {
                var joint = part.AddComponent<CharacterJoint>();
                // The capsule's local Y follows the limb; limit twisting around its long axis.
                joint.axis = Vector3.up;
                joint.swingAxis = Vector3.right;
                joint.connectedBody = parent;
                joint.enableProjection = true;
                joint.lowTwistLimit = new SoftJointLimit { limit = -32 };
                joint.highTwistLimit = new SoftJointLimit { limit = 32 };
                joint.swing1Limit = new SoftJointLimit { limit = 60 };
                joint.swing2Limit = new SoftJointLimit { limit = 37 };
            }
            parts.Add(new Part { bone = bone, body = body, collider = shape, localRotation = bone.localRotation,
                localPosition = bone.localPosition, rotationOffset = Quaternion.Inverse(rotation) * bone.rotation });
            return body;
        }

        Collider[] cabin;
        float cabinClearanceTime;

        internal void LaunchThroughWindshield(VehicleController car, Vector3 velocity)
        {
            // Keep the launch in the car's forward vertical plane, even during a skid or body roll.
            var forward = car.transform.forward;
            var pivot = Pelvis.position;
            var spin = Vector3.Cross(Vector3.up, forward).normalized * 2.5f;
            var launch = forward * (Vector3.Dot(velocity, forward) * .9f) + Vector3.up * 4.5f;
            cabin = car.GetComponentsInChildren<Collider>();
            cabinClearanceTime = .16f;
            IgnoreCabin(true);
            foreach (var part in parts)
            {
                part.body.linearVelocity = launch + Vector3.Cross(spin, part.body.worldCenterOfMass - pivot);
                part.body.angularVelocity = spin;
            }
        }

        void IgnoreCabin(bool ignore)
        {
            foreach (var shape in cabin)
                if (shape && shape.enabled && !shape.isTrigger)
                    foreach (var part in parts) Physics.IgnoreCollision(part.collider, shape, ignore);
        }

        public void AdvanceBumperContact(float dt)
        {
            if (cabin != null && (cabinClearanceTime -= dt) <= 0f)
            {
                IgnoreCabin(false);
                cabin = null;
            }
            PressSnow();
            if (initialContactTime > 0f)
            {
                initialContactTime -= dt;
                if (initialContactTime <= 0f)
                    foreach (var part in parts)
                    {
                        part.body.maxAngularVelocity = MaxBodyAngularSpeed;
                        part.body.maxDepenetrationVelocity = normalSeparationLimit;
                    }
            }
            if (bumperTime <= 0) return;
            bumperTime -= dt;
            if (bumperTime <= 0)
                foreach (var part in parts) part.collider.sharedMaterial = bodyMaterial;
        }

        void PressSnow()
        {
            var snow = footprints ? footprints.Ground : DeformableSnow.Active;
            if (!snow) return;
            if (snow.IsStreetGround)
            {
                if (snow.HasStreetSnow) PressStreetSnow(snow);
                return;
            }
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                var bounds = part.collider.bounds;
                var centre = bounds.center;
                var ground = new Vector3(centre.x, DeformableSnow.BaseHeight(centre.x, centre.z), centre.z);
                bool covered = DeformableSnow.Covers(ground);
                float surface = covered ? snow.SnowSurfaceY(new Vector2(centre.x, centre.z)) : ground.y;
                bool touching = covered && bounds.min.y <= surface + .12f && bounds.max.y >= surface - .25f;
                if (touching)
                {
                    float travel = Vector3.Distance(part.previousSnowContact, ground);
                    if (!part.snowContact || travel >= .04f)
                    {
                        var start = part.snowContact && travel < 1f ? part.previousSnowContact : ground;
                        float width = Mathf.Clamp(part.collider.radius * 3.2f, .22f, .52f);
                        var pressed = new Vector3(centre.x, bounds.min.y, centre.z);
                        var previous = part.snowContact && travel < 1f ?
                            new Vector3(start.x, bounds.min.y, start.z) : pressed;
                        snow.PressLegPath(previous, pressed, Mathf.Max(.85f, bounds.size.y * .5f),
                            width * .5f, .004f, .012f, .004f);
                        part.previousSnowContact = ground;
                    }
                }
                part.snowContact = touching;
                parts[i] = part;
            }
        }

        void PressStreetSnow(DeformableSnow snow)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.snowContact && part.body.IsSleeping()) continue;
                // Follow the underside of the whole capsule. Both ends move during
                // a roll, even if the centre stays at the same spot on the map.
                var shape = part.collider;
                float radius = shape.radius;
                var axis = part.body.rotation * Vector3.up;
                var centre = part.body.position + part.body.rotation * shape.center - Vector3.up * radius;
                var half = axis * Mathf.Max(0, shape.height * .5f - radius);
                var a = centre - half;
                var b = centre + half;
                float travel = Mathf.Max((a - part.previousSnowContact).sqrMagnitude,
                    (b - part.previousSnowEnd).sqrMagnitude);
                if (part.snowContact && travel < .025f * .025f) continue;
                // A nearly vertical segment projects to a point. Sample the low
                // end there, regardless of which way the limb is pointing.
                float width = Mathf.Clamp(radius * 1.6f, .08f, .25f);
                if (half.x * half.x + half.z * half.z < width * width * .0625f)
                {
                    var low = a.y < b.y ? a : b;
                    snow.PressLegPath(low, low, 1f, width, .004f, .012f, .004f);
                }
                else snow.PressLegPath(a, b, 1f, width, .004f, .012f, .004f);
                if (part.snowContact && travel > width * width && travel < 1f)
                {
                    var previous = (part.previousSnowContact + part.previousSnowEnd) * .5f;
                    snow.PressLegPath(previous, centre, 1f, width, .004f, .012f, .004f);
                }
                part.previousSnowContact = a;
                part.previousSnowEnd = b;
                part.snowContact = true;
                parts[i] = part;
            }
        }

        public bool IsSettled()
        {
            foreach (var part in parts)
                if (part.body.linearVelocity.sqrMagnitude > .16f || part.body.angularVelocity.sqrMagnitude > 2.25f)
                    return false;
            return true;
        }

        public void ApplyPose()
        {
            if (slideUntil > 0 && Time.time >= slideUntil)
            {
                foreach (var part in parts) part.collider.sharedMaterial = null;
                slideUntil = 0;
            }
            foreach (var part in parts)
                part.bone.SetPositionAndRotation(part.body.transform.position, part.body.transform.rotation * part.rotationOffset);
        }

        internal void FreezePose()
        {
            ApplyPose();
            root.SetActive(false);
        }

        internal void RegisterContacts(bool active)
        {
            foreach (var part in parts) VehicleController.PedestrianContact(part.collider, active, false);
        }

        public void Restore()
        {
            RegisterContacts(false);
            root.SetActive(false);
            foreach (var part in parts)
                part.bone.SetLocalPositionAndRotation(part.localPosition, part.localRotation);
            if (Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
        }
    }
}
