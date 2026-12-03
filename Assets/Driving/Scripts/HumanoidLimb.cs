using UnityEngine;

namespace Driving
{
    // Bend each two-bone chain in the plane defined by its knee or elbow direction.
    internal struct HumanoidLimb
    {
        Transform upper, lower, end;
        public readonly Quaternion RestRotation;

        public HumanoidLimb(Animator rig, HumanBodyBones a, HumanBodyBones b, HumanBodyBones c)
        {
            upper = rig.GetBoneTransform(a);
            lower = rig.GetBoneTransform(b);
            end = rig.GetBoneTransform(c);
            RestRotation = Quaternion.Inverse(rig.transform.rotation) * end.rotation;
        }

        public void Reach(Vector3 target, Vector3 bend, float weight)
        {
            if (weight <= 0f) return;
            var originalUpper = upper.rotation;
            var originalLower = lower.localRotation;
            var delta = target - upper.position;
            var axis = delta.normalized;
            float a = Vector3.Distance(upper.position, lower.position);
            float b = Vector3.Distance(lower.position, end.position);
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a-b)+.0001f, a+b-.0001f);
            float along = (a*a-b*b+d*d)/(2f*d);
            float height = Mathf.Sqrt(Mathf.Max(0f, a*a-along*along));
            var pole = Vector3.ProjectOnPlane(bend, axis).normalized;
            var elbow = upper.position + axis*along + pole*height;
            var tip = upper.position + axis*d;
            upper.rotation = Quaternion.FromToRotation(lower.position-upper.position, elbow-upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position-lower.position, tip-lower.position) * lower.rotation;
            upper.rotation = Quaternion.Slerp(originalUpper, upper.rotation, weight);
            lower.localRotation = Quaternion.Slerp(originalLower, lower.localRotation, weight);
        }

        public void OrientPalm(Vector3 fingers, Vector3 thumbSide, Quaternion? palmFrame, float weight)
        {
            if (!palmFrame.HasValue || weight <= 0f) return;
            var rotation = Quaternion.LookRotation(fingers, thumbSide) * Quaternion.Inverse(palmFrame.Value);
            end.rotation = Quaternion.Slerp(end.rotation, rotation, weight);
        }

        public void RotateEnd(Quaternion rotation, float weight)
        {
            end.rotation = Quaternion.Slerp(end.rotation, rotation * RestRotation, weight);
        }
    }
}
