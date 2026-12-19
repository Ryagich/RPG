using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Conditions
{
    [CreateAssetMenu(menuName = "configs/StateMachine/Conditions/NPC Idle Action Finished")]
    public sealed class NpcIdleActionFinishedCondition : BaseCondition
    {
        public override bool IsCondition(StateMachineContext context)
        {
            var controller = context.GetService<NpcIdleAnimationController>();
            return controller != null && !controller.Requested;
        }
    }
}
