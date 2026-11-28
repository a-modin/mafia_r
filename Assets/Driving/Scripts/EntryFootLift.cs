using UnityEngine;
namespace Driving
{
    // The imported clip stays untouched; only its seated foot pose is adjusted.
    [RequireComponent(typeof(Animator))]
    public sealed class EntryFootLift : MonoBehaviour
    {
        public float Weight { get; set; }
        const float LiftMeters=.2f;
        Animator animator;
        void Awake() { animator=GetComponent<Animator>(); }
        void OnAnimatorIK(int layerIndex)
        {
            if(layerIndex!=0 || Weight<=0f || !animator || !animator.isHuman) return;
            Lift(AvatarIKGoal.LeftFoot,HumanBodyBones.LeftFoot);
            Lift(AvatarIKGoal.RightFoot,HumanBodyBones.RightFoot);
        }
        void Lift(AvatarIKGoal goal,HumanBodyBones bone)
        {
            var foot=animator.GetBoneTransform(bone);
            if(!foot) return;
            animator.SetIKPositionWeight(goal,Mathf.Clamp01(Weight));
            animator.SetIKPosition(goal,foot.position+Vector3.up*LiftMeters);
        }
    }
}
