using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tests.EditMode
{
    public sealed class NpcCombatRecoveryTests
    {
        [Test]
        public void ReturningFromCombatBlocksDialogueUntilStateExits()
        {
            var owner = new GameObject("Recovery NPC");
            var behaviour = ScriptableObject.CreateInstance(Runtime("StateMachine.Behaviours.NpcCombatReturnHomeBehaviour"));
            try
            {
                var combatType = Runtime("NPC.NpcCombatService");
                var args = new object[combatType.GetConstructors().Single().GetParameters().Length];
                args[0] = owner.transform;
                var combat = Activator.CreateInstance(combatType, args);
                var controllerType = Runtime("NPC.NpcDialogueController");
                var controller = Activator.CreateInstance(controllerType, new object[] { null, combat, null, null, true });
                var contextType = Runtime("StateMachine.StateMachineContext");
                var context = Activator.CreateInstance(contextType);
                contextType.GetField("Owner").SetValue(context, owner);
                contextType.GetMethod("SetService").MakeGenericMethod(combatType).Invoke(context, new[] { combat });
                var canTalk = controllerType.GetMethod("CanStartDialogue");

                Assert.That(canTalk.Invoke(controller, new object[] { null }), Is.EqualTo(true));
                Invoke(behaviour, "Enter", context);
                Assert.That(canTalk.Invoke(controller, new object[] { null }), Is.EqualTo(false));
                Invoke(behaviour, "Exit", context);
                Assert.That(canTalk.Invoke(controller, new object[] { null }), Is.EqualTo(true));
            }
            finally
            {
                Object.DestroyImmediate(behaviour);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void AlertWaitsAndCleansUpOnExit()
        {
            var owner = new GameObject("Alert NPC");
            var behaviour = ScriptableObject.CreateInstance(Runtime("StateMachine.Behaviours.NpcCombatAlertBehaviour"));
            var condition = ScriptableObject.CreateInstance(Runtime("StateMachine.Conditions.NpcCombatMoveCompletedCondition"));
            try
            {
                var contextType = Runtime("StateMachine.StateMachineContext");
                var context = Activator.CreateInstance(contextType);
                contextType.GetField("Owner").SetValue(context, owner);
                contextType.GetField("DeltaTime").SetValue(context, 0.5f);
                Invoke(behaviour, "Enter", context);
                for (var i = 0; i < 3; i++)
                {
                    Invoke(behaviour, "Logic", context);
                    Assert.That(Invoke(condition, "IsCondition", context), Is.EqualTo(false));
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

        private static Type Runtime(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object Invoke(object target, string name, object context) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public).Invoke(target, new[] { context });
    }
}
