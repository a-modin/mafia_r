using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Blend the actual landing pose into supported, two-bone IK poses, then into idle.
    internal sealed class PedestrianGetUp
    {
        readonly Animator animator;
        readonly Transform root, hips;
        readonly List<Transform> bones = new();
        readonly Pose[] fallen, idle;
        readonly HumanoidLimb leftLeg, rightLeg, leftArm, rightArm;
        readonly bool faceUp;
        readonly float standingHeight;
        float elapsed;

        public PedestrianGetUp(WalkingPlayer walker, WalkerRagdoll physics, Vector3 ground, Transform rival = null)
        {
            root = walker.transform;
            animator = walker.animator;
            hips = animator.GetBoneTransform(Hips);
            var torso = animator.GetBoneTransform(Head).position - hips.position;
            var shoulders = animator.GetBoneTransform(RightUpperArm).position - animator.GetBoneTransform(LeftUpperArm).position;
            faceUp = Vector3.Cross(shoulders, torso).y >= 0f;
            var facing = Vector3.ProjectOnPlane(faceUp ? -torso : torso, Vector3.up);
            if (rival) facing = Vector3.ProjectOnPlane(rival.position - ground, Vector3.up);
            if (facing.sqrMagnitude < .005f) facing = root.forward;
            var hipPose = new Pose(hips.position, hips.rotation);
            for (int i = 0; i < (int)LastBone; i++)
            {
                var bone = animator.GetBoneTransform((HumanBodyBones)i);
                if (bone) bones.Add(bone);
            }
            fallen = Capture();
            physics.Restore();
            root.SetPositionAndRotation(ground, Quaternion.LookRotation(facing));
            animator.enabled = true;
            var culling = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Play("Idle", 0, 0f);
            animator.Update(0f);
            animator.cullingMode = culling;
            animator.enabled = false;
            idle = Capture();
            standingHeight = hips.position.y - ground.y;
            leftLeg = new HumanoidLimb(animator, LeftUpperLeg, LeftLowerLeg, LeftFoot);
            rightLeg = new HumanoidLimb(animator, RightUpperLeg, RightLowerLeg, RightFoot);
            leftArm = new HumanoidLimb(animator, LeftUpperArm, LeftLowerArm, LeftHand);
            rightArm = new HumanoidLimb(animator, RightUpperArm, RightLowerArm, RightHand);
            hips.SetPositionAndRotation(hipPose.position, hipPose.rotation);
            fallen[bones.IndexOf(hips)] = new Pose(hips.localPosition, hips.localRotation);
            Advance(0f);
        }

        Pose[] Capture()
        {
            var pose = new Pose[bones.Count];
            for (int i = 0; i < bones.Count; i++) pose[i] = new Pose(bones[i].localPosition, bones[i].localRotation);
            return pose;
        }

        static float Ease(float start, float end, float time) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));

        public bool Advance(float dt)
        {
            elapsed += dt;
            float gather = Ease(0f, .72f, elapsed);
            float kneel = Ease(.6f, 1.35f, elapsed);
            float stand = Ease(1.25f, 2.25f, elapsed);
            float release = Ease(1.55f, 2.3f, elapsed);
            for (int i = 0; i < bones.Count; i++)
                bones[i].SetLocalPositionAndRotation(idle[i].position, idle[i].rotation);

            // From the back sit up with one hand behind. From the front push up on both hands.
            float pitch = Mathf.Lerp(faceUp ? -28f : 72f, 28f, kneel) * (1f - stand);
            float height = Mathf.Lerp(faceUp ? .26f : .39f, .58f, kneel);
            hips.position += Vector3.up * (standingHeight * (Mathf.Lerp(height, 1f, stand) - 1f));
            hips.rotation = Quaternion.AngleAxis(pitch, root.right) * hips.rotation;
            Vector3 Target(float x, float y, float z) => root.position +
                (root.right * x + Vector3.up * y + root.forward * z) * standingHeight;
            var knees = root.forward;
            leftLeg.Reach(Target(-.18f, .10f, Mathf.Lerp(faceUp ? .65f : -.52f, .19f, kneel)), knees, 1f - release);
            rightLeg.Reach(Target(.18f, .10f, Mathf.Lerp(faceUp ? .43f : -.68f, -.21f, kneel)), knees, 1f - release);
            float handWeight = 1f - Ease(.85f, 1.75f, elapsed);
            leftArm.Reach(Target(-.35f, .07f, faceUp ? -.25f : .54f), -root.forward - root.right, handWeight);
            rightArm.Reach(Target(.32f, faceUp ? .45f : .07f, .5f), -root.forward + root.right, handWeight);

            for (int i = 0; i < bones.Count && gather < 1f; i++)
            {
                var bone = bones[i];
                bone.SetLocalPositionAndRotation(Vector3.Lerp(fallen[i].position, bone.localPosition, gather),
                    Quaternion.Slerp(fallen[i].rotation, bone.localRotation, gather));
            }
            return elapsed >= 2.3f;
        }

        public void Finish()
        {
            for (int i = 0; i < bones.Count; i++)
                bones[i].SetLocalPositionAndRotation(idle[i].position, idle[i].rotation);
            animator.enabled = true;
        }
    }
}
