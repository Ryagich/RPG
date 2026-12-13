using Combat;
using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Behaviours
{
    [CreateAssetMenu(fileName = "NpcCombatSearchLastKnownBehaviour", menuName = "configs/StateMachine/Behaviours/NPC Combat Search Last Known")]
    public sealed class NpcCombatSearchLastKnownBehaviour : BaseBehaviour
    {
        private sealed class SearchSession
        {
            public Vector3 Origin;
            public Vector3 Direction;
            public Vector3 Destination;
            public int NextPoint;
            public bool Looking;
            public Quaternion LookRotation;
        }

        public override void Enter(StateMachineContext context)
        {
            if (context == null) return;
            var combat = context.GetService<NpcCombatService>();
            context.GetService<NpcNavMeshController>()?.SetFacingLocked(true);
            combat?.TryPrepareWeapon();
            context.SetValue(NpcCombatStateKeys.LastKnownLookTimer, 0f);
            context.SetValue(NpcCombatStateKeys.LastKnownLookCompleted, false);
            var origin = combat != null ? combat.LastKnownTargetPosition : Vector3.zero;
            var direction = context.Owner != null ? origin - context.Owner.transform.position : Vector3.forward;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f) direction = context.Owner != null ? context.Owner.transform.forward : Vector3.forward;
            context.SetValue(NpcCombatStateKeys.SearchSession, new SearchSession
            {
                Origin = origin,
                Destination = origin,
                Direction = direction.normalized
            });
            NpcCombatMoveProgress.Reset(context);
        }

        public override void Logic(StateMachineContext context)
        {
            var combat = context?.GetService<NpcCombatService>();
            if (combat == null || !combat.HasLastKnownTargetPosition || context.Owner == null ||
                !context.TryGetValue<SearchSession>(NpcCombatStateKeys.SearchSession, out var session))
            {
                context?.SetValue(NpcCombatStateKeys.LastKnownLookCompleted, true);
                return;
            }

            var config = context.GetService<NpcCombatConfig>();
            var nav = context.GetService<NpcNavMeshController>();
            var reached = config?.LastKnownReachedDistance ?? 1.2f;
            var offset = context.Owner.transform.position - session.Destination;
            offset.y = 0f;
            if (!session.Looking && offset.magnitude > reached)
            {
                nav?.MoveTo(session.Destination, stoppingDistance: reached);
                combat.FaceLastKnownPosition();
                if (context.GetService<CharacterActionState>()?.IsActionBlocked == true || nav?.IsActionMovementLocked == true)
                {
                    NpcCombatMoveProgress.Reset(context);
                    return;
                }
                if (NpcCombatMoveProgress.IsStuck(context, config)) Advance(context, session, config, nav);
                return;
            }

            if (!session.Looking)
            {
                nav?.Stop();
                session.Looking = true;
                session.LookRotation = context.Owner.transform.rotation;
                context.SetValue(NpcCombatStateKeys.LastKnownLookTimer, 0f);
            }

            context.TryGetValue<float>(NpcCombatStateKeys.LastKnownLookTimer, out var timer);
            timer += context.DeltaTime;
            context.SetValue(NpcCombatStateKeys.LastKnownLookTimer, timer);
            var duration = Mathf.Max(0.01f, config?.LookAtLastKnownDuration ?? 2f);
            var angle = config?.SearchLookAngle ?? 55f;
            context.Owner.transform.rotation = session.LookRotation * Quaternion.Euler(0f, Mathf.Sin(timer / duration * Mathf.PI * 2f) * angle, 0f);
            if (timer >= duration) Advance(context, session, config, nav);
        }

        private static void Advance(StateMachineContext context, SearchSession session, NpcCombatConfig config, NpcNavMeshController nav)
        {
            var count = Mathf.Clamp(config?.SearchAdditionalPoints ?? 2, 0, 2);
            var radius = config?.SearchPointRadius ?? 2.5f;
            while (nav != null && session.NextPoint < count)
            {
                var angle = session.NextPoint++ % 2 == 0 ? 90f : -90f;
                var destination = session.Origin + Quaternion.Euler(0f, angle, 0f) * session.Direction * radius;
                if (!nav.MoveTo(destination, stoppingDistance: config?.LastKnownReachedDistance ?? 1.2f)) continue;
                session.Destination = destination;
                session.Looking = false;
                NpcCombatMoveProgress.Reset(context);
                return;
            }
            nav?.Stop();
            context.SetValue(NpcCombatStateKeys.LastKnownLookCompleted, true);
        }

        public override void Exit(StateMachineContext context)
        {
            context?.RemoveValue(NpcCombatStateKeys.LastKnownLookTimer);
            context?.RemoveValue(NpcCombatStateKeys.LastKnownLookCompleted);
            context?.RemoveValue(NpcCombatStateKeys.SearchSession);
            NpcCombatMoveProgress.Clear(context);
        }
    }
}
