using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Behaviours
{
    [CreateAssetMenu(fileName = "NpcCombatEntryBehaviour", menuName = "configs/StateMachine/Behaviours/NPC Combat Entry")]
    public sealed class NpcCombatEntryBehaviour : BaseBehaviour
    {
        public override void Enter(StateMachineContext context) => RememberOrigin(context);

        internal static void RememberOrigin(StateMachineContext context)
        {
            if (context?.Owner == null || context.TryGetValue<Vector3>(NpcCombatStateKeys.EngagementOriginPosition, out _))
                return;

            context.SetValue(NpcCombatStateKeys.EngagementOriginPosition, context.Owner.transform.position);
            context.SetValue(NpcCombatStateKeys.EngagementOriginRotation, context.Owner.transform.rotation);
        }
    }
}
