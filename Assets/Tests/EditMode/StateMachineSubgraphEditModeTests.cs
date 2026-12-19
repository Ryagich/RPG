using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Tests.EditMode
{
    public sealed class StateMachineSubgraphEditModeTests
    {
        private readonly List<Object> created = new();

        [Test]
        public void IdleAnimationControllerSelectsNpcGenderAndCompletes()
        {
            var gameObject = new GameObject("Idle animation gender test");
            created.Add(gameObject);
            var animator = gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/Content/Animators/New Animator Controller.controller");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
            Type animationType = RuntimeType("Dialogue.DialogueAnimation");
            Type genderType = RuntimeType("Inventory.CharacterGender");
            Type controllerType = RuntimeType("NPC.NpcIdleAnimationController");
            var request = controllerType.GetMethod("SetRequested", new[] { typeof(bool), animationType });

            foreach (string actionName in new[] { "PickNose", "Polygon_Lean_B_Base" })
            foreach (string genderName in new[] { "Male", "Female" })
            {
                animator.Rebind();
                animator.Update(0.01f);
                object action = Enum.Parse(animationType, actionName);
                object gender = Enum.Parse(genderType, genderName);
                object controller = Activator.CreateInstance(controllerType, animator, null, gender);
                Invoke(controller, "SetAvailable", true);
                request.Invoke(controller, new[] { (object)true, action });
                Invoke(controller, "Enter", 2f);

                string actionSuffix = actionName == "PickNose" ? "PickNose" : "Lean_B_Base";
                string expectedState = "Polygon_" + (genderName == "Female" ? "Femn" : "Masc") + "_" + actionSuffix + "_Start";
                bool started = false;
                for (int i = 0; i < 200; i++)
                {
                    animator.Update(0.05f);
                    started |= animator.GetCurrentAnimatorStateInfo(1).IsName(expectedState) ||
                               animator.GetNextAnimatorStateInfo(1).IsName(expectedState);
                    Invoke(controller, "Tick", 0.05f);
                }

                Assert.That(started, Is.True, actionName + " " + genderName);
                Assert.That(animator.GetCurrentAnimatorStateInfo(1).IsName("Empty Idle"), Is.True,
                    actionName + " " + genderName + " did not finish");
            }
        }

        [Test]
        public void PickNoseUsesSharedIdleActionGraphAndAnimatorId()
        {
            var state = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/States/NpcIdleAction_PickNose.asset");
            var enter = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/Transitions/NpcIdleTo_PickNose.asset");
            var condition = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/Conditions/NpcIdleAction_PickNoseCondition.asset");
            var behaviour = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/Behaviours/NpcIdleActionBehaviour.asset");
            var finish = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/Transitions/NpcIdleActionToIdleTransition.asset");
            Assert.That(state, Is.Not.Null);
            Assert.That(enter, Is.Not.Null);
            Assert.That(condition, Is.Not.Null);
            Assert.That(behaviour, Is.Not.Null);
            Assert.That(finish, Is.Not.Null);
            Assert.That(condition.GetType().FullName, Is.EqualTo("StateMachine.Conditions.NpcIdleActionRequestedCondition"));
            int pickNoseId = Convert.ToInt32(Enum.Parse(RuntimeType("Dialogue.DialogueAnimation"), "PickNose"));
            Assert.That(pickNoseId, Is.Zero, "Existing serialized dialogue values must remain valid.");
            Assert.That(new SerializedObject(condition).FindProperty("animation").intValue, Is.EqualTo(pickNoseId));
            Assert.That(((IList)state.GetType().GetField("Behaviours").GetValue(state)).Cast<Object>(), Does.Contain(behaviour));
            Assert.That(((IList)state.GetType().GetField("Transitions").GetValue(state)).Cast<Object>(), Does.Contain(finish));
            Assert.That(enter.GetType().GetField("TargetState").GetValue(enter), Is.EqualTo(state));
            Assert.That(((IList)enter.GetType().GetProperty("Conditions").GetValue(enter)).Cast<Object>(), Does.Contain(condition));
            var animator = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
                "Assets/Content/Animators/New Animator Controller.controller");
            Assert.That(animator.parameters.Any(parameter => parameter.name == "Pick Nose Start" || parameter.name == "Pick Nose End"), Is.False);
        }

        [TestCase("Helm")]
        [TestCase("Face")]
        public void PickNoseRemainsBlockedAndStopsWhenRestrictedEquipmentIsEquipped(string slotName)
        {
            Type inventoryType = RuntimeType("Inventory.Inventories.PlayerInventory");
            Type configType = RuntimeType("Inventory.InventoryConfig");
            Type itemType = RuntimeType("Inventory.Item.ItemConfig");
            Type animationType = RuntimeType("Dialogue.DialogueAnimation");
            Type genderType = RuntimeType("Inventory.CharacterGender");
            Type controllerType = RuntimeType("NPC.NpcIdleAnimationController");
            var config = ScriptableObject.CreateInstance(configType);
            var item = ScriptableObject.CreateInstance(itemType);
            created.Add(config);
            created.Add(item);
            var serialized = new SerializedObject(item);
            serialized.FindProperty("<ItemType>k__BackingField").intValue =
                Convert.ToInt32(Enum.Parse(RuntimeType("Inventory.Item.ItemType"), slotName));
            serialized.FindProperty("allowsNosePicking").boolValue = false;
            serialized.FindProperty("blocksFaceSlot").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            object inventory = Activator.CreateInstance(inventoryType, new object[] { config });
            object controller = Activator.CreateInstance(controllerType, null, inventory, Enum.Parse(genderType, "Male"));
            object nose = Enum.Parse(animationType, "PickNose");
            object other = Enum.Parse(animationType, "Polygon_Lean_B_Base");
            var request = controllerType.GetMethod("SetRequested", new[] { typeof(bool), animationType });
            Invoke(controller, "SetAvailable", true);
            request.Invoke(controller, new[] { (object)true, nose });
            Invoke(controller, "Enter", 5f);
            Assert.That(controllerType.GetProperty("Active").GetValue(controller), Is.EqualTo(true));
            Assert.That(inventoryType.GetMethod("TryAdd", new[] { itemType }).Invoke(inventory, new[] { item }), Is.EqualTo(true));
            Invoke(controller, "Tick", 0.1f);
            Assert.That(controllerType.GetProperty("Requested").GetValue(controller), Is.EqualTo(false));
            Assert.That(controllerType.GetProperty("Active").GetValue(controller), Is.EqualTo(false));
            Assert.That(Invoke(controller, "CanPlay", nose), Is.EqualTo(false));
            Assert.That(Invoke(controller, "CanPlay", other), Is.EqualTo(true));
            request.Invoke(controller, new[] { (object)true, nose });
            Assert.That(controllerType.GetProperty("Requested").GetValue(controller), Is.EqualTo(false));
        }

        [Test]
        public void IdleAnimationWithoutOppositeGenderClipIsUnavailable()
        {
            Type animationType = RuntimeType("Dialogue.DialogueAnimation");
            Type genderType = RuntimeType("Inventory.CharacterGender");
            Type controllerType = RuntimeType("NPC.NpcIdleAnimationController");
            object male = Activator.CreateInstance(controllerType, null, null, Enum.Parse(genderType, "Male"));
            object female = Activator.CreateInstance(controllerType, null, null, Enum.Parse(genderType, "Female"));
            object maleOnly = Enum.Parse(animationType, "Polygon_PlayWithHair_CombBack");
            object femaleOnly = Enum.Parse(animationType, "Polygon_PlayWithHair_OneHand_TuckBehindEar");
            Assert.That(Invoke(male, "CanPlay", maleOnly), Is.EqualTo(true));
            Assert.That(Invoke(female, "CanPlay", maleOnly), Is.EqualTo(false));
            Assert.That(Invoke(female, "CanPlay", femaleOnly), Is.EqualTo(true));
            Assert.That(Invoke(male, "CanPlay", femaleOnly), Is.EqualTo(false));
        }

        [Test]
        public void EveryIdleAnimationHasOneGraphStateAndCorrectGenderBranches()
        {
            var root = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/States/NpcIdleSubgraph.asset");
            Assert.That(root, Is.Not.Null);
            var graph = (Object)root.GetType().GetProperty("Graph").GetValue(root);
            var nodes = (IList)graph.GetType().GetField("Nodes").GetValue(graph);
            var stateNames = nodes.Cast<object>().Select(NodeState).Where(state => state != null)
                .Select(state => state.name).ToList();
            var animator = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
                "Assets/Content/Animators/New Animator Controller.controller");
            Assert.That(animator, Is.Not.Null);
            var layer = animator.layers.Single(value => value.name == "Idle Animations");
            var empty = layer.stateMachine.states.Single(value => value.state.name == "Empty Idle").state;
            Type animationType = RuntimeType("Dialogue.DialogueAnimation");
            foreach (object value in Enum.GetValues(animationType))
            {
                string name = value.ToString();
                int id = Convert.ToInt32(value);
                string suffix = name == "PickNose" ? "PickNose" : name.Substring("Polygon_".Length);
                string graphState = "NpcIdleAction_" + name;
                Assert.That(stateNames.Count(state => state == graphState), Is.EqualTo(1), graphState);
                var restriction = animationType.GetField(name).GetCustomAttributes(false)
                    .FirstOrDefault(attribute => attribute.GetType().Name == "CharacterGenderOnlyAttribute");
                for (int gender = 0; gender < 2; gender++)
                {
                    bool available = restriction == null || Convert.ToInt32(restriction.GetType().GetProperty("Gender").GetValue(restriction)) == gender;
                    var sex = gender == 1 ? "Femn" : "Masc";
                    var matches = empty.transitions.Where(transition =>
                        transition.destinationState != null &&
                        transition.destinationState.name == "Polygon_" + sex + "_" + suffix + "_Start" &&
                        transition.conditions.Any(condition => condition.parameter == "Idle Action" && condition.threshold == id) &&
                        transition.conditions.Any(condition => condition.parameter == "Idle Is Female" &&
                            condition.mode == (gender == 1 ? UnityEditor.Animations.AnimatorConditionMode.If : UnityEditor.Animations.AnimatorConditionMode.IfNot))).ToList();
                    Assert.That(matches.Count, Is.EqualTo(available ? 1 : 0), name + " " + sex);
                    if (available) Assert.That(matches[0].destinationState.motion, Is.Not.Null, name + " " + sex);
                }
            }
        }

        [Test]
        public void NpcIdleGraphContainsDialogueAndItsAnimationBehaviour()
        {
            var subgraph = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/States/NpcIdleSubgraph.asset");
            var dialogue = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/States/NpcDialogueState.asset");
            var animation = AssetDatabase.LoadAssetAtPath<Object>("Assets/StateMachines/NPC/Behaviours/NpcDialogueIdleAnimationBehaviour.asset");
            Assert.That(subgraph, Is.Not.Null);
            Assert.That(dialogue, Is.Not.Null);
            Assert.That(animation, Is.Not.Null);

            Object graph = (Object)subgraph.GetType().GetProperty("Graph").GetValue(subgraph);
            var nodes = (IList)graph.GetType().GetField("Nodes").GetValue(graph);
            Assert.That(nodes.Cast<object>().Any(node => NodeState(node) == dialogue), Is.True,
                "Dialogue must belong to the idle subgraph.");
            var behaviours = (IList)dialogue.GetType().GetField("Behaviours").GetValue(dialogue);
            Assert.That(behaviours.Cast<Object>().Any(value => value == null), Is.False,
                "A missing behaviour prevents the dialogue animation from running.");
            Assert.That(behaviours.Cast<Object>().Any(value => value == animation), Is.True,
                "Dialogue must run the idle animation behaviour.");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object value in created.AsEnumerable().Reverse())
                if (value != null) Object.DestroyImmediate(value);
            created.Clear();
        }

        [Test]
        public void NestedExitUsesInternalTransitionConditionsAndReachesParentDestination()
        {
            Object root = New("StateMachine.Graph.StateMachineGraph");
            Object first = NewState();
            Object finish = NewState();
            Object outer = New("StateMachine.Graph.Model.StateMachineSubgraphState");
            Object outerGraph = New("StateMachine.Graph.StateMachineGraph");
            Object middle = NewState();
            Object inner = New("StateMachine.Graph.Model.StateMachineSubgraphState");
            Object innerGraph = New("StateMachine.Graph.StateMachineGraph");
            Object leaf = NewState();
            Object outerExit = New("StateMachine.Graph.Model.StateMachineExitState");
            Object innerExit = New("StateMachine.Graph.Model.StateMachineExitState");
            Invoke(outer, "SetGraph", outerGraph);
            Invoke(inner, "SetGraph", innerGraph);
            Invoke(outerExit, "SetTargetState", finish);
            Invoke(innerExit, "SetTargetState", outerExit);
            AddNode(root, first); AddNode(root, outer); AddNode(root, finish);
            // An exit created before states cannot accidentally become the entry.
            AddNode(outerGraph, outerExit); AddNode(outerGraph, middle); AddNode(outerGraph, inner);
            AddNode(innerGraph, innerExit); AddNode(innerGraph, leaf);
            AddTransition(first, outer);
            AddTransition(middle, inner);
            Object exitTransition = AddTransition(leaf, innerExit);
            Object condition = New("StateMachine.Conditions.CharacterActionBlockedCondition");
            var conditions = (IList)exitTransition.GetType().GetProperty("Conditions").GetValue(exitTransition);
            conditions.Add(condition); // No character action service: condition is false.

            object machine = Activator.CreateInstance(RuntimeType("StateMachine.StateMachine"), root, null);
            Invoke(machine, "Start");
            AssertState(machine, first);
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, middle);
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, leaf);
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, leaf);
            conditions.Clear();
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, finish);
        }

        [Test]
        public void UnconnectedExitDoesNotConsumeTransitionAndCanBeFixed()
        {
            Object root = New("StateMachine.Graph.StateMachineGraph");
            Object start = NewState();
            Object finish = NewState();
            Object subgraph = New("StateMachine.Graph.Model.StateMachineSubgraphState");
            Object graph = New("StateMachine.Graph.StateMachineGraph");
            Object inside = NewState();
            Object exit = New("StateMachine.Graph.Model.StateMachineExitState");
            exit.name = "unconnected test exit";
            Invoke(subgraph, "SetGraph", graph);
            AddNode(root, start); AddNode(root, subgraph); AddNode(root, finish);
            AddNode(graph, inside); AddNode(graph, exit);
            AddTransition(start, subgraph);
            Object exitTransition = AddTransition(inside, exit);
            Type actionType = Type.GetType("Tests.EditorFixtures.StateMachineSubgraphTestAction, Assembly-CSharp-Editor", true);
            Object action = ScriptableObject.CreateInstance(actionType);
            created.Add(action);
            ((IList)exitTransition.GetType().GetProperty("ActionOnTransitions").GetValue(exitTransition)).Add(action);
            object context = Activator.CreateInstance(RuntimeType("StateMachine.StateMachineContext"));
            object machine = Activator.CreateInstance(RuntimeType("StateMachine.StateMachine"), root, context);
            Invoke(machine, "Start");
            Invoke(machine, "Tick", 0.1f);
            LogAssert.Expect(LogType.Warning, new Regex("cannot resolve 'unconnected test exit'"));
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, inside);
            Assert.That(ActionCount(context), Is.EqualTo(0));
            Invoke(exit, "SetTargetState", finish);
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, finish);
            Assert.That(ActionCount(context), Is.EqualTo(1));
        }

        [Test]
        public void ControlNodeCycleKeepsCurrentState()
        {
            Object root = New("StateMachine.Graph.StateMachineGraph");
            Object start = NewState();
            Object subgraph = New("StateMachine.Graph.Model.StateMachineSubgraphState");
            Object graph = New("StateMachine.Graph.StateMachineGraph");
            subgraph.name = "cyclic test subgraph";
            Invoke(subgraph, "SetGraph", graph);
            AddNode(root, start); AddNode(root, subgraph);
            AddNode(graph, subgraph);
            AddTransition(start, subgraph);
            object machine = Activator.CreateInstance(RuntimeType("StateMachine.StateMachine"), root, null);
            Invoke(machine, "Start");
            LogAssert.Expect(LogType.Warning, new Regex("cannot resolve 'cyclic test subgraph'"));
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, start);
        }

        [Test]
        public void EnterExitAndRepeatedEntryUseNormalStateLifecycle()
        {
            Object root = New("StateMachine.Graph.StateMachineGraph");
            Object subgraph = New("StateMachine.Graph.Model.StateMachineSubgraphState");
            Object graph = New("StateMachine.Graph.StateMachineGraph");
            Object inside = NewState();
            Object finish = NewState();
            Object exit = New("StateMachine.Graph.Model.StateMachineExitState");
            Invoke(subgraph, "SetGraph", graph);
            Invoke(exit, "SetTargetState", finish);
            AddNode(root, subgraph); AddNode(root, finish);
            AddNode(graph, inside); AddNode(graph, exit);
            AddTransition(inside, exit); AddTransition(finish, subgraph);
            ((IList)inside.GetType().GetField("Behaviours").GetValue(inside)).Add(
                New("StateMachine.Behaviours.NpcReturnHomeBehaviour"));
            ((IList)finish.GetType().GetField("Behaviours").GetValue(finish)).Add(
                New("StateMachine.Behaviours.NpcWaitPickupBehaviour"));
            var entity = new GameObject("State machine lifecycle test");
            created.Add(entity);
            Type interestType = RuntimeType("NPC.NpcItemInterest");
            Component interest = entity.AddComponent(interestType);
            object context = Activator.CreateInstance(RuntimeType("StateMachine.StateMachineContext"));
            context.GetType().GetMethod("SetService").MakeGenericMethod(interestType)
                .Invoke(context, new object[] { interest });
            object machine = Activator.CreateInstance(RuntimeType("StateMachine.StateMachine"), root, context);

            Invoke(machine, "Start");
            AssertState(machine, inside);
            Assert.That(interestType.GetProperty("InterestState").GetValue(interest), Is.EqualTo("ReturningHome"));
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, finish);
            Assert.That(interestType.GetProperty("InterestState").GetValue(interest), Is.EqualTo("WaitingPickup"));
            Invoke(machine, "Tick", 0.1f);
            AssertState(machine, inside);
            Assert.That(interestType.GetProperty("InterestState").GetValue(interest), Is.EqualTo("ReturningHome"));
        }

        [Test]
        public void EditorPersistsSubgraphAndExitAsOwnedAssets()
        {
            string folder = "Assets/__StateMachineSubgraphTests_" + Guid.NewGuid().ToString("N");
            Object selection = Selection.activeObject;
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            try
            {
                var graph = (ScriptableObject)NewUntracked("StateMachine.Graph.StateMachineGraph");
                AssetDatabase.CreateAsset(graph, folder + "/Root.asset");
                Type commands = Type.GetType("StateMachine.Graph.Editor.StateMachineGraphEditorCommands, Assembly-CSharp-Editor", true);
                object[] createSubgraph = { graph, folder, new Vector2(100, 100), null };
                Assert.That(CallStatic(commands, "TryCreateSubgraph", createSubgraph), Is.EqualTo(true));
                object node = createSubgraph[3];
                Object subgraph = (Object)node.GetType().GetField("State").GetValue(node);
                Object innerGraph = (Object)subgraph.GetType().GetProperty("Graph").GetValue(subgraph);
                Object exit = (Object)CallStatic(commands, "CreateExit", new object[] { subgraph });
                Assert.That(exit, Is.Not.Null);
                Assert.That(Invoke(innerGraph, "GetEntryState"), Is.Null);
                object[] createState = { innerGraph, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateState", createState), Is.EqualTo(true));
                Object inside = (Object)createState[3].GetType().GetField("State").GetValue(createState[3]);
                Assert.That(Invoke(innerGraph, "GetEntryState"), Is.EqualTo(inside));
                object[] createTarget = { graph, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateState", createTarget), Is.EqualTo(true));
                Object target = (Object)createTarget[3].GetType().GetField("State").GetValue(createTarget[3]);
                Invoke(exit, "SetTargetState", target);
                EditorUtility.SetDirty(exit);
                AssetDatabase.SaveAssets();
                string assetPath = AssetDatabase.GetAssetPath(subgraph);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                Object reloaded = AssetDatabase.LoadAssetAtPath(assetPath, subgraph.GetType());
                Object restoredGraph = (Object)reloaded.GetType().GetProperty("Graph").GetValue(reloaded);
                Object restoredExit = AssetDatabase.LoadAllAssetsAtPath(assetPath)
                    .Single(asset => asset != null && asset.GetType().Name == "StateMachineExitState");
                Assert.That(AssetDatabase.GetAssetPath(restoredGraph), Is.EqualTo(assetPath));
                Assert.That(Invoke(restoredGraph, "GetEntryState"), Is.EqualTo(inside));
                Assert.That(restoredExit.GetType().GetProperty("TargetState").GetValue(restoredExit), Is.EqualTo(target));

                Assert.That(CallStatic(commands, "TryCreateTransition", new object[] { inside, folder }), Is.EqualTo(true));
                var transitions = (IList)inside.GetType().GetField("Transitions").GetValue(inside);
                Object transition = (Object)transitions[0];
                transition.GetType().GetField("TargetState").SetValue(transition, restoredExit);
                EditorUtility.SetDirty(transition);
                AssetDatabase.SaveAssets();

                var otherRoot = (ScriptableObject)NewUntracked("StateMachine.Graph.StateMachineGraph");
                AssetDatabase.CreateAsset(otherRoot, folder + "/OtherRoot.asset");
                object[] otherSubgraphArgs = { otherRoot, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateSubgraph", otherSubgraphArgs), Is.EqualTo(true));
                Object otherSubgraph = NodeState(otherSubgraphArgs[3]);
                Object otherExit = (Object)CallStatic(commands, "CreateExit", new object[] { otherSubgraph });
                Invoke(otherExit, "SetTargetState", restoredExit);
                EditorUtility.SetDirty(otherExit);
                AssetDatabase.SaveAssets();
                Assert.That(CallStatic(commands, "RemoveExit", new object[] { restoredGraph, restoredExit }), Is.EqualTo(false));
                Assert.That(transition.GetType().GetField("TargetState").GetValue(transition), Is.EqualTo(restoredExit));
                Invoke(otherExit, "SetTargetState", new object[] { null });
                EditorUtility.SetDirty(otherExit);
                AssetDatabase.SaveAssets();

                Assert.That(CallStatic(commands, "RemoveExit", new object[] { restoredGraph, restoredExit }), Is.EqualTo(true));
                Assert.That(transition.GetType().GetField("TargetState").GetValue(transition), Is.Null);
                Assert.That(AssetDatabase.LoadAllAssetsAtPath(assetPath)
                    .Any(asset => asset != null && asset.GetType().Name == "StateMachineExitState"), Is.False);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(transition.GetType().GetField("TargetState").GetValue(transition), Is.Not.Null);
                Assert.That(((IList)restoredGraph.GetType().GetField("Nodes").GetValue(restoredGraph)).Count, Is.EqualTo(2));
                Undo.PerformRedo();
                Assert.That(transition.GetType().GetField("TargetState").GetValue(transition), Is.Null);
                Assert.That(((IList)restoredGraph.GetType().GetField("Nodes").GetValue(restoredGraph)).Count, Is.EqualTo(1));
            }
            finally
            {
                Selection.activeObject = selection;
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [UnityTest]
        public IEnumerator EditorNavigatesNestedGraphsAndMapsBoundaryConnections()
        {
            string folder = "Assets/__StateMachineSubgraphTests_" + Guid.NewGuid().ToString("N");
            Object selection = Selection.activeObject;
            EditorWindow window = null;
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            try
            {
                var root = (ScriptableObject)NewUntracked("StateMachine.Graph.StateMachineGraph");
                AssetDatabase.CreateAsset(root, folder + "/Root.asset");
                Type commands = Type.GetType("StateMachine.Graph.Editor.StateMachineGraphEditorCommands, Assembly-CSharp-Editor", true);
                object[] createOuter = { root, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateSubgraph", createOuter), Is.EqualTo(true));
                Object outer = NodeState(createOuter[3]);
                Object innerGraph = (Object)outer.GetType().GetProperty("Graph").GetValue(outer);
                Object outerExit = (Object)CallStatic(commands, "CreateExit", new object[] { outer });
                object[] createEnd = { root, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateState", createEnd), Is.EqualTo(true));
                Object finish = NodeState(createEnd[3]);
                Invoke(outerExit, "SetTargetState", finish);
                EditorUtility.SetDirty(outerExit);
                object[] createInside = { innerGraph, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateState", createInside), Is.EqualTo(true));
                Object inside = NodeState(createInside[3]);
                object[] createInner = { innerGraph, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateSubgraph", createInner), Is.EqualTo(true));
                Object nested = NodeState(createInner[3]);
                Object nestedGraph = (Object)nested.GetType().GetProperty("Graph").GetValue(nested);

                Type structure = Type.GetType("StateMachine.Graph.Editor.StateGraphStructureOperations, Assembly-CSharp-Editor", true);
                Assert.That(CallStatic(structure, "HasIncomingReference", new object[] { innerGraph, outerExit }), Is.EqualTo(false));
                Assert.That(CallStatic(commands, "TryCreateTransition", new object[] { inside, folder }), Is.EqualTo(true));
                var transitions = (IList)inside.GetType().GetField("Transitions").GetValue(inside);
                Object transition = (Object)transitions[0];
                transition.GetType().GetField("TargetState").SetValue(transition, outerExit);
                EditorUtility.SetDirty(transition);
                Assert.That(CallStatic(structure, "HasIncomingReference", new object[] { innerGraph, outerExit }), Is.EqualTo(true));

                Type windowType = Type.GetType("StateMachine.Graph.Editor.StateMachineEditorWindow, Assembly-CSharp-Editor", true);
                window = (EditorWindow)ScriptableObject.CreateInstance(windowType);
                window.position = new Rect(50f, 50f, 1200f, 800f);
                window.Show();
                yield return null;
                if (window.rootVisualElement.Q<VisualElement>("state-machine-breadcrumbs") == null)
                    CallPrivate(window, "CreateGUI");
                CallPrivate(window, "SetRootGraph", root);
                window.Repaint();
                yield return null;
                yield return null;
                CallPrivate(window, "SynchronizeNodeRects");
                var connections = ((IEnumerable)CallPrivate(window, "GetRetainedGraphConnections")).Cast<object>().ToList();
                Assert.That(connections.Count, Is.EqualTo(1));
                Assert.That(connections[0].GetType().GetProperty("Connection").GetValue(connections[0]), Is.EqualTo(outerExit));
                Assert.That(window.rootVisualElement.Q<VisualElement>("state-machine-breadcrumbs").childCount, Is.EqualTo(1));

                CallPrivate(window, "EnterSubgraph", outer);
                window.Repaint();
                yield return null;
                Assert.That(CurrentGraph(window), Is.EqualTo(innerGraph));
                Assert.That(window.rootVisualElement.Q<VisualElement>("state-machine-breadcrumbs").childCount, Is.EqualTo(3));
                CallPrivate(window, "SynchronizeNodeRects");
                connections = ((IEnumerable)CallPrivate(window, "GetRetainedGraphConnections")).Cast<object>().ToList();
                Assert.That(connections.Count, Is.EqualTo(1));
                Assert.That(connections[0].GetType().GetProperty("Connection").GetValue(connections[0]), Is.EqualTo(transition));
                CallPrivate(window, "EnterSubgraph", nested);
                window.Repaint();
                yield return null;
                Assert.That(CurrentGraph(window), Is.EqualTo(nestedGraph));
                Assert.That(window.rootVisualElement.Q<VisualElement>("state-machine-breadcrumbs").childCount, Is.EqualTo(5));
                CallPrivate(window, "NavigateToDepth", 1);
                Assert.That(CurrentGraph(window), Is.EqualTo(innerGraph));
                CallPrivate(window, "NavigateToDepth", 0);
                Assert.That(CurrentGraph(window), Is.EqualTo(root));
            }
            finally
            {
                if (window != null) Object.DestroyImmediate(window);
                Selection.activeObject = selection;
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void EditorUndoRedoRestoresCreatedSubgraphAndExit()
        {
            string folder = "Assets/__StateMachineSubgraphTests_" + Guid.NewGuid().ToString("N");
            Object selection = Selection.activeObject;
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            try
            {
                var root = (ScriptableObject)NewUntracked("StateMachine.Graph.StateMachineGraph");
                AssetDatabase.CreateAsset(root, folder + "/Root.asset");
                Type commands = Type.GetType("StateMachine.Graph.Editor.StateMachineGraphEditorCommands, Assembly-CSharp-Editor", true);
                object[] args = { root, folder, Vector2.zero, null };
                Assert.That(CallStatic(commands, "TryCreateSubgraph", args), Is.EqualTo(true));
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                var nodes = (IList)root.GetType().GetField("Nodes").GetValue(root);
                Assert.That(nodes.Count, Is.Zero);
                Undo.PerformRedo();
                nodes = (IList)root.GetType().GetField("Nodes").GetValue(root);
                Assert.That(nodes.Count, Is.EqualTo(1));
                Object subgraph = NodeState(nodes[0]);
                Assert.That(subgraph, Is.Not.Null, "Subgraph node after redo");
                Object graph = (Object)subgraph.GetType().GetProperty("Graph").GetValue(subgraph);
                Assert.That(graph, Is.Not.Null, "Subgraph contents after redo");
                Assert.That(AssetDatabase.Contains(graph), Is.True);
                Assert.That(AssetDatabase.GetAssetPath(subgraph), Is.EqualTo(AssetDatabase.GetAssetPath(graph)), "Asset paths after redo");
                Assert.That(CallStatic(commands, "CreateExit", new object[] { subgraph }), Is.Not.Null, "Create exit after subgraph redo");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(((IList)graph.GetType().GetField("Nodes").GetValue(graph)).Count, Is.Zero);
                Undo.PerformRedo();
                Assert.That(((IList)graph.GetType().GetField("Nodes").GetValue(graph)).Count, Is.EqualTo(1));
                Object exit = NodeState(((IList)graph.GetType().GetField("Nodes").GetValue(graph))[0]);
                Assert.That(exit, Is.Not.Null, "Exit node after redo");
                Assert.That(AssetDatabase.Contains(exit), Is.True);
            }
            finally
            {
                Selection.activeObject = selection;
                AssetDatabase.DeleteAsset(folder);
            }
        }

        private Object NewState() => New("StateMachine.Graph.Model.State");
        private Object New(string name)
        {
            Object value = NewUntracked(name);
            created.Add(value);
            return value;
        }
        private static Object NewUntracked(string name) => ScriptableObject.CreateInstance(RuntimeType(name));
        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance).Invoke(target, args);
        private static object CallStatic(Type type, string method, object[] args) =>
            type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);
        private static object CallPrivate(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, args);
        private static Object NodeState(object node) => (Object)node.GetType().GetField("State").GetValue(node);
        private static object CurrentGraph(EditorWindow window) =>
            window.GetType().GetField("currentGraph", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
        private static int ActionCount(object context)
        {
            object[] args = { "StateMachineSubgraphTests.ActionCount", 0 };
            bool found = (bool)context.GetType().GetMethod("TryGetValue").MakeGenericMethod(typeof(int)).Invoke(context, args);
            return found ? (int)args[1] : 0;
        }
        private static void AddNode(Object graph, Object state)
        {
            object node = Activator.CreateInstance(RuntimeType("StateMachine.Graph.Node"), new object[] { state });
            ((IList)graph.GetType().GetField("Nodes").GetValue(graph)).Add(node);
        }
        private Object AddTransition(Object source, Object target)
        {
            Object transition = New("StateMachine.Graph.Model.Transition");
            transition.GetType().GetField("TargetState").SetValue(transition, target);
            ((IList)source.GetType().GetField("Transitions").GetValue(source)).Add(transition);
            return transition;
        }
        private static void AssertState(object machine, Object expected) =>
            Assert.That(machine.GetType().GetProperty("CurrentState").GetValue(machine), Is.EqualTo(expected));
    }
}
