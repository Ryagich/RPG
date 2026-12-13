using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Conditions
{
    [CreateAssetMenu(fileName = "NpcLastKnownLookCompletedCondition", menuName = "configs/StateMachine/Conditions/NPC Last Known Look Completed")]
    public sealed class NpcLastKnownLookCompletedCondition : BaseCondition
    {
        public override bool IsCondition(StateMachineContext context)
        {
            return context != null
                   && context.TryGetValue<bool>(NpcCombatStateKeys.LastKnownLookCompleted, out var completed)
                   && completed;
        }
    }
}
