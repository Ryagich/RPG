using EditorTools;
using System.Linq;
using StateMachine.Graph.Model;
using UnityEditor;
using UnityEngine;

namespace StateMachine.Graph.Editor
{
    /// <summary>Performs asset and graph mutations without owning window interaction state.</summary>
    internal static class StateMachineGraphEditorCommands
    {
        public static StateMachineGraph CreateGraph()
        {
            var graph = ScriptableObject.CreateInstance<StateMachineGraph>();
            GraphEditorAssetService.CreateProjectAsset(graph, "NewStateMachineGraph.asset", "Create state machine graph");
            return graph;
        }

        public static bool TryCreateState(StateMachineGraph graph, string folderPath, Vector2 position, out Node node)
        {
            node = null;
            if (graph == null || !GraphEditorAssetService.EnsureFolderExists(folderPath, "Please specify the folder for saving states."))
            {
                return false;
            }

            StateGraphStructureOperations.EnsureNodes(graph);
            var state = ScriptableObject.CreateInstance<State>();
            GraphEditorAssetService.CreateAsset(state, folderPath, $"State_{graph.Nodes.Count}.asset", "Create state");
            node = new Node(state) { Position = position };
            GraphEditorAssetService.MarkDirty(graph, "Add state node");
            graph.Nodes.Add(node);
            return true;
        }

        public static bool TryCreateSubgraph(StateMachineGraph parent, string folderPath, Vector2 position, out Node node)
        {
            node = null;
            if (parent == null || !AssetDatabase.Contains(parent) ||
                !GraphEditorAssetService.EnsureFolderExists(folderPath, "Please specify the folder for saving states."))
                return false;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create subgraph");
            StateGraphStructureOperations.EnsureNodes(parent);
            var subgraph = ScriptableObject.CreateInstance<StateMachineSubgraphState>();
            // The subgraph is an independent project asset, just like a state retained
            // after its graph node is removed. Undo/redo owns the parent graph link;
            // keeping the asset stable avoids recreating a main asset and its subassets
            // with mismatched identities during redo.
            GraphEditorAssetService.CreateAsset(subgraph, folderPath, "Subgraph.asset", "Create subgraph",
                registerCreationUndo: false);
            var innerGraph = ScriptableObject.CreateInstance<StateMachineGraph>();
            innerGraph.name = "Graph";
            AssetDatabase.AddObjectToAsset(innerGraph, subgraph);
            subgraph.SetGraph(innerGraph);
            EditorUtility.SetDirty(subgraph);
            node = new Node(subgraph) { Position = position };
            GraphEditorAssetService.MarkDirty(parent, "Add subgraph node");
            parent.Nodes.Add(node);
            EditorUtility.SetDirty(innerGraph);
            AssetDatabase.SaveAssets();
            Undo.CollapseUndoOperations(undoGroup);
            return true;
        }

        public static StateMachineExitState CreateExit(StateMachineSubgraphState subgraph)
        {
            StateMachineGraph graph = subgraph != null ? subgraph.Graph : null;
            if (graph == null || !AssetDatabase.Contains(graph) ||
                AssetDatabase.GetAssetPath(graph) != AssetDatabase.GetAssetPath(subgraph)) return null;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create subgraph exit");
            StateGraphStructureOperations.EnsureNodes(graph);
            var exit = ScriptableObject.CreateInstance<StateMachineExitState>();
            exit.name = ObjectNames.GetUniqueName(StateGraphStructureOperations.GetExits(subgraph)
                .Select(existing => existing.name).ToArray(), "Exit");
            AssetDatabase.AddObjectToAsset(exit, graph);
            Undo.RegisterCreatedObjectUndo(exit, "Create subgraph exit");
            GraphEditorAssetService.MarkDirty(graph, "Add subgraph exit");
            int index = graph.Nodes.Count;
            graph.Nodes.Add(new Node(exit) { Position = new Vector2(540f, 100f + index * 160f) });
            EditorUtility.SetDirty(exit);
            AssetDatabase.SaveAssets();
            Undo.CollapseUndoOperations(undoGroup);
            return exit;
        }

        public static bool RemoveExit(StateMachineGraph graph, StateMachineExitState exit)
        {
            if (graph?.Nodes == null || exit == null || !AssetDatabase.IsSubAsset(exit) ||
                AssetDatabase.GetAssetPath(graph) != AssetDatabase.GetAssetPath(exit) ||
                !graph.Nodes.Any(node => node?.State == exit) ||
                StateGraphReferenceOperations.HasExternalReferences(graph, exit))
                return false;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Remove subgraph exit");
            StateGraphReferenceOperations.RemoveIncomingReferences(graph, exit);
            GraphEditorAssetService.MarkDirty(graph, "Remove subgraph exit");
            graph.Nodes.RemoveAll(node => node?.State == exit);
            Undo.DestroyObjectImmediate(exit);
            AssetDatabase.SaveAssets();
            Undo.CollapseUndoOperations(undoGroup);
            return true;
        }

        public static bool TryCreateTransition(State state, string folderPath)
        {
            if (state == null || !GraphEditorAssetService.EnsureFolderExists(folderPath, "Please specify the folder for saving transitions."))
            {
                return false;
            }

            state.Transitions ??= new System.Collections.Generic.List<Transition>();
            var transition = ScriptableObject.CreateInstance<Transition>();
            GraphEditorAssetService.CreateAsset(
                transition,
                folderPath,
                $"{state.name}_Transition_{state.Transitions.Count}.asset",
                "Create state transition");
            GraphEditorAssetService.MarkDirty(state, "Add state transition");
            state.Transitions.Add(transition);
            return true;
        }

        public static Transition RemoveTransitionReference(State state, int index)
        {
            if (state?.Transitions == null || index < 0 || index >= state.Transitions.Count)
            {
                return null;
            }

            Transition transition = state.Transitions[index];
            GraphEditorAssetService.MarkDirty(state, "Remove state transition");
            state.Transitions.RemoveAt(index);
            return transition;
        }

        public static bool RemoveNode(StateMachineGraph graph, Node node)
        {
            if (graph?.Nodes == null || node == null || !graph.Nodes.Contains(node))
            {
                return false;
            }

            GraphEditorAssetService.MarkDirty(graph, "Delete state node");
            graph.Nodes.Remove(node);
            return true;
        }
    }
}
