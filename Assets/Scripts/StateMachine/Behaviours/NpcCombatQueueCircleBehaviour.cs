using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Behaviours
{
    [CreateAssetMenu(fileName = "NpcCombatQueueCircleBehaviour", menuName = "configs/StateMachine/Behaviours/NPC Combat Queue Circle")]
    public sealed class NpcCombatQueueCircleBehaviour : BaseBehaviour
    {
        public override void Enter(StateMachineContext context)
        {
            context?.GetService<NpcNavMeshController>()?.SetFacingLocked(true);
            context?.SetValue(NpcCombatStateKeys.CombatMoveCompleted, false);
            context?.SetValue(NpcCombatStateKeys.QueueRepositionTimer, 0f);
            NpcCombatMoveProgress.Reset(context);
            var combat = context?.GetService<NpcCombatService>();
            combat?.TrySelectQueueCircleDestination();
            Move(context);
        }

        public override void Logic(StateMachineContext context)
        {
            Move(context);
        }

        public override void Exit(StateMachineContext context)
        {
            context?.RemoveValue(NpcCombatStateKeys.CombatMoveCompleted);
            context?.RemoveValue(NpcCombatStateKeys.QueueRepositionTimer);
            NpcCombatMoveProgress.Clear(context);
            context?.GetService<NpcCombatService>()?.ClearCombatMoveDestination();
        }

        private static void Move(StateMachineContext context)
        {
            var combat = context?.GetService<NpcCombatService>();
            var nav = context?.GetService<NpcNavMeshController>();
            if (combat == null || nav == null || context.Owner == null)
            {
                return;
            }

            if (!combat.HasCombatMoveDestination)
            {
                nav.Stop();
                combat.FaceTarget();
                context.TryGetValue<float>(NpcCombatStateKeys.QueueRepositionTimer, out var timer);
                timer += context.DeltaTime;
                context.SetValue(NpcCombatStateKeys.QueueRepositionTimer, timer);
                if (timer >= (context.GetService<NpcCombatConfig>()?.QueueRepositionDelay ?? 1f))
                {
                    context.SetValue(NpcCombatStateKeys.QueueRepositionTimer, 0f);
                    combat.TrySelectQueueCircleDestination();
                }
                return;
            }

            combat.FaceTarget();
            var config = context.GetService<NpcCombatConfig>();
            var reachedDistance = config?.CombatMoveReachedDistance ?? 0.45f;
            if (Vector3.Distance(context.Owner.transform.position, combat.CombatMoveDestination) <= reachedDistance)
            {
                nav.Stop();
                combat.ClearCombatMoveDestination();
                NpcCombatMoveProgress.Reset(context);
                return;
            }

            if (NpcCombatMoveProgress.IsStuck(context, config))
            {
                combat.ClearCombatMoveDestination();
                NpcCombatMoveProgress.Reset(context);
                return;
            }

            if (nav.MoveTo(combat.CombatMoveDestination, stoppingDistance: reachedDistance))
            {
                return;
            }

            combat.ClearCombatMoveDestination();
            NpcCombatMoveProgress.Reset(context);
        }
    }
}
