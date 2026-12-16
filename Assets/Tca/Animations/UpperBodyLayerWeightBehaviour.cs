using UnityEngine;

namespace Tca.Animations
{
    /// <summary>
    /// Attached to states on the UpperBody override layer so that when the layer is idle ("Empty"),
    /// its weight releases to 0 and Base Layer locomotion/jump upper-body motion passes through in
    /// exact phase sync; when Attack or Eat enters, weight snaps to 1 immediately.
    /// </summary>
    public sealed class UpperBodyLayerWeightBehaviour : StateMachineBehaviour
    {
        [Tooltip("True for Empty/passthrough state (releases layer weight to 0). False for active UpperBody states like Attack/Eat (holds weight at 1).")]
        public bool releaseWeight = true;

        public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            if (layerIndex <= 0) return;
            if (!releaseWeight)
                animator.SetLayerWeight(layerIndex, 1f);
            else if (!animator.IsInTransition(layerIndex))
                animator.SetLayerWeight(layerIndex, 0f);
        }

        public override void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            if (layerIndex <= 0) return;
            if (!releaseWeight)
            {
                animator.SetLayerWeight(layerIndex, 1f);
                return;
            }

            if (animator.IsInTransition(layerIndex))
            {
                var next = animator.GetNextAnimatorStateInfo(layerIndex);
                if (!next.IsName("Empty"))
                {
                    // Transitioning from Empty -> Attack/Eat: enable full upper-body override immediately
                    animator.SetLayerWeight(layerIndex, 1f);
                }
                else
                {
                    // Transitioning from Attack/Eat -> Empty: fade upper-body weight smoothly back to Base Layer
                    float t = animator.GetAnimatorTransitionInfo(layerIndex).normalizedTime;
                    animator.SetLayerWeight(layerIndex, Mathf.Clamp01(1f - t));
                }
            }
            else
            {
                animator.SetLayerWeight(layerIndex, 0f);
            }
        }
    }
}
