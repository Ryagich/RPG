using System;
using Inventory;

namespace Dialogue
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class CharacterGenderOnlyAttribute : Attribute
    {
        public CharacterGender Gender { get; }
        public CharacterGenderOnlyAttribute(CharacterGender gender) => Gender = gender;
    }
}
