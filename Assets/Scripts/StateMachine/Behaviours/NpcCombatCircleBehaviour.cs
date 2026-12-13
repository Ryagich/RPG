using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Behaviours
{
    [CreateAssetMenu(fileName = "NpcCombatCircleBehaviour", menuName = "configs/StateMachine/Behaviours/NPC Combat Circle")]
    public sealed class NpcCombatCircleBehaviour : BaseBehaviour
    {
        public override void Enter(StateMachineContext context)
        {
            context?.GetService<NpcNavMeshController>()?.SetFacingLocked(true);
            context?.SetValue(NpcCombatStateKeys.CombatMoveCompleted, false);
            NpcCombatMoveProgress.Reset(context);
            var combat = context?.GetService<NpcCombatService>();
            if (combat != null && !combat.HasCombatMoveDestination)
            {
                combat.TrySelectCombatManeuverDestination(NpcCombatManeuverKind.Circle);
            }

            Move(context);
        }

        public override void Logic(StateMachineContext context)
        {
            Move(context);
        }

        public override void Exit(StateMachineContext context)
        {
            context?.RemoveValue(NpcCombatStateKeys.CombatMoveCompleted);
            context?.RemoveValue(NpcCombatStateKeys.InitialCircleRequested);
            NpcCombatMoveProgress.Clear(context);
            context?.GetService<NpcCombatService>()?.ClearCombatMoveDestination();
        }

        private static void Move(StateMachineContext context) =>
            NpcCombatManeuverMovement.Move(context, retryBlockedPath: true);
    }

}
