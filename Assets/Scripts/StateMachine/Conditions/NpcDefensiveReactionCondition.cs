using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Conditions
{
    [CreateAssetMenu(fileName = "NpcDefensiveReactionCondition", menuName = "configs/StateMachine/Conditions/NPC Defensive Reaction")]
    public sealed class NpcDefensiveReactionCondition : BaseCondition
    {
        public override bool IsCondition(StateMachineContext context) =>
            context?.GetService<NpcCombatService>()?.DefensiveReactionRequested == true;
    }
}
