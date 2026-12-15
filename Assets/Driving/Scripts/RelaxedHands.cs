using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // These two Tripo rigs have open, splayed fingers in the locomotion clips.
    // Build a relaxed pose in each palm's own frame, preserving each joint's roll.
    internal sealed class RelaxedHands
    {
        readonly Transform[] joints = new Transform[30];
        readonly Quaternion[] rotations = new Quaternion[30];
        readonly Transform root;
        readonly float elbowClearance;
        readonly Transform[] arms = new Transform[6];

        internal RelaxedHands(Animator rig)
        {
            root = rig.transform;
            // The padded jacket needs more room beside the torso than the player's coat.
            elbowClearance = rig.avatar.name == "GopnikAvatar" ? .065f : -.025f;
            for (int i = 0; i < 3; i++)
            {
                arms[i] = rig.GetBoneTransform(LeftUpperArm + 2 * i);
                arms[i + 3] = rig.GetBoneTransform(RightUpperArm + 2 * i);
            }
            Fit(rig, LeftHand, LeftThumbProximal, -1f, 0);
            Fit(rig, RightHand, RightThumbProximal, 1f, 15);
        }

        void Fit(Animator rig, HumanBodyBones wrist, HumanBodyBones first, float side, int start)
        {
            var hand = rig.GetBoneTransform(wrist);
            for (int i = 0; i < 15; i++)
                if (!rig.GetBoneTransform(first + i)) return;
            var index = rig.GetBoneTransform(first + 3);
            var little = rig.GetBoneTransform(first + 12);
            var axis = ((index.position + little.position) * .5f - hand.position).normalized;
            var across = Vector3.ProjectOnPlane(little.position - index.position, axis).normalized;
            var inward = Vector3.Cross(across, axis) * side;
            for (int i = 0; i < 15; i++)
            {
                var joint = rig.GetBoneTransform(first + i);
                if (joint.childCount > 0)
                {
                    int finger = i / 3;
                    int segment = i % 3;
                    float bend = (segment == 0 ? 9f : segment == 1 ? 30f : 45f) + 5f * (finger - 1);
                    var direction = Quaternion.AngleAxis(bend * side, across) * axis
                        + across * ((finger - 2.5f) * .035f);
                    if (finger == 0)
                        direction = axis + inward * .48f - across * (.75f - segment * .38f);
                    var current = joint.GetChild(0).position - joint.position;
                    joint.rotation = Quaternion.FromToRotation(current, direction) * joint.rotation;
                }
                joints[start + i] = joint;
                rotations[start + i] = joint.localRotation;
            }
        }

        void RestArm(int start, int first, float side, float idleWeight, float weight)
        {
            if (!joints[first + 12]) return;
            var shoulder = arms[start];
            var elbow = arms[start + 1];
            var wrist = arms[start + 2];
            var index = joints[first + 3];
            var pinky = joints[first + 12];
            var outward = root.right * side;
            var upper = elbow.position - shoulder.position;
            var lower = wrist.position - elbow.position;
            var palm = Vector3.Cross(pinky.position - index.position,
                (index.position + pinky.position) * .5f - wrist.position) * side;
            // Spread pronation over the sleeve instead of twisting the cuff at the wrist.
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, lower),
                Vector3.ProjectOnPlane(-outward + root.forward * .12f, lower), lower);
            roll = Mathf.Clamp(roll, -90f, 90f) * weight;
            // Keep the animated elbow and wrist trajectory during the walk.
            var upperAim = upper.normalized + (outward * elbowClearance - root.forward * .16f) * idleWeight;
            shoulder.rotation = Quaternion.FromToRotation(upper, upperAim) * shoulder.rotation;
            var lowerAim = lower.normalized + (root.forward * .22f - outward * (elbowClearance + .015f)) * idleWeight;
            elbow.rotation = Quaternion.AngleAxis(roll * .8f, lowerAim) *
                Quaternion.FromToRotation(wrist.position - elbow.position, lowerAim) * elbow.rotation;
            var handAxis = (index.position + pinky.position) * .5f - wrist.position;
            var handAim = (lowerAim.normalized - root.forward * (.16f * idleWeight) - outward * .06f).normalized;
            wrist.rotation = Quaternion.AngleAxis(roll * .2f, handAim) *
                Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(handAxis, handAim), weight) * wrist.rotation;
        }

        internal void Apply(float idleWeight, float walkWeight)
        {
            float weight = idleWeight + walkWeight;
            if (weight > 0f)
            {
                RestArm(0, 0, -1f, idleWeight, weight);
                RestArm(3, 15, 1f, idleWeight, weight);
            }
            for (int i = 0; i < joints.Length; i++)
                if (joints[i]) joints[i].localRotation = rotations[i];
        }
    }
}
