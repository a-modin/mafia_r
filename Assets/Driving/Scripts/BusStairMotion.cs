using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Alternating foot contacts in the front section's local space.
    internal sealed class BusStairMotion
    {
        readonly WalkingPlayer walker;
        readonly IkarusEquipment doors;
        readonly Transform bus, player;
        readonly Animator rig;
        readonly AnimatorCullingMode culling;
        readonly float speed, centre;
        readonly Quaternion facing;
        readonly bool entering;
        readonly Step[] steps;
        Transform hips, spine;
        Leg left, right;
        float approachTime, climbTime, phase;
        Vector3 outside;
        Quaternion outsideRotation;

        public bool OnStairs { get; private set; }
        public bool Cancelled { get; private set; }

        // Tools/Ikarus/complete.py: three 240 mm treads, 204 mm rises.
        // Leave toe room on the uphill side and heel room on the downhill side.
        const float PlaybackSpeed = 1.4f;
        const float Stance = 1.69f;
        public const float LandingX = 2.05f;
        readonly struct Step
        {
            public readonly float time, ankle, body;
            public readonly int level; // ground, three treads, deck
            public Step(float time, float ankle, float body, int level)
            {
                this.time = time;
                this.ankle = ankle;
                this.body = body;
                this.level = level;
            }
        }

        static readonly Step[] Up =
        {
            new(0, Stance, Stance, 0), new(.32f, 1.395f, 1.516f, 0),
            new(.88f, 1.079f, 1.237f, 1), new(1.33f, .839f, .96f, 2),
            new(1.76f, .599f, .718f, 3), new(2.19f, .32f, .46f, 4),
            new(2.58f, .035f, .176f, 4), new(2.88f, -.16f, -.046f, 4)
        };

        static readonly Step[] Down =
        {
            new(0, -.09f, -.09f, 4), new(.34f, .23f, .112f, 4),
            new(.77f, .492f, .35f, 3), new(1.19f, .732f, .60f, 2),
            new(1.61f, .972f, .84f, 1), new(2.12f, 1.365f, 1.16f, 0),
            new(2.55f, 1.78f, 1.58f, 0), new(3f, 2.16f, LandingX, 0)
        };

        public BusStairMotion(WalkingPlayer walker, IkarusEquipment doors, bool entering, Vector3 landing)
        {
            this.walker = walker;
            this.doors = doors;
            this.entering = entering;
            bus = doors.transform;
            player = walker.transform;
            centre = doors.FrontDoorCentre.z;
            steps = entering ? Up : Down;
            facing = Quaternion.LookRotation(entering ? Vector3.left : Vector3.right);
            outside = bus.InverseTransformPoint(landing);
            rig = walker.animator;
            if (entering)
            {
                walker.SetControlsLocked(true);
                if (walker.Gun) walker.Gun.Pistol?.ReleasePose();
            }
            if (!rig) return;
            speed = rig.speed;
            culling = rig.cullingMode;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        bool Approach(float dt)
        {
            approachTime += dt;
            if (approachTime > 4f || !walker.controller || !walker.controller.enabled ||
                float.IsInfinity(doors.FrontDoorDistance(player.position)))
            {
                Cancelled = true;
                return false;
            }
            var delta = bus.TransformPoint(Stance, 0, centre) - player.position;
            delta.y = 0;
            float distance = delta.magnitude;
            Vector3 inward = Vector3.ProjectOnPlane(-bus.right, Vector3.up).normalized;
            var heading = distance > .24f ? delta.normalized : inward;
            player.rotation = Quaternion.RotateTowards(player.rotation, Quaternion.LookRotation(heading), 380f * dt);
            float pace = Mathf.Clamp01(distance / Mathf.Max(.001f, walker.walkSpeed * dt));
            float aligned = Mathf.Clamp01(2f * Vector3.Dot(player.forward, heading));
            walker.WalkToBus(distance > .025f ? delta.normalized * (pace * aligned) : Vector3.zero, dt);
            return distance <= .035f && Vector3.Dot(player.forward, inward) >= .998f;
        }

        void StartStairs()
        {
            if (entering)
            {
                outside = bus.InverseTransformPoint(player.position);
                outsideRotation = Quaternion.Inverse(bus.rotation) * player.rotation;
            }
            else
            {
                walker.SetWalking(true, bus.TransformPoint(steps[0].body, Level(0), centre));
                walker.SetControlsLocked(true);
                player.rotation = bus.rotation * facing;
            }
            // Only the stairwell intersects the bus's full-width box collider.
            walker.controller.enabled = false;
            OnStairs = true;
            if (!rig || !rig.isHuman || !rig.runtimeAnimatorController || !rig.isActiveAndEnabled) return;
            if (!entering) rig.Update(0f); // Evaluate idle after revealing the seated player.
            hips = rig.GetBoneTransform(Hips);
            spine = rig.GetBoneTransform(Spine);
            left = new Leg(rig, true);
            right = new Leg(rig, false);
            rig.SetFloat("Speed", 1f);
            rig.speed = 0;
        }

        public bool Advance(float dt)
        {
            if (!walker || !doors || !doors.isActiveAndEnabled || !doors.IsOpen(0) ||
                ((entering || OnStairs) && (!walker.IsWalking || !walker.ControlsLocked)) ||
                (OnStairs && !doors.FrontDoorOpen))
            {
                Cancelled = true;
                return false;
            }
            if (!OnStairs)
            {
                if (entering && !Approach(dt * PlaybackSpeed)) return false;
                if (!doors.FrontDoorOpen) return false;
                StartStairs();
            }

            climbTime += dt * PlaybackSpeed;
            int step = 1;
            while (step < steps.Length - 1 && climbTime > steps[step].time) step++;
            float t = Mathf.InverseLerp(steps[step-1].time, steps[step].time, climbTime);
            phase = step - 1 + t;
            // Shift weight after planting on the way up, before landing on the way down.
            int support = entering ? step - 1 : step;
            float y = Mathf.SmoothStep(Level(support-1), Level(support), entering ? t : t*t);
            float x = Mathf.Lerp(entering && step == 1 ? outside.x : steps[step-1].body, steps[step].body, t);
            float sway = .027f * Mathf.Sin(Mathf.PI * phase);
            player.SetPositionAndRotation(bus.TransformPoint(x, y, centre + (entering ? -sway : sway)), bus.rotation * facing);
            if (hips)
            {
                // Hero's Walk clip has four steps per loop, right foot first.
                rig.Play("Walk", 0, Mathf.Repeat(.875f + .25f*phase, 1f));
                PlanFoot(left, step, t, false);
                PlanFoot(right, step, t, true);
            }
            return climbTime >= steps[^1].time;
        }

        float Level(int index)
        {
            int level = steps[Mathf.Max(0, index)].level;
            return level == 0 ? outside.y : level == 4 ? .105f : -.501f + .204f * (level - 1);
        }

        void PlanFoot(Leg leg, int step, float t, bool isRight)
        {
            bool swing = (step % 2 == 1) == isRight;
            int from = Mathf.Max(0, step - (swing ? 2 : 1));
            int to = swing ? step : from;
            float lift = swing ? Mathf.Sin(Mathf.PI*t) : 0;
            float rise = Level(to) - Level(from);
            // Clear the riser before advancing uphill or lowering the heel downhill.
            float advance = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(rise > .1f ? .12f : 0, rise < -.1f ? .84f : 1, t));
            float x = Mathf.Lerp(entering && from == 0 ? outside.x : steps[from].ankle, steps[to].ankle, advance);
            float height = entering ? t * 1.75f : Mathf.InverseLerp(.48f, 1f, t);
            float y = Mathf.SmoothStep(Level(from), Level(to), height);
            y += lift * (rise > .1f ? .088f : .054f);
            float side = isRight == entering ? .098f : -.098f;
            leg.target = bus.TransformPoint(x, y + leg.sole, centre + side);
            leg.toeLift = lift * (entering ? 9f : -5f);
        }

        // Applied after the walk animation, just like the seated leg correction.
        public void ApplyPose()
        {
            if (!hips || !walker || walker.IsFallen || !rig.isActiveAndEnabled) return;
            float weight = Mathf.SmoothStep(0, 1, phase * 2f);
            var up = player.up;
            float peak = entering ? 1.82f : 4.7f;
            float crouch = .028f + .048f * Mathf.Exp(-Mathf.Pow((phase-peak)/.62f, 2));
            float drop = Mathf.Max(crouch, Mathf.Max(left.RequiredDrop(up), right.RequiredDrop(up)));
            hips.position -= up * (weight * drop);
            if (spine) spine.rotation = Quaternion.AngleAxis(weight * ((entering ? 5f : 0f) + 90f*crouch), player.right) * spine.rotation;
            left.Plant(player, weight);
            right.Plant(player, weight);
        }

        sealed class Leg
        {
            readonly HumanoidLimb limb;
            readonly Transform thigh, ankle;
            readonly float length;
            readonly Quaternion flat;
            public readonly float sole;
            public Vector3 target;
            public float toeLift;

            public Leg(Animator rig, bool left)
            {
                var upper = left ? LeftUpperLeg : RightUpperLeg;
                var lower = left ? LeftLowerLeg : RightLowerLeg;
                var foot = left ? LeftFoot : RightFoot;
                limb = new HumanoidLimb(rig, upper, lower, foot);
                thigh = rig.GetBoneTransform(upper);
                ankle = rig.GetBoneTransform(foot);
                var knee = rig.GetBoneTransform(lower);
                var toe = rig.GetBoneTransform(left ? LeftToes : RightToes);
                length = Vector3.Distance(thigh.position,knee.position) + Vector3.Distance(knee.position,ankle.position) - .005f;
                sole = toe ? .78f * Vector3.Distance(ankle.position,toe.position) : .14f;
                // Calibrate the ankle from the shoe, even if E was pressed mid-stride.
                var local = Quaternion.Inverse(rig.transform.rotation);
                flat = local * ankle.rotation;
                if (toe)
                    flat = Quaternion.FromToRotation(local*(toe.position-ankle.position), new Vector3(0,-.655f,1)) * flat;
            }

            public float RequiredDrop(Vector3 up)
            {
                Vector3 d = thigh.position-target;
                float reach = Mathf.Sqrt(Mathf.Max(0,length*length-Vector3.ProjectOnPlane(d,up).sqrMagnitude));
                return Vector3.Dot(d,up)-reach;
            }

            public void Plant(Transform body, float weight)
            {
                var authored = ankle.rotation;
                limb.Reach(target,body.forward,weight);
                ankle.rotation = Quaternion.Slerp(authored,body.rotation * Quaternion.Euler(-toeLift,0,0) * flat,weight);
            }
        }

        public void Stop(bool completed)
        {
            if (rig)
            {
                rig.speed = speed;
                rig.cullingMode = culling;
            }
            if (!walker || walker.IsFallen || (!entering && !OnStairs)) return;
            if (!completed && entering && OnStairs)
            {
                if (bus) player.SetPositionAndRotation(bus.TransformPoint(outside), bus.rotation * outsideRotation);
                if (walker.controller) walker.controller.enabled = true;
            }
            walker.SetControlsLocked(false);
        }
    }
}
