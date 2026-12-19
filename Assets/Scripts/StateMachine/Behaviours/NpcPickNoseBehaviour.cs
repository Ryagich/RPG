using Container;
using NPC;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Behaviours
{
    [CreateAssetMenu(menuName = "configs/StateMachine/Behaviours/NPC Pick Nose")]
    public sealed class NpcPickNoseBehaviour : BaseBehaviour
    {
        public override void Enter(StateMachineContext context) => context.GetService<NpcIdleAnimationController>()?.Enter(context.GetService<NpcLifetimeScope>()?.PickNoseDuration ?? 0f);
        public override void Logic(StateMachineContext context)
        {
            var controller = context.GetService<NpcIdleAnimationController>();
            if (controller == null) return;
            if (controller.Requested && !controller.Active)
                controller.Enter(context.GetService<NpcLifetimeScope>()?.PickNoseDuration ?? 0f);
            controller.Tick(context.DeltaTime);
        }
        public override void Exit(StateMachineContext context) => context.GetService<NpcIdleAnimationController>()?.Cancel();
    }
}
