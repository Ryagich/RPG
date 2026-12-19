using Dialogue;
using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Conditions
{
    [CreateAssetMenu(menuName = "configs/StateMachine/Conditions/NPC Idle Action Requested")]
    public sealed class NpcIdleActionRequestedCondition : BaseCondition
    {
        [SerializeField] private DialogueAnimation animation;
        public override bool IsCondition(StateMachineContext context)
        {
            var controller = context.GetService<NpcIdleAnimationController>();
            return controller != null && controller.Requested && controller.RequestedAnimation == animation;
        }
    }
}
