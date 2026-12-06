using UnityEngine;

namespace Driving
{
    internal sealed class BlenderExitPlayback
    {
        readonly WalkingPlayer player;
        readonly Transform door, hips, leftThigh, rightThigh;
        readonly VehicleInteractions panels;
        readonly AnimationClip bodyClip, doorClip;
        readonly Pose seatedRoot, closedDoor;
        readonly Transform[] bones;
        readonly Pose[] seatedPose;
        readonly bool fitToSeat, doorMissing;
        readonly Vector3 seatedHipPosition;
        const float DoorlessStart = 45f / 60f;
        const float ClearOfSill = 96f / 60f;
        readonly Quaternion seatedHipRotation, clipClosedRotation;
        readonly Vector3 doorAxis;
        const float SeatBlendSeconds = .18f;

        // CarExitBody at 60 fps: the driver clears the sill, then turns to shut the door.
        public bool CanLeaveDoorOpen(float elapsed) => !doorMissing && elapsed >= ClearOfSill && elapsed < 144f / 60f;

        public Vector3 HipPosition => hips.position;
        public Quaternion Facing => Quaternion.LookRotation(Vector3.Cross(rightThigh.position-leftThigh.position,Vector3.up),Vector3.up);

        public static BlenderExitPlayback Begin(WalkingPlayer player, Transform car, VehicleInteractions panels)
        {
            var body = Resources.Load<AnimationClip>("CarExitBody");
            var door = Resources.Load<AnimationClip>("CarExitDoor");
            if (!body || !door || panels.panels.Length == 0 || !panels.panels[0]) return null;
            return new BlenderExitPlayback(player,car,panels,body,door);
        }

        BlenderExitPlayback(WalkingPlayer player, Transform car, VehicleInteractions panels, AnimationClip body, AnimationClip doorClip)
        {
            this.player = player;
            this.panels = panels;
            bodyClip = body;
            this.doorClip = doorClip;
            door = panels.panels[0];
            doorMissing = panels.IsDoorDetached(0);
            panels.SetPanelProgress(0,0);
            closedDoor = new Pose(door.localPosition,door.localRotation);
            var root = player.transform;
            seatedRoot = new Pose(root.localPosition,root.localRotation);
            var rig = player.animator;
            hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            leftThigh = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            rightThigh = rig.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            bones = hips.GetComponentsInChildren<Transform>(true);
            seatedPose = new Pose[bones.Length];
            for (int i=0;i<bones.Length;i++) seatedPose[i] = new Pose(bones[i].localPosition,bones[i].localRotation);
            fitToSeat = !panels.useZhiguliDrivingPose;
            var seatedHip = new Pose(hips.position,hips.rotation);
            rig.enabled = false;
            root.rotation = car.rotation * Quaternion.Inverse(Quaternion.Inverse(root.rotation) * rig.transform.rotation);
            root.position += door.position - rig.transform.position;
            if (fitToSeat)
            {
                body.SampleAnimation(rig.gameObject,0);
                root.position += seatedHip.position - hips.position;
            }
            seatedHipPosition = hips.parent.InverseTransformPoint(seatedHip.position);
            seatedHipRotation = Quaternion.Inverse(hips.parent.rotation) * seatedHip.rotation;
            if (fitToSeat && !doorMissing)
            {
                doorAxis = door.InverseTransformDirection(car.up).normalized;
                doorClip.SampleAnimation(door.gameObject,0);
                clipClosedRotation = door.localRotation;
            }
            Sample(0);
        }

        public bool Sample(float elapsed)
        {
            float time = doorMissing ? Mathf.Clamp(DoorlessStart + elapsed, DoorlessStart, ClearOfSill)
                                     : Mathf.Clamp(elapsed,0,bodyClip.length);
            bodyClip.SampleAnimation(player.animator.gameObject,time);
            if (!doorMissing)
            {
                doorClip.SampleAnimation(door.gameObject,time);
                door.localPosition = closedDoor.position;
                if (fitToSeat)
                {
                    float angle = Quaternion.Angle(clipClosedRotation,door.localRotation);
                    door.localRotation = closedDoor.rotation * Quaternion.AngleAxis(angle,doorAxis);
                }
                panels.TrackAnimatedPanel(0,Mathf.Clamp01(Quaternion.Angle(closedDoor.rotation,door.localRotation)/58f));
            }
            if ((fitToSeat || doorMissing) && elapsed < SeatBlendSeconds)
            {
                float blend = Mathf.SmoothStep(0f,1f,elapsed/SeatBlendSeconds);
                if (doorMissing) hips.localPosition = Vector3.Lerp(seatedHipPosition,hips.localPosition,blend);
                for (int i=0;i<bones.Length;i++)
                {
                    var bone = bones[i];
                    bone.localRotation = Quaternion.Slerp(bone == hips ? seatedHipRotation : seatedPose[i].rotation,
                        bone.localRotation,blend);
                }
            }
            if (doorMissing) return time >= ClearOfSill;
            return elapsed >= bodyClip.length;
        }

        public void RestoreSeat()
        {
            if (door && !doorMissing) door.SetLocalPositionAndRotation(closedDoor.position,closedDoor.rotation);
            if (!player) return;
            player.transform.SetLocalPositionAndRotation(seatedRoot.position,seatedRoot.rotation);
            for (int i=0;i<bones.Length;i++)
                if (bones[i]) bones[i].SetLocalPositionAndRotation(seatedPose[i].position,seatedPose[i].rotation);
        }
    }
}
