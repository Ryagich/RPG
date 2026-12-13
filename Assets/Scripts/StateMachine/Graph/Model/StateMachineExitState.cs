using UnityEngine;

namespace StateMachine.Graph.Model
{
    /// <summary>
    /// A subgraph boundary. Incoming transitions own their conditions and actions; this
    /// node only identifies the destination in the graph containing the subgraph.
    /// </summary>
    public sealed class StateMachineExitState : State
    {
        [SerializeField] private State targetState;

        public State TargetState => targetState;

        public void SetTargetState(State value) => targetState = value;
    }
}
