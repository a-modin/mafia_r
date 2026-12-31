using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // After locomotion, fighting and street idles, before the next mesh trace and wound projection.
    [DefaultExecutionOrder(90), DisallowMultipleComponent]
    internal sealed class ShotReaction : MonoBehaviour
    {
        internal enum Zone { Head, Chest, Abdomen, LeftArm, RightArm, LeftLeg, RightLeg }
        struct Flinch
        {
            internal Zone zone;
            internal float age, twist;
            internal Vector3 direction;
        }

        const float Duration = .44f;
        readonly Flinch[] impacts = new Flinch[3];
        int count;
        Animator rig;
        Transform[] bones;
        WalkingPlayer walker;
        int spectatorHP = WalkingPlayer.DefaultHealth;
        WalkerRagdoll spectatorFall;
        float slump;
        HeroPunch recovery;
        internal Animator Rig => rig;
        internal bool Dead => walker ? walker.IsDead : spectatorHP == 0;
        internal float Health => walker ? walker.HealthFraction : (float)spectatorHP / WalkingPlayer.DefaultHealth;
        internal Transform HeadBone => bones?[(int)Head];
        internal Zone LastZone { get; private set; }

        internal static ShotReaction Bind(Component target, Animator animator)
        {
            if (!target || !animator) return null;
            if (!target.TryGetComponent<ShotReaction>(out var reaction) || !reaction.rig)
            {
                if (!WalkerRagdoll.TryBindSkeleton(animator, out var joints)) return null;
                if (!reaction) reaction = target.gameObject.AddComponent<ShotReaction>();
                reaction.rig = animator;
                reaction.bones = joints;
                reaction.walker = target.GetComponent<WalkingPlayer>();
                reaction.enabled = false;
            }
            return reaction;
        }

        internal static ShotReaction Hit(Component target, Animator animator, WalkingPlayer shooter,
            Vector3 point, Vector3 direction, bool first)
        {
            var reaction = Bind(target, animator);
            if (reaction && !reaction.Dead) reaction.Receive(shooter, point, direction, first);
            return reaction;
        }

        // All impacts on a stationary target share one health pool and ragdoll.
        internal void TakeStrike(WalkingPlayer attacker, Vector3 point, bool headHit)
        {
            if (walker || Dead) return;
            LastZone = headHit ? Zone.Head : Zone.Chest;
            var direction = attacker.transform.forward;
            HurtSpectator(attacker.StrikeDamage, point, direction, shot: false);
            if (Dead) return;
            if (headHit && rig.TryGetComponent<LooseHat>(out var hat)) hat.Drop(direction);
            recovery ??= new HeroPunch(rig, null) { RecoveryOnly = true };
            recovery.Interrupt(direction, point, kicked: attacker.IsKicking);
            enabled = true;
        }

        void HurtSpectator(int damage, Vector3 point, Vector3 direction, bool shot)
        {
            spectatorHP = Mathf.Max(0, spectatorHP - damage);
            if (spectatorHP > 0) return;
            // The frozen driving pose rides with the car. A free ragdoll would
            // collide with the enclosing chassis and push the vehicle around.
            if (GetComponentInParent<VehicleController>() is { } car && car.DriverTarget == this)
            {
                // A seated driver skips the ragdoll that normally releases headwear.
                if (rig.TryGetComponent<LooseHat>(out var hat)) hat.Drop(direction);
                return;
            }
            Fall(direction * (shot ? .65f : 2.1f), point);
            if (shot) spectatorFall.ShotImpulse(point, direction);
        }

        internal void TakeVehicleHit(PedestrianImpact hit)
        {
            if (walker || Dead) return;
            spectatorHP = 0;
            Fall(hit.Velocity, hit.Point, hit.Rollover, hit.Severe);
            hit.Car.PedestrianImpulse(hit.Body, spectatorFall.Mass, hit.Speed, 1f);
        }

        void Fall(Vector3 velocity, Vector3 point, float rollover = 0f, bool severe = false)
        {
            if (TryGetComponent<Collider>(out var capsule)) capsule.enabled = false;
            count = savedCount = 0;
            rig.enabled = false;
            spectatorFall = new WalkerRagdoll(this, rig, velocity, point, rollover, severe, supportFeet: true);
            if (TryGetComponent<OpponentPistol>(out var pistol)) pistol.Drop();
            recovery = null;
            enabled = true;
        }

        Vector3 At(HumanBodyBones id) => bones[(int)id].position;

        // Classify an actual surface contact against the animated skeleton. A raised
        // forearm, for example, can be at face height without being a head hit.
        Zone Locate(Vector3 p)
        {
            Vector3 shoulders = (At(LeftUpperArm) + At(RightUpperArm)) * .5f;
            Vector3 up = (shoulders - At(Hips)).normalized;
            float scale = Vector3.Distance(At(LeftUpperLeg), At(LeftLowerLeg)) / .45f;
            var neck = rig.isHuman ? rig.GetBoneTransform(Neck) : null;
            Vector3 axis = neck ? (At(Head) - neck.position).normalized : up;
            Vector3 head = At(Head) + axis * (.075f * scale);
            var chest = rig.isHuman ? rig.GetBoneTransform(Chest) : null;
            var divider = chest ? Vector3.Lerp(At(Spine), chest.position, .65f) : Vector3.Lerp(At(Hips), shoulders, .45f);
            var zone = Vector3.Dot(p - divider, up) < 0f
                ? Zone.Abdomen : Zone.Chest;
            float best = float.PositiveInfinity;
            void Segment(Vector3 a, Vector3 b, float radius, Zone candidate)
            {
                var ab = b - a;
                var closest = a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(.000001f, ab.sqrMagnitude));
                float score = (p - closest).sqrMagnitude / (radius * radius);
                if (score >= best) return;
                best = score;
                zone = candidate;
            }
            Segment(At(Hips), shoulders, .19f, zone);
            Segment(At(LeftUpperArm), At(LeftLowerArm), .085f, Zone.LeftArm);
            Segment(At(LeftLowerArm), At(LeftHand), .072f, Zone.LeftArm);
            Segment(At(RightUpperArm), At(RightLowerArm), .085f, Zone.RightArm);
            Segment(At(RightLowerArm), At(RightHand), .072f, Zone.RightArm);
            Segment(At(LeftUpperLeg), At(LeftLowerLeg), .115f, Zone.LeftLeg);
            Segment(At(LeftLowerLeg), At(LeftFoot), .085f, Zone.LeftLeg);
            Segment(At(RightUpperLeg), At(RightLowerLeg), .115f, Zone.RightLeg);
            Segment(At(RightLowerLeg), At(RightFoot), .085f, Zone.RightLeg);
            if (Vector3.Dot(p - At(Head), axis) >= -.045f * scale)
                Segment(At(Head), head + axis * (.07f * scale), .135f, Zone.Head);
            return zone;
        }

        void Receive(WalkingPlayer shooter, Vector3 point, Vector3 direction, bool first)
        {
            var zone = Locate(point);
            // Separate skin crossings of one round cost HP once. A later head contact is still lethal.
            if (!first && zone != Zone.Head) return;
            LastZone = zone;
            int damage = zone switch {
                Zone.Head => walker ? walker.MaxHealth : WalkingPlayer.DefaultHealth,
                Zone.Chest or Zone.Abdomen => 3,
                _ => 2
            };
            if (walker)
            {
                if (!walker.IsWalking || walker.IsDead) return;
                walker.TakeShot(shooter, damage, point, direction);
            }
            else HurtSpectator(damage, point, direction, shot: true);
            if (Dead)
            {
                count = savedCount = 0;
                System.Array.Clear(touched, 0, touched.Length);
                enabled = !walker;
                return;
            }

            var push = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (push == Vector3.zero) push = -transform.forward;
            float torque = Vector3.Cross(point - At(Spine), push).y;
            count = Mathf.Min(count + 1, impacts.Length);
            System.Array.Copy(impacts, 0, impacts, 1, count - 1);
            impacts[0] = new Flinch { zone = zone, direction = push, twist = Mathf.Clamp(torque * 5f, -1, 1) };
            enabled = true;
        }

        // Restore only the overlay before Animator evaluates again. This also handles
        // a culled rig or a held pose without accumulating rotation frame by frame.
        readonly Quaternion[] saved = new Quaternion[(int)LastBone];
        readonly bool[] touched = new bool[(int)LastBone];
        readonly int[] changed = new int[(int)LastBone];
        int savedCount;

        void Update() => RestoreOverlay();

        internal void RestoreOverlay()
        {
            for (int i = 0; i < savedCount; i++)
            {
                int id = changed[i];
                if (bones[id]) bones[id].localRotation = saved[id];
                touched[id] = false;
            }
            savedCount = 0;
        }

        internal void ResetPose()
        {
            RestoreOverlay();
            count = 0;
            enabled = false;
        }

        void Turn(HumanBodyBones bone, Vector3 axis, float angle)
        {
            int id = (int)bone;
            var joint = bones[id];
            if (!touched[id])
            {
                saved[id] = joint.localRotation;
                touched[id] = true;
                changed[savedCount++] = id;
            }
            joint.rotation = Quaternion.AngleAxis(angle, axis) * joint.rotation;
        }

        void LateUpdate()
        {
            if (spectatorFall != null) { spectatorFall.ApplyPose(); return; }
            if (!rig || (walker && walker.IsFallen)) { ResetPose(); return; }
            if (Dead && !walker)
            {
                // Start after wound projection so entry and exit use the struck pose.
                float previous = slump;
                slump = Mathf.MoveTowards(slump, 1f, Time.deltaTime / .42f);
                float turn = Mathf.SmoothStep(0, 1, slump) - Mathf.SmoothStep(0, 1, previous);
                var axis = transform.right;
                var spine = bones[(int)Spine];
                spine.rotation = Quaternion.AngleAxis(24f * turn, axis) * spine.rotation;
                HeadBone.rotation = Quaternion.AngleAxis(32f * turn, axis) * HeadBone.rotation;
                if (slump >= 1f) enabled = false;
                return;
            }
            Advance(Time.deltaTime);
        }

        internal void Advance(float dt)
        {
            if (recovery != null && recovery.Staggered) recovery.Advance(dt, false);
            float weight = 1f;
            for (int i = 0; i < count; i++)
            {
                ref var hit = ref impacts[i];
                hit.age += dt;
                if (hit.age >= Duration)
                {
                    // The newest hit is first. Everything after this one has also expired.
                    count = i;
                    break;
                }
                float t = hit.age;
                float rise = Mathf.SmoothStep(0, 1, t / .065f);
                float snap = weight * rise * Mathf.SmoothStep(1, 0, (t - .065f) / .20f);
                float settle = weight * Mathf.SmoothStep(0, 1, (t - .09f) / .15f) * Mathf.SmoothStep(1, 0, (t - .24f) / .20f);
                // Crossfade successive impacts to avoid stacking full rotations in rapid fire.
                weight *= 1f - .65f * rise;
                bool leg = hit.zone is Zone.LeftLeg or Zone.RightLeg;
                bool arm = hit.zone is Zone.LeftArm or Zone.RightArm;
                bool left = hit.zone is Zone.LeftArm or Zone.LeftLeg;
                float side = left ? -1f : 1f;
                var axis = Vector3.Cross(Vector3.up, hit.direction);
                float strength = leg ? 6f : arm ? 9f : 16f;
                Turn(Spine, axis, strength * (snap - .32f * settle));
                Turn(Spine, Vector3.up, hit.twist * (arm ? 16f : 11f) * snap);
                Turn(Spine, transform.right, (hit.zone == Zone.Abdomen ? 22f : 6f) * settle);
                Turn(Head, axis, -strength * .45f * (snap - settle));
                if (arm)
                {
                    Turn(left ? LeftUpperArm : RightUpperArm, axis, -21f * snap);
                    Turn(left ? LeftLowerArm : RightLowerArm, transform.right, -18f * (snap + .35f * settle));
                }
                if (leg)
                {
                    // Brief flexion only on the struck side; keep the supporting leg and stride.
                    Turn(Spine, transform.forward, -side * 9f * snap);
                    Turn(left ? LeftUpperLeg : RightUpperLeg, transform.right, -11f * snap);
                    Turn(left ? LeftLowerLeg : RightLowerLeg, transform.right, 21f * snap);
                }
            }
            if (count == 0 && recovery?.Staggered != true) enabled = false;
        }

        void FixedUpdate()
        {
            if (spectatorFall == null || WorldAtmosphere.PhysicsOff) return;
            spectatorFall.AdvanceBumperContact(Time.fixedDeltaTime);
            spectatorFall.UpdateProne(Time.fixedDeltaTime);
        }

        void OnDisable()
        {
            spectatorFall?.RegisterContacts(false);
            if (!Dead) RestoreOverlay();
        }

        void OnEnable() => spectatorFall?.RegisterContacts(true);
    }
}
