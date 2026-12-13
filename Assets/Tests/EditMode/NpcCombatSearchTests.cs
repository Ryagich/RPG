using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tests.EditMode
{
    public sealed class NpcCombatSearchTests
    {
        [Test]
        public void SearchEndsWhenLastKnownPositionCannotBeReached()
        {
            var owner = new GameObject("Search blocked NPC");
            var behaviour = ScriptableObject.CreateInstance(TypeOf("StateMachine.Behaviours.NpcCombatSearchLastKnownBehaviour"));
            var condition = ScriptableObject.CreateInstance(TypeOf("StateMachine.Conditions.NpcLastKnownLookCompletedCondition"));
            try
            {
                var contextType = TypeOf("StateMachine.StateMachineContext");
                var context = Activator.CreateInstance(contextType);
                contextType.GetField("Owner").SetValue(context, owner);
                contextType.GetField("DeltaTime").SetValue(context, 0.5f);
                var combatType = TypeOf("NPC.NpcCombatService");
                var arguments = new object[combatType.GetConstructors().Single().GetParameters().Length];
                arguments[0] = owner.transform;
                var combat = combatType.GetConstructors().Single().Invoke(arguments);
                combatType.GetProperty("HasLastKnownTargetPosition").GetSetMethod(true).Invoke(combat, new object[] { true });
                combatType.GetProperty("LastKnownTargetPosition").GetSetMethod(true).Invoke(combat, new object[] { Vector3.forward * 10f });
                contextType.GetMethod("SetService").MakeGenericMethod(combatType).Invoke(context, new[] { combat });

                Invoke(behaviour, "Enter", context);
                Invoke(behaviour, "Logic", context);
                Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(false));
                Invoke(behaviour, "Logic", context);
                Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(true));
                Invoke(behaviour, "Exit", context);
                Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(false));
            }
            finally
            {
                Object.DestroyImmediate(behaviour);
                Object.DestroyImmediate(condition);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void SearchAdvancesTimerOncePerTickAndConditionIsReadOnly()
        {
            var owner = new GameObject("Search test NPC");
            var behaviour = ScriptableObject.CreateInstance(TypeOf("StateMachine.Behaviours.NpcCombatSearchLastKnownBehaviour"));
            var condition = ScriptableObject.CreateInstance(TypeOf("StateMachine.Conditions.NpcLastKnownLookCompletedCondition"));
            try
            {
                var contextType = TypeOf("StateMachine.StateMachineContext");
                var context = Activator.CreateInstance(contextType);
                contextType.GetField("Owner").SetValue(context, owner);
                contextType.GetField("DeltaTime").SetValue(context, 0.5f);
                var combatType = TypeOf("NPC.NpcCombatService");
                var constructor = combatType.GetConstructors().Single();
                var arguments = new object[constructor.GetParameters().Length];
                arguments[0] = owner.transform;
                var combat = constructor.Invoke(arguments);
                combatType.GetProperty("HasLastKnownTargetPosition").GetSetMethod(true).Invoke(combat, new object[] { true });
                combatType.GetProperty("LastKnownTargetPosition").GetSetMethod(true).Invoke(combat, new object[] { Vector3.zero });
                contextType.GetMethod("SetService").MakeGenericMethod(combatType).Invoke(context, new[] { combat });

                Invoke(behaviour, "Enter", context);
                for (int tick = 0; tick < 3; tick++)
                {
                    Invoke(behaviour, "Logic", context);
                    Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(false));
                    Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(false), "Repeated checks must not advance time.");
                }
                Invoke(behaviour, "Logic", context);
                Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(true));
                Invoke(behaviour, "Exit", context);
                Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(false));
            }
            finally
            {
                Object.DestroyImmediate(behaviour);
                Object.DestroyImmediate(condition);
                Object.DestroyImmediate(owner);
            }
        }

        private static Type TypeOf(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object Invoke(object target, string name, object context) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public).Invoke(target, new[] { context });
    }
}
