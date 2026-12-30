using UnityEngine;

namespace Driving
{
    // Use the same bones and clothing throughout the transition. The coat corrective
    // flattens the back of the hem against the boards as the knees bend.
    internal sealed class BenchRestPose
    {
        readonly Transform root, hips, spine, head;
        readonly SkinnedMeshRenderer skin;
        readonly CharacterLod lod;
        readonly (Transform joint, Quaternion seated)[] joints;
        readonly Vector3 seatedHips;
        readonly Transform[] arms;

        internal BenchRestPose(WalkingPlayer actor)
        {
            root = actor.transform;
            skin = actor.visual.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.quality = SkinQuality.Bone4;
            lod = skin.GetComponent<CharacterLod>();
            if (lod) lod.Far.quality = skin.quality;
            hips = actor.animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = actor.animator.GetBoneTransform(HumanBodyBones.Spine);
            head = actor.animator.GetBoneTransform(HumanBodyBones.Head);
            arms = new[] { actor.animator.GetBoneTransform(HumanBodyBones.LeftLowerArm),
                actor.animator.GetBoneTransform(HumanBodyBones.RightLowerArm) };
            var reference = Resources.Load<GameObject>("Grandmother");
            var sitting = reference.GetComponentInChildren<SkinnedMeshRenderer>().bones;
            var walking = skin.bones;
            joints = new (Transform, Quaternion)[walking.Length];
            for (int i = 0; i < walking.Length; i++)
            {
                var joint = walking[i];
                var target = sitting[i];
                if (joint.name != target.name) throw new System.InvalidOperationException("Grandmother rigs differ");
                joints[i] = (joint, target.localRotation);
                if (joint == hips) seatedHips = reference.transform.InverseTransformPoint(target.position);
            }
        }

        internal void Reset()
        {
            if (skin) SetCoat(0);
        }

        internal void Apply(float progress, Vector3 seatOrigin, float time)
        {
            float t = Mathf.SmoothStep(0, 1, progress);
            float lean = 4 * t * (1 - t);
            foreach (var (bone, target) in joints)
                bone.localRotation = Quaternion.Slerp(bone.localRotation, target, t);
            var end = seatOrigin + root.rotation * seatedHips;
            hips.position = Vector3.Lerp(hips.position, end, t) + root.forward * (.065f * lean)
                + Vector3.up * (.031f * lean - .01f * t);
            spine.rotation = Quaternion.AngleAxis(20 * lean + t * Mathf.Sin(time * 1.59f), root.right) * spine.rotation;
            head.rotation = Quaternion.AngleAxis(-12 * lean, root.right) *
                Quaternion.AngleAxis(t * (12 + 9 * Mathf.Sin(time * .65f)), Vector3.up) * head.rotation;
            foreach (var arm in arms)
                arm.rotation = Quaternion.AngleAxis(-50 * lean, root.right) * arm.rotation;
            SetCoat(t * 100);
        }

        void SetCoat(float weight)
        {
            skin.SetBlendShapeWeight(0, weight);
            if (lod) lod.Far.SetBlendShapeWeight(0, weight);
        }
    }
}
