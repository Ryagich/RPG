using System;
using System.Collections.Generic;
using Dialogue;
using Inventory;

namespace NPC
{
    internal static class NpcIdleAnimationGenderSupport
    {
        private static readonly Dictionary<DialogueAnimation, CharacterGender> Limited = Build();

        public static bool Supports(DialogueAnimation animation, CharacterGender gender) =>
            Enum.IsDefined(typeof(DialogueAnimation), animation) &&
            (!Limited.TryGetValue(animation, out var required) || required == gender);

        private static Dictionary<DialogueAnimation, CharacterGender> Build()
        {
            var result = new Dictionary<DialogueAnimation, CharacterGender>();
            foreach (DialogueAnimation animation in Enum.GetValues(typeof(DialogueAnimation)))
            {
                var field = typeof(DialogueAnimation).GetField(animation.ToString());
                var attributes = field.GetCustomAttributes(typeof(CharacterGenderOnlyAttribute), false);
                if (attributes.Length != 0)
                    result.Add(animation, ((CharacterGenderOnlyAttribute)attributes[0]).Gender);
            }
            return result;
        }
    }
}
