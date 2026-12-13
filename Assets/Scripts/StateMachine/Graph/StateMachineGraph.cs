using System.Collections.Generic;
using System.Linq;
using StateMachine.Graph.Model;
using UnityEngine;

namespace StateMachine.Graph
{
    [CreateAssetMenu(fileName = "StateMachineGraph", menuName = "configs/StateMachine/Graph")]
    public class StateMachineGraph : ScriptableObject
    {
        public List<Node> Nodes = new();

        // Exits are created when an outer connection is added, possibly before the
        // subgraph has any executable states. They must never become its entry.
        public State GetEntryState() => Nodes?.FirstOrDefault(node =>
            node?.State != null && node.State is not StateMachineExitState)?.State;
    }
}
