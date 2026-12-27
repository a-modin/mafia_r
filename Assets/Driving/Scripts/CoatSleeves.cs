using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // The shared idle and walk clips let the hands sink inside a bulky overcoat.
    // Rotate from the shoulder only while the wrist passes beside the hip.
    [RequireComponent(typeof(Animator))]
    public sealed class CoatSleeves : MonoBehaviour
    {
        Animator rig;
        Transform hips, leftArm, rightArm, leftHand, rightHand;

        void Awake()
        {
            rig = GetComponent<Animator>();
            hips = rig.GetBoneTransform(Hips);
            leftArm = rig.GetBoneTransform(LeftUpperArm);
            rightArm = rig.GetBoneTransform(RightUpperArm);
            leftHand = rig.GetBoneTransform(LeftHand);
            rightHand = rig.GetBoneTransform(RightHand);
        }

        void LateUpdate()
        {
            if (!rig.isActiveAndEnabled) return;
            var state = rig.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName("Idle") && !state.IsName("Walk")) return;
            ClearHip(leftArm, leftHand, -transform.right);
            ClearHip(rightArm, rightHand, transform.right);
        }

        void ClearHip(Transform arm, Transform hand, Vector3 outward)
        {
            var offset = hand.position - hips.position;
            float depth = Mathf.Abs(Vector3.Dot(offset, transform.forward));
            float clearance = Mathf.Lerp(.32f, .22f, Mathf.InverseLerp(.08f, .27f, depth));
            float shift = Mathf.Clamp(clearance - Vector3.Dot(offset, outward), 0f, .125f);
            var reach = hand.position - arm.position;
            shift *= Mathf.InverseLerp(.24f, .45f, -Vector3.Dot(reach, transform.up));
            arm.rotation = Quaternion.FromToRotation(reach, reach + outward * shift) * arm.rotation;
        }
    }
}
