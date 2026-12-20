using UnityEngine;

namespace Driving
{
    // Authored in metres from the front-left hinge, in car axes (+Z forward).
    [RequireComponent(typeof(Animator))]
    public sealed class SedanEntryMotion : MonoBehaviour
    {
        Animator animator;
        Transform car, door, player;
        Vector3 seatOffset;
        bool zhiguliPose;
        Quaternion carAxesInDoor;
        AnimatorCullingMode previousCulling;
        HumanoidLimb leftLeg, rightLeg, leftArm, rightArm;
        Quaternion? rightPalmFrame, leftPalmFrame;
        Transform[] gripFingers;


        Vector3 hinge, start, standingHip;
        Quaternion startFacing;
        float ground, approachTime, t;
        bool enteringOpenDoor, missingDoor;
        public bool Seated => t >= 1.98f;
        public bool Finished => t >= (missingDoor ? 2.5f : 3.24f);

        public void Begin(Transform carRoot, Transform driverDoor, WalkingPlayer walker, Vector3 driverSeatOffset = default, bool doorAlreadyOpen = false, bool doorMissing = false)
        {
            missingDoor = doorMissing;
            enteringOpenDoor = doorAlreadyOpen || doorMissing;
            animator = walker.animator;
            previousCulling = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Update(0f);
            leftLeg = new HumanoidLimb(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            rightLeg = new HumanoidLimb(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            leftArm = new HumanoidLimb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            rightArm = new HumanoidLimb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            rightPalmFrame = PalmFrame(HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal,
                HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal);
            leftPalmFrame = PalmFrame(HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal,
                HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal);
            gripFingers = new[] {
                animator.GetBoneTransform(HumanBodyBones.RightIndexIntermediate),
                animator.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate),
                animator.GetBoneTransform(HumanBodyBones.RightRingIntermediate),
                animator.GetBoneTransform(HumanBodyBones.RightLittleIntermediate)
            };
            car = carRoot;
            zhiguliPose = car.TryGetComponent<VehicleInteractions>(out var cabin) && cabin.useZhiguliDrivingPose;
            seatOffset = driverSeatOffset;
            door = driverDoor;
            // Imported doors have different local axes. Author grip offsets in vehicle axes.
            carAxesInDoor = Quaternion.Inverse(door.rotation) * car.rotation;
            player = walker.transform;
            hinge = car.InverseTransformPoint(door.position);
            start = car.InverseTransformPoint(player.position) - hinge;
            ground = start.y;
            startFacing = Quaternion.Inverse(car.rotation) * player.rotation;
            standingHip = player.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.Hips).position);
            float distance = Vector3.Distance(start, Stance);
            approachTime = Mathf.Max(distance / Mathf.Max(.4f, walker.walkSpeed), .25f);
            t = -approachTime;
            animator.SetFloat("Speed", distance > .1f ? 1f : 0f);
        }

        Quaternion? PalmFrame(HumanBodyBones wrist, HumanBodyBones middle, HumanBodyBones index, HumanBodyBones little)
        {
            var hand = animator.GetBoneTransform(wrist);
            var knuckle = animator.GetBoneTransform(middle);
            var first = animator.GetBoneTransform(index);
            var last = animator.GetBoneTransform(little);
            // Finger mapping is optional on humanoid avatars.
            if (!knuckle || !first || !last) return null;
            return Quaternion.Inverse(hand.rotation) * Quaternion.LookRotation(
                knuckle.position - hand.position, first.position - last.position);
        }

        Vector3 Stance => new Vector3(-.45f, ground, -.93f);
        static float Ease(float time, float a, float b) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, time));
        float Phase(float a, float b) => Ease(t, a, b);

        public float Sample(float elapsed)
        {
            t = elapsed - approachTime;
            var facing = Quaternion.Euler(0f, 46f, 0f);
            if (t < 0f)
            {
                float along = elapsed / approachTime;
                var direction = Vector3.ProjectOnPlane(Stance - start, Vector3.up);
                var walkFacing = direction.sqrMagnitude > .005f ? Quaternion.LookRotation(direction) : facing;
                var rotation = Quaternion.Slerp(startFacing, walkFacing, Ease(along, 0f, .3f));
                rotation = Quaternion.Slerp(rotation, facing, Ease(along, .6f, 1f));
                player.SetPositionAndRotation(World(Vector3.Lerp(start, Stance, along)), car.rotation * rotation);
                return enteringOpenDoor ? 1f : 0f;
            }

            if (enteringOpenDoor) t += 1.06f;
            animator.SetFloat("Speed", 0f);
            var hip = Stance + facing * standingHip;
            // Shift weight onto the outside foot as the door swings past, then duck under the roof.
            float reach = Phase(0f, .30f) - Phase(.41f, .87f);
            hip += new Vector3(.03f, -.075f, .02f) * reach;
            hip += new Vector3(-.15f, -.06f, -.17f) * Phase(.32f, .88f);
            hip = Vector3.Lerp(hip, new Vector3(-.17f, .04f, -.80f), Phase(.92f, 1.66f));
            hip = Vector3.Lerp(hip, new Vector3(.34f, -.115f, -.79f) + seatOffset, Phase(1.46f, 2.17f));
            float yaw = 46f * (1f - Phase(.74f, 1.62f)) - 30f * (Phase(1f, 1.65f) - Phase(1.77f, 2.4f));
            float pitch = 16f * reach + 37f * Phase(.77f, 1.49f) - 24f * Phase(1.86f, 2.49f);
            if (zhiguliPose)
            {
                hip.y -= .07f * (Phase(1.02f, 1.48f) - Phase(1.85f, 2.35f));
                pitch += 12f * Phase(1.82f, 2.43f);
            }
            float lean = -16f * (Phase(.88f, 1.6f) - Phase(1.84f, 2.4f));
            var pose = Quaternion.Euler(pitch, yaw, lean);
            player.SetPositionAndRotation(World(hip - pose * standingHip), car.rotation * pose);
            return Phase(.32f, 1.06f) * (1f - Phase(2.66f, 3.18f));
        }

        Vector3 World(Vector3 point) => car.TransformPoint(hinge + point);

        void LateUpdate() => ApplyPose();

        internal void ApplyPose()
        {
            if (!car || t < 0f) return;
            float planted = Phase(0f, .20f);
            // Move the ankles past the front cushion with room below for the shoe soles.
            Vector3 footwell = zhiguliPose ? new Vector3(0f, .083f, .19f) : Vector3.zero;
            Foot(rightLeg, new Vector3(-.38f, ground + .09f, -.98f),
                new Vector3(.46f, -.24f, -.32f) + footwell, Phase(.90f, 1.68f), .38f, planted);
            Foot(leftLeg, new Vector3(-.55f, ground + .09f, -.83f),
                new Vector3(.21f, -.24f, -.36f) + footwell, Phase(1.78f, 2.49f), .35f, planted);

            PoseArms();
        }

        void PoseArms()
        {
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
            var side = player.right;
            var forward = player.forward;
            var up = player.up;
            var rightElbow = side - up - .35f * forward;
            var leftElbow = -side - up - .35f * forward;

            // The outside handle sits 84 cm behind the hinge. The wrist stays one
            // palm-length outside the panel, with the knuckles pointing toward it.
            var handle = new Vector3(-.216f, .19f, -.85f);
            var clearEdge = new Vector3(-.23f, .20f, -1.16f);
            var doorFrame = door.rotation * carAxesInDoor;
            var rightTarget = door.position + doorFrame * Vector3.Lerp(handle, clearEdge, Phase(.51f,.77f));
            var tuckedRight = hips + .21f * side + .19f * forward + .19f * up;
            rightTarget = Vector3.Lerp(rightTarget, tuckedRight, Phase(.73f,1.08f));
            var wheel = World(new Vector3(.44f,.29f,-.40f));
            rightTarget = Vector3.Lerp(rightTarget, wheel, Phase(1.65f,2.16f));
            rightArm.Reach(rightTarget, rightElbow, Phase(0f,.31f));
            float grip = Phase(.04f,.30f) * (1f - Phase(.52f,.80f));
            var graspRotation = doorFrame * Quaternion.LookRotation(new Vector3(1f,-.24f,.14f), Vector3.forward);
            var carryRotation = Quaternion.LookRotation(forward - .3f * up, -side);
            var palm = Quaternion.Slerp(graspRotation, carryRotation, Phase(.54f,1.13f));
            rightArm.OrientPalm(palm * Vector3.forward, palm * Vector3.up, rightPalmFrame, Phase(.04f,.30f));
            foreach (var finger in gripFingers)
                if (finger && grip > 0f)
                    finger.rotation = Quaternion.AngleAxis(-38f * grip, doorFrame * Vector3.forward) * finger.rotation;

            // Carry the free hand in front of the hip while ducking. Move to
            // the inside armrest only once the pelvis is over the driver's seat.
            var tuckedLeft = hips - .22f * side + .20f * forward + .14f * up;
            var handAtSide = hips - .32f * side - .16f * forward - .045f * up;
            tuckedLeft = Vector3.Lerp(handAtSide, tuckedLeft, Phase(.85f,1.30f));
            var armrest = door.position + doorFrame * new Vector3(.15f,.075f,-.49f);
            var leftTarget = missingDoor ? tuckedLeft : Vector3.Lerp(tuckedLeft, armrest, Phase(2.24f,2.65f));
            float atWheel = missingDoor ? Phase(1.98f,2.49f) : Phase(3.05f,3.23f);
            leftTarget = Vector3.Lerp(leftTarget, World(new Vector3(.18f,.28f,-.40f)), atWheel);
            float carry = Phase(.15f,.50f);
            leftArm.Reach(leftTarget, leftElbow, carry);
            leftArm.OrientPalm(forward - .46f * up, side, leftPalmFrame, carry);
        }

        void Foot(HumanoidLimb leg, Vector3 from, Vector3 to, float step, float lift, float weight)
        {
            var ankle = Vector3.Lerp(from, to, step);
            ankle.y += 4f * step * (1f-step) * lift;
            var kneeBend = zhiguliPose ? car.forward + car.up * step : car.forward;
            leg.Reach(World(ankle), kneeBend, weight);
            float toeLift = 12f * Mathf.Sin(Mathf.PI * step);
            if (zhiguliPose) toeLift += 18f * step;
            leg.RotateEnd(car.rotation * Quaternion.Euler(-toeLift, 46f*(1f-step), 0f), weight);
        }

        internal void HoldDrivingPose()
        {
            Sample(approachTime + 3.25f);
            ApplyPose();
            StopMotion();
        }

        public void StopMotion()
        {
            car = null;
            if (animator) animator.cullingMode = previousCulling;
        }
    }
}
