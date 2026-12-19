using System.Collections.Generic;
using Inventory.Inventories;
using Inventory.Item;
using Inventory.Slot;
using UnityEngine;

namespace Inventory
{
    /// <summary>Composes configured body visuals in the same slot order for runtime and authoring.</summary>
    public sealed class CharacterVisualComposer
    {
        private readonly CharacterVisualRoot characterVisualRoot;
        private readonly CharacterVisualConfig defaultVisualConfig;
        private readonly HashSet<string> missingBindingWarnings = new();
        private readonly Dictionary<BodyPart, string> desiredVisualsByBodyPart = new();

        public CharacterVisualComposer(CharacterVisualRoot characterVisualRoot, CharacterVisualConfig defaultVisualConfig)
        {
            this.characterVisualRoot = characterVisualRoot;
            this.defaultVisualConfig = defaultVisualConfig;
        }

        public void Apply(IEquipmentInventory inventory, bool includeDefaults, bool preserveUnspecified)
        {
            desiredVisualsByBodyPart.Clear();
            if (includeDefaults) ApplyDefaultVisuals();
            if (inventory != null)
            {
                ApplySlotVisuals(inventory.HelmSlot, "Helm");
                ApplySlotVisuals(inventory.FaceSlot, "Face");
                ApplySlotVisuals(inventory.BodySlot, "Body");
                ApplySlotVisuals(inventory.HandsSlot, "Hands");
                ApplySlotVisuals(inventory.ArmsSlot, "ArmsSlot");
                ApplySlotVisuals(inventory.LegsSlot, "Legs");
                ApplySlotVisuals(inventory.HipsSlot, "Hips");
                ApplySlotVisuals(inventory.BackpackSlot, "Backpack");
            }

            if (preserveUnspecified)
                characterVisualRoot.ApplyVisualOverrides(desiredVisualsByBodyPart, GetCharacterGender());
            else
                characterVisualRoot.ApplyVisuals(desiredVisualsByBodyPart, GetCharacterGender());
        }

        private void ApplyDefaultVisuals()
        {
            if (defaultVisualConfig == null)
            {
                return;
            }

            foreach (var visual in defaultVisualConfig.DefaultVisuals)
            {
                ApplyBodyPartVisual(visual?.BodyPart ?? BodyPart.None, visual?.VisualName, "DefaultVisualConfig");
            }
        }

        private void ApplySlotVisuals(SlotModel slotModel, string source)
        {
            var itemConfig = slotModel?.ItemConfig;
            if (itemConfig == null)
            {
                return;
            }

            foreach (var visual in itemConfig.GetEquippedVisuals(GetCharacterGender()))
            {
                ApplyBodyPartVisual(visual?.BodyPart ?? BodyPart.None, visual?.VisualName, $"{source}:{itemConfig.Id}");
            }
        }

        private void ApplyBodyPartVisual(BodyPart bodyPart, string visualName, string source)
        {
            if (bodyPart == BodyPart.None)
            {
                return;
            }

            // Explicit empty value means "this body part must be empty".
            // This is used both by defaults and item overrides.
            desiredVisualsByBodyPart[bodyPart] = string.IsNullOrWhiteSpace(visualName)
                ? string.Empty
                : visualName;

            if (string.IsNullOrWhiteSpace(visualName) || characterVisualRoot.HasVisual(bodyPart, visualName, GetCharacterGender()))
            {
                return;
            }

            var warningKey = $"{source}:{bodyPart}:{visualName}";
            if (!missingBindingWarnings.Add(warningKey))
            {
                return;
            }

            Debug.LogWarning($"Missing character visual '{visualName}' for body part {bodyPart}. Source: {source}.", null);
        }

        private CharacterGender GetCharacterGender() => defaultVisualConfig?.Gender ?? CharacterGender.Male;
    }
}
