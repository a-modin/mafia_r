using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Capture the actual stride on release and land in the rig's own idle pose.
    internal sealed class WalkStopPose
    {
        readonly Transform[] joints;
        readonly Quaternion[] startRotations;
        readonly Transform hips, spine;
        readonly HumanoidLimb left, right;
        readonly Transform leftHip, rightHip;
        readonly float legLength;
        Pose startLeft, startRight;
        Vector3 startHips, direction;
        bool supportLeft, resuming;
        float age, duration, run, plantTime, brakeTime;
        Vector3 plantOffset;
        public bool Stopping => Active && !resuming;
        public readonly Animator Rig;
        public bool Active { get; private set; }

        public WalkStopPose(Animator rig)
        {
            Rig = rig;
            hips = rig.GetBoneTransform(Hips);
            spine = rig.GetBoneTransform(Spine);
            left = new HumanoidLimb(rig, LeftUpperLeg, LeftLowerLeg, LeftFoot);
            right = new HumanoidLimb(rig, RightUpperLeg, RightLowerLeg, RightFoot);
            leftHip = rig.GetBoneTransform(LeftUpperLeg);
            rightHip = rig.GetBoneTransform(RightUpperLeg);
            var knee = rig.GetBoneTransform(LeftLowerLeg);
            legLength = Vector3.Distance(leftHip.position, knee.position) +
                        Vector3.Distance(knee.position, left.EndPose.position);
            joints = new Transform[(int)RightHand + 1];
            startRotations = new Quaternion[joints.Length];
            for (int i = 0; i < joints.Length; i++) joints[i] = rig.GetBoneTransform((HumanBodyBones)i);
        }

        public void Begin(Vector3 velocity, float time, float gait)
        {
            direction = velocity.normalized;
            float distance = .5f * velocity.magnitude * time;
            run = Mathf.Min(gait, Mathf.InverseLerp(.28f, .95f, distance));
            brakeTime = time;
            Capture(time + .12f + .09f * run);
            resuming = false;
            startLeft = left.EndPose;
            startRight = right.EndPose;
            // Mid-swing favour the low foot. In a split stance plant the leading heel.
            var split = startLeft.position - startRight.position;
            supportLeft = Vector3.Dot(split, direction) > Mathf.Lerp(4f, -.95f, run) * split.y;
            if (run <= 0f) return;

            // A runner can release in flight. Let the incoming boot travel to its
            // first contact, but don't pull an already grounded heel forward.
            var boot = supportLeft ? startLeft : startRight;
            float height = (boot.position.y - Rig.transform.position.y) / legLength;
            float flight = Mathf.InverseLerp(.19f, .52f, height);
            plantTime = time * .28f * flight;
            float ahead = Vector3.Dot(boot.position - Rig.transform.position, direction);
            float plant = distance * Mathf.Lerp(.36f, .60f, flight);
            plantOffset = direction * (Mathf.Max(0f, plant - ahead) * Mathf.Clamp01(flight * 2f));
        }

        void Capture(float seconds)
        {
            Active = true;
            age = 0f;
            duration = seconds;
            startHips = hips.localPosition;
            for (int i = 0; i < joints.Length; i++)
                if (joints[i]) startRotations[i] = joints[i].localRotation;
        }

        public void Resume()
        {
            if (!Stopping) return;
            Capture(.16f);
            resuming = true;
        }

        public void Cancel() => Active = false;

        public void Apply(float dt, Vector3 remainingTravel)
        {
            age += dt;
            float t = Mathf.Clamp01(age / duration);
            if (t >= 1f) { Active = false; return; }

            // Read the idle targets before posing the body. Predict only the remaining
            // displacement so a wall can shorten the landing without moving the root.
            var leftGoal = Land(startLeft, left.EndPose, supportLeft);
            var rightGoal = Land(startRight, right.EndPose, !supportLeft);
            float settle = Ease(t);
            for (int i = 0; i < joints.Length; i++)
                if (joints[i]) joints[i].localRotation = Quaternion.Slerp(startRotations[i], joints[i].localRotation, settle);
            hips.localPosition = Vector3.Lerp(startHips, hips.localPosition, settle);

            if (resuming) return;

            // Load the supporting knee, then let the shoulders follow the pelvis.
            float load = Mathf.Sin(Mathf.PI * t);
            var side = Rig.transform.right * (supportLeft ? -1f : 1f);
            float brace = run * Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / brakeTime));
            hips.position += load * (side * (.035f * (1f - 2f * settle)) - Vector3.up * .035f + direction * .018f);
            hips.position += brace * (direction * .035f - Vector3.up * .045f);
            // Brace against the first landing, then let the chest follow through.
            float lean = (5f + 6f * run) * load - 13f * brace;
            spine.rotation = Quaternion.AngleAxis(lean, Vector3.Cross(Vector3.up, direction)) * spine.rotation;
            float drop = Mathf.Max(RequiredDrop(leftHip, leftGoal), RequiredDrop(rightHip, rightGoal));
            // Ease in the reach correction as the runner lands on the leading foot.
            float dropLimit = .09f * Mathf.Lerp(1f, Ease(Mathf.Clamp01(age / .12f)), run);
            hips.position -= Vector3.up * Mathf.Clamp(drop, 0f, dropLimit);
            float bend = .65f * load;
            left.KeepContact(leftGoal, Rig.transform.forward, bend, 1f);
            right.KeepContact(rightGoal, Rig.transform.forward, bend, 1f);

            Pose Land(Pose start, Pose idle, bool support)
            {
                float transfer = Mathf.Lerp(.54f * duration, .56f * brakeTime, run);
                float pushOff = Mathf.Lerp(.5f * duration, .24f * brakeTime + plantTime, run);
                float phase = support ? Mathf.InverseLerp(pushOff, duration - .14f * run, age)
                                      : Mathf.InverseLerp(0f, transfer, age);
                var end = idle.position + remainingTravel;
                if (support && plantTime > 0f)
                {
                    float space = Mathf.Max(0f, Vector3.Dot(end - start.position, direction));
                    start.position += Vector3.ClampMagnitude(plantOffset, space) * (run * Ease(Mathf.Clamp01(age / plantTime)));
                }
                float lift = Mathf.Min(.055f + .055f * run, Vector3.Distance(start.position, end) * .17f);
                float progress = Ease(phase);
                var position = Vector3.Lerp(start.position, end, progress);
                float turn = progress;
                if (support)
                {
                    // Roll the heel down without dragging the planted boot forward.
                    float plant = Ease(Mathf.Clamp01(age / Mathf.Lerp(.12f, Mathf.Max(.06f, plantTime), run)));
                    position.y = Mathf.Lerp(start.position.y, idle.position.y, plant);
                    turn = Mathf.Lerp(plant * (.65f + .35f * run), 1f, progress);
                }
                position.y += lift * Mathf.Sin(Mathf.PI * progress);
                return new Pose(position, Quaternion.Slerp(start.rotation, idle.rotation, turn));
            }
        }

        float RequiredDrop(Transform hip, Pose foot)
        {
            var delta = hip.position - foot.position;
            float height = Mathf.Sqrt(Mathf.Max(0f, legLength * legLength - delta.x * delta.x - delta.z * delta.z));
            return delta.y - height;
        }

        static float Ease(float t) => t * t * (3f - 2f * t);
    }
}
