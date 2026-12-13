using StateMachine.Graph;
using UnityEngine;

namespace StateMachine.Graph.Model
{
    /// <summary>A control node whose entry is the first executable node of its graph.</summary>
    public sealed class StateMachineSubgraphState : State
    {
        [SerializeField] private StateMachineGraph graph;

        public StateMachineGraph Graph => graph;

        public void SetGraph(StateMachineGraph value) => graph = value;
    }
}
