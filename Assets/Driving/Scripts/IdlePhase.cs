using UnityEngine;

namespace Driving
{
    public sealed class IdlePhase : StateMachineBehaviour
    {
        static readonly int Offset = Animator.StringToHash("IdlePhase");
        static readonly System.Random Random = new System.Random();

        // Unity creates a separate behaviour for each animator. Keep its phase across stops.
        [System.NonSerialized] float? phase;

        public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            phase ??= (float)Random.NextDouble();
            animator.SetFloat(Offset, phase.Value);
        }
    }
}
