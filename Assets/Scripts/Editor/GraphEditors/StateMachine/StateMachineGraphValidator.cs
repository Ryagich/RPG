using System.Collections.Generic;
using System.Linq;
using EditorTools;
using StateMachine.Graph.Model;
using UnityEditor;

namespace StateMachine.Graph.Editor
{
    /// <summary>Validates graph boundaries as well as the ordinary state-machine links.</summary>
    internal static class StateMachineGraphValidator
    {
        public static IReadOnlyList<GraphEditorValidationIssue> Validate(
            StateMachineGraph graph, StateMachineGraph parent = null)
        {
            var issues = new List<GraphEditorValidationIssue>();
            ValidateGraph(graph, parent, issues, new HashSet<StateMachineGraph>());
            return issues;
        }

        private static void ValidateGraph(StateMachineGraph graph, StateMachineGraph parent,
            List<GraphEditorValidationIssue> issues, HashSet<StateMachineGraph> visited)
        {
            if (graph == null) return;
            if (!visited.Add(graph))
            {
                issues.Add(Error($"Graph '{graph.name}' is reused or forms a nesting cycle."));
                return;
            }

            var states = new HashSet<State>();
            foreach (Node node in graph.Nodes ?? Enumerable.Empty<Node>())
            {
                if (node?.State == null || !AssetDatabase.Contains(node.State))
                    issues.Add(Error($"Graph '{graph.name}' contains a missing state asset."));
                else if (!states.Add(node.State))
                    issues.Add(Error($"State '{node.State.name}' appears more than once in '{graph.name}'."));
            }

            State start = graph.GetEntryState();
            if (start == null || !states.Contains(start))
                issues.Add(Error($"Graph '{graph.name}' has no start state."));

            var parentStates = new HashSet<State>((parent?.Nodes ?? new List<Node>())
                .Where(node => node?.State != null).Select(node => node.State));
            foreach (State state in states)
            {
                if (state is StateMachineExitState exit)
                {
                    if (!AssetDatabase.IsSubAsset(exit) ||
                        AssetDatabase.GetAssetPath(exit) != AssetDatabase.GetAssetPath(graph))
                        issues.Add(Error($"Exit '{exit.name}' is not owned by its subgraph asset."));
                    if (parent == null)
                        issues.Add(Error($"Exit '{exit.name}' is not inside a subgraph."));
                    else if (exit.TargetState == null)
                        issues.Add(Error($"Exit '{exit.name}' has no destination in its parent graph."));
                    else if (!parentStates.Contains(exit.TargetState))
                        issues.Add(Error($"Exit '{exit.name}' targets a state outside its parent graph."));
                    if (!StateGraphStructureOperations.HasIncomingReference(graph, exit))
                        issues.Add(Warning($"No transition inside '{graph.name}' leads to exit '{exit.name}'."));
                    ValidateControlNode(state, issues);
                    continue;
                }

                if (state is StateMachineSubgraphState subgraph)
                {
                    ValidateControlNode(state, issues);
                    if (subgraph.Graph == null || !AssetDatabase.Contains(subgraph.Graph))
                        issues.Add(Error($"Subgraph '{subgraph.name}' has no graph asset."));
                    else
                    {
                        if (AssetDatabase.GetAssetPath(subgraph.Graph) != AssetDatabase.GetAssetPath(subgraph))
                            issues.Add(Error($"Graph for '{subgraph.name}' is not owned by its subgraph asset."));
                        ValidateGraph(subgraph.Graph, graph, issues, visited);
                    }
                    continue;
                }

                foreach (BaseBehaviour behaviour in state.Behaviours ?? Enumerable.Empty<BaseBehaviour>())
                {
                    if (behaviour == null || !AssetDatabase.Contains(behaviour))
                        issues.Add(Error($"State '{state.name}' contains a missing behaviour asset."));
                }

                foreach (Transition transition in state.Transitions ?? Enumerable.Empty<Transition>())
                {
                    if (transition == null || !AssetDatabase.Contains(transition))
                        issues.Add(Error($"State '{state.name}' contains a missing transition."));
                    else if (transition.TargetState == null)
                        issues.Add(Error($"Transition '{transition.name}' has no target."));
                    else if (!states.Contains(transition.TargetState))
                        issues.Add(Error($"Transition '{transition.name}' targets a state outside '{graph.name}'."));
                }
            }

            if (start == null || !states.Contains(start)) return;
            var reachable = new HashSet<State> { start };
            var pending = new Queue<State>();
            pending.Enqueue(start);
            while (pending.Count > 0)
                foreach (State target in StateGraphStructureOperations.GetOutgoingTargets(pending.Dequeue()))
                    if (states.Contains(target) && reachable.Add(target)) pending.Enqueue(target);

            foreach (State state in states.Where(state => !reachable.Contains(state)))
                issues.Add(Warning($"State '{state.name}' is unreachable from the start of '{graph.name}'."));
        }

        private static void ValidateControlNode(State state, List<GraphEditorValidationIssue> issues)
        {
            if ((state.Behaviours != null && state.Behaviours.Count > 0) ||
                (state.Transitions != null && state.Transitions.Count > 0))
                issues.Add(Error($"Control node '{state.name}' must not contain behaviours or transitions."));
        }

        private static GraphEditorValidationIssue Error(string message) =>
            new(GraphEditorValidationSeverity.Error, message);

        private static GraphEditorValidationIssue Warning(string message) =>
            new(GraphEditorValidationSeverity.Warning, message);
    }
}
