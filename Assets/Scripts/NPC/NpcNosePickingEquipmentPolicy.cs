using System.Collections.Generic;
using Dialogue;

namespace NPC
{
    internal static class NpcNosePickingEquipmentPolicy
    {
        private static readonly HashSet<DialogueAnimation> Animations = new()
        {
            DialogueAnimation.PickNose,
            DialogueAnimation.Polygon_PickNose_Eat,
        };
        public static bool CanPlay(DialogueAnimation animation, bool uncovered) => uncovered || !Animations.Contains(animation);
    }
}
