using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tests.EditMode
{
    public sealed class NpcCombatEntryAndTargetTests
    {
        [Test]
        public void EntryRecordsOriginAndApproachDoesNotOverwriteIt()
        {
            var owner = new GameObject("Combat origin test");
            var entry = ScriptableObject.CreateInstance(Runtime("StateMachine.Behaviours.NpcCombatEntryBehaviour"));
            var approach = ScriptableObject.CreateInstance(Runtime("StateMachine.Behaviours.NpcCombatApproachBehaviour"));
            try
            {
                var context = Activator.CreateInstance(Runtime("StateMachine.StateMachineContext"));
                context.GetType().GetField("Owner").SetValue(context, owner);
                owner.transform.position = new Vector3(2, 0, 3);
                Invoke(entry, "Enter", context);
                owner.transform.position = new Vector3(8, 0, 9);
                Invoke(approach, "Enter", context);
                object[] args = { "NpcCombat.EngagementOriginPosition", Vector3.zero };
                var found = (bool)context.GetType().GetMethod("TryGetValue").MakeGenericMethod(typeof(Vector3)).Invoke(context, args);
                Assert.That(found, Is.True);
                Assert.That(args[1], Is.EqualTo(new Vector3(2, 0, 3)));
                Invoke(context, "RemoveValue", "NpcCombat.EngagementOriginPosition");
                Invoke(context, "RemoveValue", "NpcCombat.EngagementOriginRotation");
                Invoke(approach, "Enter", context);
                args[1] = Vector3.zero;
                context.GetType().GetMethod("TryGetValue").MakeGenericMethod(typeof(Vector3)).Invoke(context, args);
                Assert.That(args[1], Is.EqualTo(new Vector3(8, 0, 9)), "Approach must record a fresh origin after return is interrupted.");
            }
            finally
            {
                Object.DestroyImmediate(entry);
                Object.DestroyImmediate(approach);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void LoneAttackerCanFightFromEitherSideWithoutCrossingTarget()
        {
            var owner = new GameObject("Lone attacker");
            var other = new GameObject("Second attacker");
            var victim = new GameObject("Target");
            try
            {
                victim.transform.position = new Vector3(0, 1000, 0);
                owner.transform.position = victim.transform.position + Vector3.back * 0.5f;
                owner.transform.forward = Vector3.forward;
                other.transform.position = victim.transform.position + Vector3.forward * 0.5f;
                other.transform.forward = Vector3.back;
                var target = victim.AddComponent(Runtime("TargetLock.TargetLockTarget"));
                var statsConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StatsConfig.asset", Runtime("UI.StatsConfig"));
                var staminaConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StaminaConfig.asset", Runtime("Stats.StaminaConfig"));
                var stats = Activator.CreateInstance(Runtime("Stats.StatsController"), statsConfig, staminaConfig);
                var receiver = Activator.CreateInstance(Runtime("Combat.CharacterDamageReceiver"), victim.transform, stats, null, null, null);
                Invoke(victim.AddComponent(Runtime("Combat.DamageReceiverHost")), "Construct", receiver);
                var registry = Activator.CreateInstance(Runtime("NPC.NpcCombatRegistry"));
                var config = AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcCombatConfig.asset", Runtime("NPC.NpcCombatConfig"));
                var visionConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcVisionConfig.asset", Runtime("NPC.NpcVisionConfig"));
                var itemType = Runtime("Inventory.Item.ItemConfig");
                var sword = AssetDatabase.LoadAssetAtPath("Assets/Configs/Items/Weapons/Swords/Sword_7.asset", itemType);
                var combatType = Runtime("NPC.NpcCombatService");
                var constructor = combatType.GetConstructors().Single();
                object Fighter(GameObject obj)
                {
                    var vision = obj.AddComponent(Runtime("NPC.NpcVision"));
                    Invoke(vision, "Construct", visionConfig);
                    var inventory = Activator.CreateInstance(Runtime("Inventory.Inventories.MerchantInventory"));
                    inventory.GetType().GetMethod("TryAdd", new[] { itemType }).Invoke(inventory, new[] { sword });
                    var args = new object[constructor.GetParameters().Length];
                    args[0] = obj.transform; args[1] = vision; args[2] = config; args[4] = inventory; args[11] = registry;
                    var fighter = constructor.Invoke(args);
                    combatType.GetProperty("CurrentTarget").GetSetMethod(true).Invoke(fighter, new[] { target });
                    return fighter;
                }
                var fighterA = Fighter(owner);
                Invoke(registry, "Register", fighterA);
                Assert.That(combatType.GetProperty("CanStartAttack").GetValue(fighterA), Is.EqualTo(true), "Close opponent on the negative Z side must be attackable.");
                object[] destination = { Vector3.zero, 0f };
                Assert.That(combatType.GetMethod("TryGetApproachDestination").Invoke(fighterA, destination), Is.EqualTo(true));
                Assert.That(((Vector3)destination[0]).z, Is.LessThan(victim.transform.position.z), "Approach must stay on the attacker's side.");
                var fighterB = Fighter(other);
                Invoke(registry, "Register", fighterB);
                var atSlot = combatType.GetMethod("IsAtDirectCombatSlot", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(atSlot.Invoke(fighterA, null), Is.EqualTo(false), "Group fighters still need to reach their sectors.");
                Assert.That(atSlot.Invoke(fighterB, null), Is.EqualTo(false));
            }
            finally
            {
                Object.DestroyImmediate(victim);
                Object.DestroyImmediate(other);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void UnsuccessfulRetreatPreventsImmediateRepeatedRetreatAndClearsOnExit()
        {
            var owner = new GameObject("Retreating fighter");
            var victim = new GameObject("Pursuing target");
            try
            {
                var target = victim.AddComponent(Runtime("TargetLock.TargetLockTarget"));
                var statsConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StatsConfig.asset", Runtime("UI.StatsConfig"));
                var staminaConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StaminaConfig.asset", Runtime("Stats.StaminaConfig"));
                var stats = Activator.CreateInstance(Runtime("Stats.StatsController"), statsConfig, staminaConfig);
                var receiver = Activator.CreateInstance(Runtime("Combat.CharacterDamageReceiver"), victim.transform, stats, null, null, null);
                Invoke(victim.AddComponent(Runtime("Combat.DamageReceiverHost")), "Construct", receiver);
                var config = AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcCombatConfig.asset", Runtime("NPC.NpcCombatConfig"));
                var combatType = Runtime("NPC.NpcCombatService");
                var constructor = combatType.GetConstructors().Single();
                var args = new object[constructor.GetParameters().Length];
                args[0] = owner.transform; args[2] = config;
                var combat = constructor.Invoke(args);
                combatType.GetProperty("CurrentTarget").GetSetMethod(true).Invoke(combat, new[] { target });
                victim.transform.position = Vector3.forward * 2f;
                Invoke(combat, "BeginKeepDistanceOrbit");
                var canRetreat = combatType.GetMethod("CanUseSpacingRetreat", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(canRetreat.Invoke(combat, null), Is.EqualTo(true));
                bool stopped = false;
                for (int i = 1; i <= 20 && !stopped; i++)
                {
                    owner.transform.position = Vector3.back * (i * 0.1f);
                    victim.transform.position = Vector3.forward * (2f - i * 0.1f);
                    stopped = (bool)Invoke(combat, "ShouldStopUnsuccessfulRetreat", 0.1f);
                }
                Assert.That(stopped, Is.True);
                Assert.That(canRetreat.Invoke(combat, null), Is.EqualTo(false));
                Invoke(combat, "EndKeepDistanceOrbit");
                Assert.That(canRetreat.Invoke(combat, null), Is.EqualTo(false));
                Invoke(combat, "ClearTarget");
                Assert.That(canRetreat.Invoke(combat, null), Is.EqualTo(true));
            }
            finally
            {
                Object.DestroyImmediate(victim);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void FailedStrafeDoesNotChooseZeroWeightEvasion()
        {
            var owner = new GameObject("Maneuver owner");
            var victim = new GameObject("Maneuver target");
            var config = Object.Instantiate(AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcCombatConfig.asset", Runtime("NPC.NpcCombatConfig")));
            try
            {
                owner.transform.position = new Vector3(0, 1000, 0);
                owner.transform.forward = Vector3.back;
                victim.transform.position = owner.transform.position + Vector3.back * 1.65f;
                var target = victim.AddComponent(Runtime("TargetLock.TargetLockTarget"));
                var statsConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StatsConfig.asset", Runtime("UI.StatsConfig"));
                var staminaConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StaminaConfig.asset", Runtime("Stats.StaminaConfig"));
                var stats = Activator.CreateInstance(Runtime("Stats.StatsController"), statsConfig, staminaConfig);
                var receiver = Activator.CreateInstance(Runtime("Combat.CharacterDamageReceiver"), victim.transform, stats, null, null, null);
                Invoke(victim.AddComponent(Runtime("Combat.DamageReceiverHost")), "Construct", receiver);
                var vision = owner.AddComponent(Runtime("NPC.NpcVision"));
                Invoke(vision, "Construct", AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcVisionConfig.asset", Runtime("NPC.NpcVisionConfig")));
                var inventory = Activator.CreateInstance(Runtime("Inventory.Inventories.MerchantInventory"));
                var itemType = Runtime("Inventory.Item.ItemConfig");
                var sword = AssetDatabase.LoadAssetAtPath("Assets/Configs/Items/Weapons/Swords/Sword_7.asset", itemType);
                inventory.GetType().GetMethod("TryAdd", new[] { itemType }).Invoke(inventory, new[] { sword });
                var configType = config.GetType();
                foreach (var name in new[] { "PostAttackImmediateAttackWeight", "PostAttackBackstepWeight", "PostAttackCircleWeight", "PostAttackWaitWeight", "PostAttackKeepDistanceWeight" })
                    configType.GetProperty(name).GetSetMethod(true).Invoke(config, new object[] { 0f });
                configType.GetProperty("PostAttackStrafeWeight").GetSetMethod(true).Invoke(config, new object[] { 1f });
                var registry = Activator.CreateInstance(Runtime("NPC.NpcCombatRegistry"));
                var combatType = Runtime("NPC.NpcCombatService");
                var constructor = combatType.GetConstructors().Single();
                var args = new object[constructor.GetParameters().Length];
                args[0] = owner.transform; args[1] = vision; args[2] = config; args[4] = inventory; args[11] = registry;
                var combat = constructor.Invoke(args);
                combatType.GetProperty("CurrentTarget").GetSetMethod(true).Invoke(combat, new[] { target });
                Invoke(registry, "Register", combat);
                Assert.That(combatType.GetProperty("CanStartAttack").GetValue(combat), Is.EqualTo(true));
                Assert.That(Invoke(combat, "SelectPostAttackDecision").ToString(), Is.EqualTo("Attack"));
            }
            finally
            {
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(victim);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void ParticipantSnapshotUpdatesWhenRosterOrTargetChanges()
        {
            var first = new GameObject("First fighter");
            var second = new GameObject("Second fighter");
            var victim = new GameObject("Shared target");
            try
            {
                var target = victim.AddComponent(Runtime("TargetLock.TargetLockTarget"));
                var statsConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StatsConfig.asset", Runtime("UI.StatsConfig"));
                var staminaConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StaminaConfig.asset", Runtime("Stats.StaminaConfig"));
                var stats = Activator.CreateInstance(Runtime("Stats.StatsController"), statsConfig, staminaConfig);
                var receiver = Activator.CreateInstance(Runtime("Combat.CharacterDamageReceiver"), victim.transform, stats, null, null, null);
                Invoke(victim.AddComponent(Runtime("Combat.DamageReceiverHost")), "Construct", receiver);
                var registry = Activator.CreateInstance(Runtime("NPC.NpcCombatRegistry"));
                var sword = AssetDatabase.LoadAssetAtPath("Assets/Configs/Items/Weapons/Swords/Sword_7.asset", Runtime("Inventory.Item.ItemConfig"));
                var inventoryType = Runtime("Inventory.Inventories.MerchantInventory");
                var firstInventory = Activator.CreateInstance(inventoryType);
                var secondInventory = Activator.CreateInstance(inventoryType);
                var add = inventoryType.GetMethod("TryAdd", new[] { Runtime("Inventory.Item.ItemConfig") });
                Assert.That(add.Invoke(firstInventory, new[] { sword }), Is.EqualTo(true));
                Assert.That(add.Invoke(secondInventory, new[] { sword }), Is.EqualTo(true));
                var combatType = Runtime("NPC.NpcCombatService");
                var constructor = combatType.GetConstructors().Single();
                object CreateFighter(GameObject obj, object inventory)
                {
                    var args = new object[constructor.GetParameters().Length];
                    args[0] = obj.transform; args[4] = inventory; args[11] = registry;
                    var service = constructor.Invoke(args);
                    combatType.GetProperty("CurrentTarget").GetSetMethod(true).Invoke(service, new[] { target });
                    return service;
                }
                var a = CreateFighter(first, firstInventory);
                var b = CreateFighter(second, secondInventory);
                Invoke(registry, "Register", a);
                Invoke(a, "BeginStateMachineTick");
                var snapshot = combatType.GetMethod("GetParticipantSnapshot", BindingFlags.NonPublic | BindingFlags.Instance);
                int Count() => (int)snapshot.Invoke(a, null).GetType().GetField("Item2").GetValue(snapshot.Invoke(a, null));
                Assert.That(Count(), Is.EqualTo(1));
                Invoke(registry, "Register", b);
                Assert.That(Count(), Is.EqualTo(2));
                Invoke(b, "ClearTarget");
                Assert.That(Count(), Is.EqualTo(1));
                Invoke(a, "EndStateMachineTick");
            }
            finally
            {
                Object.DestroyImmediate(victim);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(first);
            }
        }

        [Test]
        public void VisibleTargetChangesOnlyForSubstantiallyCloserEnemy()
        {
            var owner = new GameObject("Combat owner");
            var currentObject = new GameObject("Current target");
            var candidateObject = new GameObject("Candidate target");
            try
            {
                owner.transform.position = new Vector3(0, 1000, 0);
                currentObject.transform.position = owner.transform.position + Vector3.forward * 6;
                candidateObject.transform.position = owner.transform.position + Vector3.forward * 5;
                var targetType = Runtime("TargetLock.TargetLockTarget");
                var current = currentObject.AddComponent(targetType);
                var candidate = candidateObject.AddComponent(targetType);
                var hostType = Runtime("Combat.DamageReceiverHost");
                var statsType = Runtime("Stats.StatsController");
                var statsConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StatsConfig.asset", Runtime("UI.StatsConfig"));
                var staminaConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/Stats/StaminaConfig.asset", Runtime("Stats.StaminaConfig"));
                var stats = Activator.CreateInstance(statsType, statsConfig, staminaConfig);
                var receiverType = Runtime("Combat.CharacterDamageReceiver");
                var receiver = Activator.CreateInstance(receiverType, currentObject.transform, stats, null, null, null);
                Invoke(currentObject.AddComponent(hostType), "Construct", receiver);
                var vision = owner.AddComponent(Runtime("NPC.NpcVision"));
                var visionConfig = AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcVisionConfig.asset", Runtime("NPC.NpcVisionConfig"));
                Invoke(vision, "Construct", visionConfig);
                var config = AssetDatabase.LoadAssetAtPath("Assets/Configs/NPC/NpcCombatConfig.asset", Runtime("NPC.NpcCombatConfig"));
                var combatType = Runtime("NPC.NpcCombatService");
                var constructor = combatType.GetConstructors().Single();
                var args = new object[constructor.GetParameters().Length];
                args[0] = owner.transform; args[1] = vision; args[2] = config;
                var combat = constructor.Invoke(args);
                combatType.GetProperty("CurrentTarget").GetSetMethod(true).Invoke(combat, new[] { current });
                var decide = combatType.GetMethod("ShouldSwitchToVisibleTarget", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(decide.Invoke(combat, new[] { candidate }), Is.EqualTo(false));
                candidateObject.transform.position = owner.transform.position + Vector3.forward * 4;
                Assert.That(decide.Invoke(combat, new[] { candidate }), Is.EqualTo(true));
            }
            finally
            {
                Object.DestroyImmediate(candidateObject);
                Object.DestroyImmediate(currentObject);
                Object.DestroyImmediate(owner);
            }
        }

        private static Type Runtime(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name).Invoke(target, args);
    }
}
