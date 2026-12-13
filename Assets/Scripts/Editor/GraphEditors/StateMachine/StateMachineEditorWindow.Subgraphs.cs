using System.Collections.Generic;
using System.Linq;
using EditorTools;
using StateMachine.Graph.Model;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace StateMachine.Graph.Editor
{
    public partial class StateMachineEditorWindow
    {
        private const float BreadcrumbHeight = 36f;
        private readonly Dictionary<StateMachineGraph, (float Zoom, Vector2 Pan)> graphViewports = new();

        private void BuildBreadcrumbBar()
        {
            breadcrumbBar = new ScrollView(ScrollViewMode.Horizontal) { name = "state-machine-breadcrumbs" };
            breadcrumbBar.style.height = BreadcrumbHeight;
            breadcrumbBar.style.flexShrink = 0;
            breadcrumbBar.horizontalScrollerVisibility = ScrollerVisibility.Auto;
            breadcrumbBar.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            breadcrumbBar.contentContainer.style.flexDirection = FlexDirection.Row;
            breadcrumbBar.contentContainer.style.alignItems = Align.Center;
            rootVisualElement.Insert(0, breadcrumbBar);
            toolkitControls.style.top = BreadcrumbHeight;
            UpdateBreadcrumbBar();
        }

        private void UpdateBreadcrumbBar()
        {
            if (breadcrumbBar == null) return;
            breadcrumbBar.Clear();
            if (rootGraph == null)
            {
                breadcrumbBar.Add(new Label("No graph selected"));
                return;
            }

            AddBreadcrumb(rootGraph.name, 0);
            for (int index = 0; index < graphPath.Count; index++)
            {
                breadcrumbBar.Add(new Label(" / "));
                StateMachineSubgraphState subgraph = graphPath[index];
                AddBreadcrumb(subgraph != null ? GetSubgraphName(subgraph) : "Missing", index + 1);
            }
            if (breadcrumbBar.contentContainer.childCount > 0)
            {
                VisualElement last = breadcrumbBar.contentContainer[breadcrumbBar.contentContainer.childCount - 1];
                breadcrumbBar.schedule.Execute(() =>
                {
                    if (breadcrumbBar != null && last.parent == breadcrumbBar.contentContainer)
                        breadcrumbBar.ScrollTo(last);
                });
            }
        }

        private void AddBreadcrumb(string name, int depth)
        {
            var button = new Button(() => NavigateToDepth(depth)) { text = name };
            button.SetEnabled(depth < graphPath.Count);
            breadcrumbBar.Add(button);
        }

        private static string GetSubgraphName(StateMachineSubgraphState subgraph) =>
            string.IsNullOrWhiteSpace(subgraph.Name) ? subgraph.name : subgraph.Name;

        private void SetRootGraph(StateMachineGraph graph)
        {
            rootGraph = graph;
            graphPath.Clear();
            SwitchGraph(graph);
        }

        private void EnterSubgraph(StateMachineSubgraphState subgraph)
        {
            if (subgraph?.Graph == null || currentGraph?.Nodes == null ||
                !currentGraph.Nodes.Any(node => node?.State == subgraph) ||
                graphPath.Contains(subgraph) || subgraph.Graph == rootGraph ||
                graphPath.Any(ancestor => ancestor != null && ancestor.Graph == subgraph.Graph))
                return;

            graphPath.Add(subgraph);
            SwitchGraph(subgraph.Graph);
        }

        private void NavigateToDepth(int depth)
        {
            if (depth < 0 || depth > graphPath.Count) return;
            graphPath.RemoveRange(depth, graphPath.Count - depth);
            SwitchGraph(depth == 0 ? rootGraph : graphPath[depth - 1].Graph);
        }

        private void RestoreGraphPath()
        {
            graphPath ??= new List<StateMachineSubgraphState>();
            if (rootGraph == null) rootGraph = currentGraph;
            StateMachineGraph graph = rootGraph;
            var visited = new HashSet<StateMachineGraph>();
            if (graph != null) visited.Add(graph);
            int valid = 0;
            foreach (StateMachineSubgraphState subgraph in graphPath)
            {
                if (graph?.Nodes == null || subgraph == null || subgraph.Graph == null ||
                    !graph.Nodes.Any(node => node?.State == subgraph) || !visited.Add(subgraph.Graph))
                    break;
                graph = subgraph.Graph;
                valid++;
            }
            if (valid < graphPath.Count) graphPath.RemoveRange(valid, graphPath.Count - valid);
            currentGraph = graph;
        }

        private void HandleUndoRedo()
        {
            RestoreGraphPath();
            SwitchGraph(currentGraph);
        }

        private void SwitchGraph(StateMachineGraph graph)
        {
            CancelTargetSelection(false);
            if (currentGraph != graph)
            {
                if (currentGraph != null) graphViewports[currentGraph] = (zoom, panOffset);
                if (graph != null && graphViewports.TryGetValue(graph, out var viewport))
                {
                    zoom = viewport.Zoom;
                    panOffset = viewport.Pan;
                }
                else
                {
                    zoom = 1f;
                    panOffset = Vector2.zero;
                }
            }
            currentGraph = graph;
            activeConnectionNode = null;
            expandedNodes.Clear();
            graphStructureDirty = true;
            graphValidationDirty = true;
            nodeRects.Clear();
            stateToNodeLookup.Clear();
            InvalidateConnectionRouteCache();
            UpdateBreadcrumbBar();
            RefreshToolkitCanvas(true);
        }

        private void CreateNewSubgraph()
        {
            if (StateMachineGraphEditorCommands.TryCreateSubgraph(
                    currentGraph, statesFolderPath, GetCenteredNodePosition(NodeSize), out _))
            {
                graphValidationDirty = true;
                RefreshToolkitCanvas(true);
            }
        }

        private void DrawSubgraphNode(Node node, StateMachineSubgraphState subgraph)
        {
            if (subgraph.Graph == null)
            {
                EditorGUILayout.HelpBox("Subgraph contents are missing.", MessageType.Error);
                return;
            }

            SerializedObject serialized = new(subgraph);
            serialized.Update();
            SerializedProperty nameProperty = serialized.FindProperty("<Name>k__BackingField");
            if (nameProperty != null) EditorGUILayout.PropertyField(nameProperty, new GUIContent("Name"));
            if (serialized.ApplyModifiedProperties())
            {
                MarkDirty(subgraph);
                UpdateBreadcrumbBar();
                toolkitCanvas?.RequestNodeContentRepaint(node);
            }

            if (DrawButton("Enter Subgraph"))
            {
                EnterSubgraph(subgraph);
                GUIUtility.ExitGUI();
            }

            if (DrawButton(IsStartNode(node) ? "Start State" : "Set As Start")) MoveNodeToFront(node);
            EditorGUILayout.LabelField("Exits", MiniBoldLabelStyle);
            var exits = StateGraphStructureOperations.GetExits(subgraph).ToList();
            if (exits.Count == 0) EditorGUILayout.LabelField("- none -", MiniLabelStyle);
            foreach (StateMachineExitState exit in exits)
            {
                EditorGUILayout.BeginVertical(HelpBoxStyle);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(exit.name, MiniBoldLabelStyle);
                if (DrawMiniButton("X", GUILayout.Width(22f)))
                {
                    DeleteSubgraphExit(subgraph, exit, true);
                }
                bool pick = DrawMiniButton("O", GUILayout.Width(22f));
                if (connectionPresenter.RecordTransitionPicker(exit, GUILayoutUtility.GetLastRect()))
                    toolkitCanvas?.RequestConnectionRepaint();
                if (pick)
                {
                    isSelectingTargetNode = true;
                    pendingTransition = null;
                    pendingExit = exit;
                    sourceNodeForSelection = node;
                    RefreshToolkitCanvas();
                }
                EditorGUILayout.EndHorizontal();

                EditorGUI.BeginChangeCheck();
                State target = (State)EditorGUILayout.ObjectField("Target", exit.TargetState, typeof(State), false);
                if (EditorGUI.EndChangeCheck())
                {
                    if (target == node.State || (target != null && !ContainsState(target)))
                        EditorUtility.DisplayDialog("Invalid target", "Choose another node in the current graph.", "OK");
                    else
                    {
                        GraphEditorAssetService.MarkDirty(exit, "Set subgraph exit target");
                        exit.SetTargetState(target);
                        MarkDirty(exit);
                        toolkitCanvas?.RebuildConnectionsGradually();
                    }
                }

                if (exit.TargetState == null)
                    EditorGUILayout.HelpBox("This exit has no destination in the parent graph.", MessageType.Warning);
                if (!StateGraphStructureOperations.HasIncomingReference(subgraph.Graph, exit))
                    EditorGUILayout.HelpBox("No transition inside the subgraph leads to this exit.", MessageType.Warning);
                EditorGUILayout.EndVertical();
            }

            if (DrawButton("+ Add Exit"))
            {
                StateMachineGraphEditorCommands.CreateExit(subgraph);
                graphValidationDirty = true;
                RefreshToolkitCanvas(true);
                GUIUtility.ExitGUI();
            }
        }

        private void DrawExitNode(StateMachineExitState exit)
        {
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.DelayedTextField("Exit", exit.name);
            if (EditorGUI.EndChangeCheck() && !string.IsNullOrWhiteSpace(name))
            {
                GraphEditorAssetService.MarkDirty(exit, "Rename subgraph exit");
                exit.name = name.Trim();
                MarkDirty(exit);
                RefreshToolkitCanvas();
            }
            EditorGUILayout.LabelField("Parent target", exit.TargetState != null ? exit.TargetState.name : "Not assigned");
            if (!StateGraphStructureOperations.HasIncomingReference(currentGraph, exit))
                EditorGUILayout.HelpBox("No transition inside this subgraph leads to this exit.", MessageType.Warning);
            if (exit.TargetState == null)
                EditorGUILayout.HelpBox("This exit has no destination in the parent graph.", MessageType.Warning);
        }

        private void DeleteSubgraphExit(StateMachineExitState exit, bool exitGui)
        {
            if (graphPath.Count == 0) return;
            DeleteSubgraphExit(graphPath[graphPath.Count - 1], exit, exitGui);
        }

        private void DeleteSubgraphExit(StateMachineSubgraphState owner, StateMachineExitState exit, bool exitGui)
        {
            StateMachineGraph graph = owner != null ? owner.Graph : null;
            if (graph?.Nodes == null || exit == null || !graph.Nodes.Any(node => node?.State == exit)) return;
            if (!EditorUtility.DisplayDialog("Remove subgraph exit?",
                    $"Remove '{exit.name}' and its incoming connections inside the subgraph?", "Remove", "Cancel")) return;

            if (!StateMachineGraphEditorCommands.RemoveExit(graph, exit))
            {
                EditorUtility.DisplayDialog("Exit is referenced elsewhere",
                    "The exit must belong to this subgraph and have no references from outside it before it can be deleted.", "OK");
                return;
            }

            CancelTargetSelection(false);
            graphValidationDirty = true;
            RefreshToolkitCanvas(true);
            if (exitGui) GUIUtility.ExitGUI();
        }

        private void DeleteSubgraphNode(Node node, StateMachineSubgraphState subgraph, bool exitGui)
        {
            if (StateGraphReferenceOperations.HasExternalReferences(currentGraph, subgraph))
            {
                EditorUtility.DisplayDialog("Subgraph is referenced elsewhere",
                    "Remove references to this subgraph from outside the current graph first.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Remove subgraph?",
                    $"Remove '{GetSubgraphName(subgraph)}' from this graph? Its asset and contents remain in the project.",
                    "Remove", "Cancel")) return;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Remove subgraph");
            RemoveStateReferences(subgraph);
            StateMachineGraphEditorCommands.RemoveNode(currentGraph, node);
            Undo.CollapseUndoOperations(undoGroup);
            graphValidationDirty = true;
            RefreshToolkitCanvas(true);
            if (exitGui) GUIUtility.ExitGUI();
        }
    }
}
