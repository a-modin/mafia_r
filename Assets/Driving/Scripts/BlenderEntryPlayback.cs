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
        readonly Transform hips;
        readonly Transform[] bones;
        readonly Pose[] arrivalPose;
        readonly Vector3 start, destination;
        readonly Quaternion startFacing, travelFacing, finalFacing;
        readonly float turnTime, walkTime, alignTime;
        const float SettleTime = .22f;
        bool settling;
        float ClipStart => turnTime + walkTime + alignTime + SettleTime;
        public bool PlayingClip { get; private set; }
        public float Progress { get; private set; }

        public BlenderEntryPlayback(WalkingPlayer player, Transform car, Transform door,
            AnimationClip bodyClip, AnimationClip doorClip)
        {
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
            bodyClip.SampleAnimation(rig.gameObject, 0f);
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
            float turnRate = Mathf.Max(90f,player.turnSpeed);
            turnTime = Quaternion.Angle(startFacing,travelFacing)/turnRate;
            walkTime = walking ? Mathf.Max(.25f,path.magnitude / Mathf.Clamp(player.walkSpeed,.4f,1.9f)) : 0f;
            alignTime = Mathf.Max(Quaternion.Angle(travelFacing,finalFacing)/turnRate,
                walking ? 0f : path.magnitude/.5f);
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
            float walk = seconds - turnTime;
            float align = walk - walkTime;
            float settle = align - alignTime;
            if (settle < 0f)
            {
                float along = walkTime > 0f ? Ease(walk,walkTime) : Ease(align,alignTime);
                var facing = seconds < turnTime
                    ? Quaternion.Slerp(startFacing,travelFacing,Ease(seconds,turnTime))
                    : Quaternion.Slerp(travelFacing,finalFacing,Ease(align,alignTime));
                player.transform.SetPositionAndRotation(car.TransformPoint(Vector3.Lerp(start,destination,along)),car.rotation*facing);
                player.animator.SetFloat("Speed",walk >= 0f && align < 0f ? 1f : 0f);
                return 0f;
            }
            if (!settling)
            {
                player.transform.SetPositionAndRotation(car.TransformPoint(destination),car.rotation*finalFacing);
                var lastHip = new Pose(hips.position,hips.rotation);
                player.animator.SetFloat("Speed",0f);
                player.animator.enabled = false;
                AlignClipRoot();
                hips.SetPositionAndRotation(lastHip.position,lastHip.rotation);
                CapturePose();
                settling = true;
            }
            AlignClipRoot();
            float time = Mathf.Clamp(seconds - ClipStart, 0f, bodyClip.length);
            bodyClip.SampleAnimation(player.animator.gameObject,time);
            if (seconds < ClipStart)
            {
                float weight = Ease(settle,SettleTime);
                for (int i=0;i<bones.Length;i++)
                    bones[i].SetLocalPositionAndRotation(Vector3.Lerp(arrivalPose[i].position,bones[i].localPosition,weight),
                        Quaternion.Slerp(arrivalPose[i].rotation,bones[i].localRotation,weight));
                return 0f;
            }
            PlayingClip = true;
            Progress = time / bodyClip.length;
            doorClip.SampleAnimation(door.gameObject,time);
            return Quaternion.Angle(closedRotation, door.localRotation) / 58f;
        }

        public void SampleLastFrame() => Sample(ClipStart + bodyClip.length);

        public void ResetDoor() => door.SetLocalPositionAndRotation(closedPosition, closedRotation);
    }
}
