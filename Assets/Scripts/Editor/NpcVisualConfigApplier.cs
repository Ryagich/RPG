using System.Linq;
using Container;
using Container.Project;
using Factions;
using Inventory;
using Inventory.Inventories;
using Inventory.Item;
using UnityEditor;
using UnityEngine;

namespace EditorTools
{
    /// <summary>Applies the initial visual configuration to the editable NPC hierarchy.</summary>
    internal static class NpcVisualConfigApplier
    {
        public static void Apply(NpcLifetimeScope scope, bool appearance, bool equipment)
        {
            if (scope == null || EditorUtility.IsPersistent(scope))
            {
                EditorUtility.DisplayDialog("Apply NPC visuals", "Open the prefab in Prefab Mode or select an NPC in a scene.", "OK");
                return;
            }

            var serialized = new SerializedObject(scope);
            var visualConfig = serialized.FindProperty("defaultVisualConfig").objectReferenceValue as CharacterVisualConfig;
            var inventoryConfig = serialized.FindProperty("inventoryConfig").objectReferenceValue as InventoryConfig;
            var itemSet = serialized.FindProperty("itemSetConfigOverride").objectReferenceValue as ItemSetConfig;
            var faction = serialized.FindProperty("faction").objectReferenceValue as FactionConfig;
            var roots = scope.GetComponentsInChildren<CharacterVisualRoot>(true);
            if (roots.Length != 1)
            {
                EditorUtility.DisplayDialog("Apply NPC visuals", "The NPC hierarchy must contain exactly one CharacterVisualRoot.", "OK");
                return;
            }
            if (visualConfig == null)
            {
                EditorUtility.DisplayDialog("Apply NPC visuals", "Assign Default Visual Config first, so the character's gender and appearance are known.", "OK");
                return;
            }

            PlayerInventory inventory = null;
            if (equipment)
            {
                if (inventoryConfig == null)
                    inventoryConfig = ProjectBootstrap.LoadProjectScopePrefab()?.InventoryConfig;
                if (inventoryConfig == null)
                {
                    EditorUtility.DisplayDialog("Apply NPC visuals", "Assign Inventory Config on the NPC or in ProjectLifetimeScope, so equipment slots can be resolved.", "OK");
                    return;
                }
                itemSet = itemSet != null ? itemSet : faction?.GetRandomItemSetConfig();
                if (itemSet == null)
                {
                    EditorUtility.DisplayDialog("Apply NPC visuals", "Assign an item set override or a faction with an item set first.", "OK");
                    return;
                }
                inventory = new PlayerInventory(inventoryConfig);
                new InitialInventoryItemSetApplier(inventory, itemSet).Start();
            }

            var root = roots[0];
            root.InvalidateVisualCache();
            var objects = root.GetComponentsInChildren<CharacterBodyPartVisual>(true)
                .Select(visual => visual.gameObject).Distinct().ToArray();
            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply NPC visual configs");
            Undo.RecordObjects(objects, "Apply NPC visual configs");
            new CharacterVisualComposer(root, visualConfig).Apply(inventory, appearance, preserveUnspecified: !appearance);
            foreach (var obj in objects)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            }
            Undo.CollapseUndoOperations(undoGroup);
            if (equipment)
                Debug.Log($"Applied equipment visuals from item set '{itemSet.name}' to '{scope.name}'.", scope);
        }
    }
}
