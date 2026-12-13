using System.Collections.Generic;
using System.Linq;
using StateMachine.Graph.Model;
using UnityEditor;

namespace StateMachine.Graph.Editor
{
    /// <summary>Queries and repairs state-machine graph-container invariants outside window UI.</summary>
    internal static class StateGraphStructureOperations
    {
        public static bool EnsureNodes(StateMachineGraph graph)
        {
            if (graph == null || graph.Nodes != null) return false;
            graph.Nodes = new List<Node>();
            return true;
        }

        public static bool RemoveMissingNodes(StateMachineGraph graph)
        {
            if (graph?.Nodes == null) return false;
            bool changed = false;
            for (int index = graph.Nodes.Count - 1; index >= 0; index--)
            {
                Node node = graph.Nodes[index];
                if (node == null || node.State == null || !AssetDatabase.Contains(node.State))
                {
                    graph.Nodes.RemoveAt(index);
                    changed = true;
                }
            }

            return changed;
        }

        public static State GetStartState(StateMachineGraph graph) =>
            graph != null ? graph.GetEntryState() : null;

        public static bool ContainsState(StateMachineGraph graph, State state) =>
            graph?.Nodes != null && graph.Nodes.Any(node => node?.State == state);

        public static bool IsStartNode(StateMachineGraph graph, Node node) =>
            node?.State != null && node.State == GetStartState(graph);

        public static IEnumerable<StateMachineExitState> GetExits(StateMachineSubgraphState subgraph) =>
            subgraph?.Graph?.Nodes == null
                ? Enumerable.Empty<StateMachineExitState>()
                : subgraph.Graph.Nodes.Select(node => node?.State).OfType<StateMachineExitState>()
                    .Where(exit => exit != null);

        public static IEnumerable<State> GetOutgoingTargets(State state)
        {
            if (state is StateMachineExitState || state == null)
                return Enumerable.Empty<State>();
            if (state is StateMachineSubgraphState subgraph)
                return GetExits(subgraph).Select(exit => exit.TargetState).Where(target => target != null);
            return (state.Transitions ?? new List<Transition>())
                .Where(transition => transition != null && transition.TargetState != null)
                .Select(transition => transition.TargetState);
        }

        public static bool HasIncomingReference(StateMachineGraph graph, State target) =>
            graph?.Nodes != null && target != null && graph.Nodes
                .Where(node => node?.State != null)
                .Any(node => GetOutgoingTargets(node.State).Contains(target));

        public static bool IsOrphanState(StateMachineGraph graph, State state)
        {
            if (graph?.Nodes == null || state == null || GetStartState(graph) == state) return false;
            return !HasIncomingReference(graph, state);
        }
    }
}
