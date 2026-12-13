using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Behaviours
{
    [CreateAssetMenu(fileName = "NpcCombatAlertBehaviour", menuName = "configs/StateMachine/Behaviours/NPC Combat Alert")]
    public sealed class NpcCombatAlertBehaviour : BaseBehaviour
    {
        public override void Enter(StateMachineContext context)
        {
            if (context == null) return;
            context.GetService<NpcNavMeshController>()?.Stop();
            context.GetService<NpcNavMeshController>()?.SetFacingLocked(true);
            context.SetValue(NpcCombatStateKeys.CombatMoveCompleted, false);
            context.SetValue(NpcCombatStateKeys.CombatAlertTimer, 0f);
            if (context.Owner != null) context.SetValue(NpcCombatStateKeys.CombatAlertRotation, context.Owner.transform.rotation);
        }

        public override void Logic(StateMachineContext context)
        {
            if (context == null) return;
            context.GetService<NpcCombatService>()?.ScanForEnemy();
            context.TryGetValue<float>(NpcCombatStateKeys.CombatAlertTimer, out var timer);
            timer += context.DeltaTime;
            context.SetValue(NpcCombatStateKeys.CombatAlertTimer, timer);
            var config = context.GetService<NpcCombatConfig>();
            var duration = Mathf.Max(0.01f, config?.CombatAlertDuration ?? 2f);
            if (context.Owner != null && context.TryGetValue<Quaternion>(NpcCombatStateKeys.CombatAlertRotation, out var rotation))
                context.Owner.transform.rotation = rotation * Quaternion.Euler(0f, Mathf.Sin(timer / duration * Mathf.PI * 2f) * (config?.SearchLookAngle ?? 55f), 0f);
            if (timer >= duration) context.SetValue(NpcCombatStateKeys.CombatMoveCompleted, true);
        }

        public override void Exit(StateMachineContext context)
        {
            context?.RemoveValue(NpcCombatStateKeys.CombatMoveCompleted);
            context?.RemoveValue(NpcCombatStateKeys.CombatAlertTimer);
            context?.RemoveValue(NpcCombatStateKeys.CombatAlertRotation);
        }
    }
}
