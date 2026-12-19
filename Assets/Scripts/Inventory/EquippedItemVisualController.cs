using System;
using System.Collections.Generic;
using Inventory.Inventories;
using Inventory.Item;
using Inventory.Slot;
using UniRx;
using UnityEngine;
using VContainer.Unity;

namespace Inventory
{
    public class EquippedItemVisualController : IStartable, IDisposable
    {
        private readonly IEquipmentInventory inventory;
        private readonly CharacterVisualComposer visualComposer;
        private readonly IDisposable inventoryChangedSubscription;

        private ItemConfig lastHelmItemConfig;
        private ItemConfig lastFaceItemConfig;
        private ItemConfig lastBodyItemConfig;
        private ItemConfig lastHandsItemConfig;
        private ItemConfig lastArmsSlotItemConfig;
        private ItemConfig lastLegsItemConfig;
        private ItemConfig lastHipsItemConfig;
        private ItemConfig lastBackpackItemConfig;

        public EquippedItemVisualController(
            IEquipmentInventory inventory,
            CharacterVisualRoot characterVisualRoot,
            CharacterVisualConfig defaultVisualConfig = null)
        {
            this.inventory = inventory;
            visualComposer = new CharacterVisualComposer(characterVisualRoot, defaultVisualConfig);
            inventoryChangedSubscription = inventory.Changed.Subscribe(_ => RefreshVisuals());
        }

        public void Start()
        {
            RefreshVisuals(force: true);
        }

        public void Dispose()
        {
            inventoryChangedSubscription.Dispose();
        }

        private void RefreshVisuals(bool force = false)
        {
            if (!force
                && lastHelmItemConfig == inventory.HelmSlot.ItemConfig
                && lastFaceItemConfig == inventory.FaceSlot.ItemConfig
                && lastBodyItemConfig == inventory.BodySlot.ItemConfig
                && lastHandsItemConfig == inventory.HandsSlot.ItemConfig
                && lastArmsSlotItemConfig == inventory.ArmsSlot.ItemConfig
                && lastLegsItemConfig == inventory.LegsSlot.ItemConfig
                && lastHipsItemConfig == inventory.HipsSlot.ItemConfig
                && lastBackpackItemConfig == inventory.BackpackSlot.ItemConfig)
            {
                return;
            }

            visualComposer.Apply(inventory, includeDefaults: true, preserveUnspecified: false);
            lastHelmItemConfig = inventory.HelmSlot.ItemConfig;
            lastFaceItemConfig = inventory.FaceSlot.ItemConfig;
            lastBodyItemConfig = inventory.BodySlot.ItemConfig;
            lastHandsItemConfig = inventory.HandsSlot.ItemConfig;
            lastArmsSlotItemConfig = inventory.ArmsSlot.ItemConfig;
            lastLegsItemConfig = inventory.LegsSlot.ItemConfig;
            lastHipsItemConfig = inventory.HipsSlot.ItemConfig;
            lastBackpackItemConfig = inventory.BackpackSlot.ItemConfig;
        }

    }
}
