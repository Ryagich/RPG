using StateMachine;
using StateMachine.Graph.Model;

namespace Tests.EditorFixtures
{
    /// <summary>Observes transition actions without requiring a game scene or services.</summary>
    public sealed class StateMachineSubgraphTestAction : ActionOnTransitionBase
    {
        public const string CountKey = "StateMachineSubgraphTests.ActionCount";

        public override void DoAction(StateMachineContext context)
        {
            context.TryGetValue<int>(CountKey, out int count);
            context.SetValue(CountKey, count + 1);
        }
    }
}
