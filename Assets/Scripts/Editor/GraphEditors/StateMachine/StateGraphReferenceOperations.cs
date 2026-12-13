using System.Collections.Generic;
using System.Linq;
using EditorTools;
using StateMachine.Graph.Model;
using UnityEditor;

namespace StateMachine.Graph.Editor
{
    /// <summary>
    /// Maintains state-machine graph references and owned transition assets independently
    /// from editor-window interaction flow.
    /// </summary>
    internal static class StateGraphReferenceOperations
    {
        public static void RemoveIncomingReferences(StateMachineGraph graph, State target)
        {
            UpdateIncomingReferences(graph, target, null, "Remove state reference");
        }

        public static void ReplaceIncomingReferences(StateMachineGraph graph, State oldState, State newState)
        {
            if (oldState != newState)
            {
                UpdateIncomingReferences(graph, oldState, newState, "Replace state reference");
            }
        }

        /// <summary>
        /// Deletes only transition assets that cease to have project-wide references when the
        /// owning State is removed. Shared transition assets are intentionally retained.
        /// </summary>
        public static void DeleteUnsharedTransitions(State state)
        {
            if (state == null)
            {
                return;
            }

            EnsureTransitions(state);
            foreach (Transition transition in state.Transitions.ToList())
            {
                if (transition != null && StateGraphTransitionReferenceIndex.CountReferencesOutside(state, transition) == 0)
                {
                    GraphEditorAssetService.DeleteAsset(transition, "Delete state transition");
                }
            }

            GraphEditorAssetService.MarkDirty(state, "Remove state transition references");
            state.Transitions.Clear();
        }

        public static bool CanDeleteTransitionAsset(Transition transition) =>
            transition != null && StateGraphTransitionReferenceIndex.CountReferencesOutside(null, transition) == 0;

        /// <summary>Protect an embedded exit from references owned outside its graph.</summary>
        public static bool HasExternalReferences(StateMachineGraph graph, State target)
        {
            var localStates = new HashSet<State>(graph.Nodes.Where(node => node?.State != null).Select(node => node.State));
            var localTransitions = new HashSet<Transition>(localStates
                .Where(state => state is not StateMachineSubgraphState && state is not StateMachineExitState)
                .SelectMany(state => state.Transitions ?? new List<Transition>())
                .Where(transition => transition != null));
            var localExits = new HashSet<StateMachineExitState>(localStates.OfType<StateMachineSubgraphState>()
                .SelectMany(StateGraphStructureOperations.GetExits));

            foreach (string guid in AssetDatabase.FindAssets("t:Transition"))
            {
                foreach (Transition transition in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)).OfType<Transition>())
                    if (transition.TargetState == target && !localTransitions.Contains(transition)) return true;
            }

            foreach (string guid in AssetDatabase.FindAssets("t:State"))
            {
                foreach (State state in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)).OfType<State>())
                {
                    if (state is StateMachineExitState exit && exit.TargetState == target && !localExits.Contains(exit))
                        return true;
                    if (!localStates.Contains(state) && state.Transitions != null && state.Transitions.Any(
                            transition => transition != null && transition.TargetState == target))
                        return true;
                }
            }
            return false;
        }

        private static void UpdateIncomingReferences(
            StateMachineGraph graph,
            State oldState,
            State newState,
            string undoLabel)
        {
            if (graph?.Nodes == null || oldState == null)
            {
                return;
            }

            foreach (Node node in graph.Nodes)
            {
                State state = node?.State;
                if (state == null)
                {
                    continue;
                }

                if (state is StateMachineSubgraphState subgraph)
                {
                    foreach (StateMachineExitState exit in StateGraphStructureOperations.GetExits(subgraph))
                    {
                        if (exit.TargetState != oldState) continue;
                        GraphEditorAssetService.MarkDirty(exit, undoLabel);
                        exit.SetTargetState(newState);
                    }
                    continue;
                }

                if (state is StateMachineExitState) continue;
                EnsureTransitions(state);
                foreach (Transition transition in state.Transitions)
                {
                    if (transition != null && transition.TargetState == oldState)
                    {
                        GraphEditorAssetService.MarkDirty(transition, undoLabel);
                        transition.TargetState = newState;
                    }
                }
            }
        }

        private static void EnsureTransitions(State state) => state.Transitions ??= new List<Transition>();
    }
}
