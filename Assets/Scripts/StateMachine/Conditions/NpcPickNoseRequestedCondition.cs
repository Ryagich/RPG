using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Conditions
{
    [CreateAssetMenu(menuName = "configs/StateMachine/Conditions/NPC Pick Nose Requested")]
    public sealed class NpcPickNoseRequestedCondition : BaseCondition
    {
        [SerializeField] private bool requested = true;
        public override bool IsCondition(StateMachineContext context)
        {
            var controller = context.GetService<NpcIdleAnimationController>();
            return controller != null &&
                   (controller.Requested && controller.RequestedAnimation == Dialogue.DialogueAnimation.PickNose) == requested;
        }
    }
}
