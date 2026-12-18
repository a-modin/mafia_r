using UnityEngine;

namespace Driving
{
    // The two clips share Blender's frame range. The body clip is already in
    // car space relative to the closed door; only the car's world transform is needed.
    internal sealed class BlenderEntryPlayback
    {
        readonly AnimationClip bodyClip, doorClip;
        readonly WalkingPlayer player;
        readonly Transform car, door;
        readonly Vector3 anchor, closedPosition;
        readonly Quaternion closedRotation, visualRotation;
        readonly Transform hips, head, wheel;
        readonly float seatTravel;
        readonly HumanoidLimb leftArm, rightArm;
        readonly Transform[] bones;
        readonly Pose[] arrivalPose;
        readonly Vector3 start, destination;
        readonly Quaternion startFacing, travelFacing, finalFacing;
        readonly float walkTime, reachStart, previousAnimatorSpeed;
        readonly float reachBlendTime;
        const float ApproachSpeedMultiplier = 2f;
        const float ReachBlendTime = .18f;
        // Frame 12 of the 30 fps take is already reaching toward the handle.
        const float ReachClipTime = 11f / 30f;
        readonly float clipStart;
        readonly bool enteringOpenDoor, doorMissing;
        bool settling;
        public bool PlayingClip { get; private set; }
        public float Progress { get; private set; }
        // The pelvis reaches the seat on frame 82 of the authored 30 fps take;
        // the rest of the clip brings in the legs and closes the door.
        public bool SeatContact => PlayingClip && Progress * bodyClip.length >= 82f / 30f;

        public BlenderEntryPlayback(WalkingPlayer player, Transform car, Transform door,
            AnimationClip bodyClip, AnimationClip doorClip, bool doorAlreadyOpen, bool doorMissing = false, float seatTravel = 0f)
        {
            this.doorMissing = doorMissing;
            enteringOpenDoor = doorAlreadyOpen;
            clipStart = doorAlreadyOpen ? 45f / 30f : ReachClipTime;
            this.player = player;
            this.car = car;
            this.door = door;
            this.bodyClip = bodyClip;
            this.doorClip = doorClip;
            anchor = car.InverseTransformPoint(door.position);
            closedPosition = door.localPosition;
            closedRotation = door.localRotation;
            visualRotation = Quaternion.Inverse(player.transform.rotation) * player.animator.transform.rotation;
            var rig = player.animator;
            hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            head = rig.GetBoneTransform(HumanBodyBones.Head);
            this.seatTravel = seatTravel;
            if (car.TryGetComponent<VehicleInteractions>(out var panels)) wheel = panels.driverWheel;
            if (wheel)
            {
                leftArm = new HumanoidLimb(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
                rightArm = new HumanoidLimb(rig, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            }
            bones = hips.GetComponentsInChildren<Transform>(true);
            arrivalPose = new Pose[bones.Length];
            start = car.InverseTransformPoint(player.transform.position);
            startFacing = Quaternion.Inverse(car.rotation) * player.transform.rotation;

            // Measure the visible pelvis and heading in the first authored pose.
            // The rig origin itself is displaced from the actor in the Blender scene.
            var root = player.transform;
            var original = new Pose(root.position, root.rotation);
            Vector3 hipOffset = root.InverseTransformPoint(hips.position);
            Vector3 walkingRight = root.InverseTransformDirection(ThighAxis());
            CapturePose();
            AlignClipRoot();
            bodyClip.SampleAnimation(rig.gameObject, doorAlreadyOpen ? clipStart : 0f);
            Vector3 authoredRight = car.InverseTransformDirection(ThighAxis());
            finalFacing = Quaternion.AngleAxis(Vector3.SignedAngle(
                Vector3.ProjectOnPlane(walkingRight,Vector3.up),
                Vector3.ProjectOnPlane(authoredRight,Vector3.up),Vector3.up),Vector3.up);
            destination = car.InverseTransformPoint(hips.position) - finalFacing * hipOffset;
            destination.y = start.y;
            root.SetPositionAndRotation(original.position,original.rotation);
            for (int i=0;i<bones.Length;i++)
                bones[i].SetLocalPositionAndRotation(arrivalPose[i].position,arrivalPose[i].rotation);

            Vector3 path = destination - start;
            bool walking = path.magnitude > .08f;
            travelFacing = walking ? Quaternion.LookRotation(path) : startFacing;
            float speed = Mathf.Clamp(player.walkSpeed,.4f,1.9f) * ApproachSpeedMultiplier;
            walkTime = walking ? Mathf.Max(.125f,path.magnitude / speed) : 0f;
            reachBlendTime = walking ? Mathf.Min(ReachBlendTime,walkTime * .5f) : ReachBlendTime;
            reachStart = Mathf.Max(0f,walkTime - reachBlendTime);
            previousAnimatorSpeed = rig.speed;
            if (walking)
            {
                rig.speed *= ApproachSpeedMultiplier;
                rig.SetFloat("Speed",1f);
                if (!rig.GetCurrentAnimatorStateInfo(0).IsName("Walk"))
                {
                    rig.Play("Walk",0,0f);
                    rig.Update(0f);
                }
            }
        }

        Vector3 ThighAxis() => player.animator.GetBoneTransform(HumanBodyBones.RightUpperLeg).position
                            - player.animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;

        void CapturePose()
        {
            for (int i=0;i<bones.Length;i++)
                arrivalPose[i] = new Pose(bones[i].localPosition,bones[i].localRotation);
        }

        void AlignClipRoot()
        {
            player.transform.rotation = car.rotation * Quaternion.Inverse(visualRotation);
            player.transform.position += car.TransformPoint(anchor) - player.animator.transform.position;
        }

        static float Ease(float elapsed,float duration) =>
            duration <= 0f ? 1f : Mathf.SmoothStep(0f,1f,Mathf.Clamp01(elapsed/duration));

        public float Sample(float seconds)
        {
            if (!settling)
            {
                float along = walkTime > 0f ? Mathf.Clamp01(Mathf.Min(seconds,reachStart)/walkTime) : 0f;
                var facing = along < .5f
                    ? Quaternion.Slerp(startFacing,travelFacing,Ease(along,.5f))
                    : Quaternion.Slerp(travelFacing,finalFacing,Ease(along-.5f,.5f));
                player.transform.SetPositionAndRotation(car.TransformPoint(Vector3.Lerp(start,destination,along)),car.rotation*facing);
                if (seconds < reachStart)
                {
                    player.animator.SetFloat("Speed",1f);
                    return enteringOpenDoor ? 1f : 0f;
                }
                player.animator.speed = previousAnimatorSpeed;
                var lastHip = new Pose(hips.position,hips.rotation);
                player.animator.SetFloat("Speed",0f);
                player.animator.enabled = false;
                AlignClipRoot();
                hips.SetPositionAndRotation(lastHip.position,lastHip.rotation);
                CapturePose();
                settling = true;
            }
            AlignClipRoot();
            float reaching = seconds - reachStart;
            float time = Mathf.Min(clipStart + reaching, bodyClip.length);
            bodyClip.SampleAnimation(player.animator.gameObject,time);
            if (reaching < reachBlendTime)
            {
                float weight = Ease(reaching,reachBlendTime);
                for (int i=0;i<bones.Length;i++)
                    bones[i].SetLocalPositionAndRotation(Vector3.Lerp(arrivalPose[i].position,bones[i].localPosition,weight),
                        Quaternion.Slerp(arrivalPose[i].rotation,bones[i].localRotation,weight));
                return enteringOpenDoor ? 1f : 0f;
            }
            FitDriver(time * 30f);
            PlayingClip = true;
            Progress = time / bodyClip.length;
            if (doorMissing) return 1f;
            doorClip.SampleAnimation(door.gameObject,time);
            door.localPosition = closedPosition; // The prefab origin is already on the hinge.
            return Quaternion.Angle(closedRotation, door.localRotation) / 58f;
        }

        void FitDriver(float frame)
        {
            // The clip already includes the Zhiguli seat height. Slide along the rails
            // as the pelvis settles, keeping the door reach in its authored position.
            float seated = Ease(frame - 72f, 20f);
            if (seated <= 0f) return;
            float grip = Ease(frame - 132f, 22f);
            if (head) head.rotation = Quaternion.AngleAxis(17f * grip, car.right) * head.rotation;
            var shift = car.forward * (seatTravel * seated);
            hips.position += shift;
            if (!wheel) return;

            // Wrist centres relative to the hub, allowing for the curled fingers.
            void PlaceHand(HumanoidLimb arm, Vector3 offset)
            {
                var wrist = arm.EndPose;
                wrist.position = Vector3.Lerp(wrist.position - shift, wheel.position + car.rotation * offset, grip);
                arm.KeepContact(wrist, -car.up, 0f, 1f);
            }
            PlaceHand(leftArm, new Vector3(-.164f, .044f, .003f));
            PlaceHand(rightArm, new Vector3(.169f, .036f, .003f));
        }

        public void SampleLastFrame() => Sample(reachStart + bodyClip.length);

        public void ResetDoor()
        {
            player.animator.speed = previousAnimatorSpeed;
            if (!doorMissing && door) door.SetLocalPositionAndRotation(closedPosition, closedRotation);
        }
    }
}
