using Combat;
using Inventory.Inventories;
using Inventory.Looting;
using Player;
using StateMachine;
using StateMachine.Graph;
using StateMachine.Behaviours;
using System.Linq;
using Stats;
using UnityEngine;
using VContainer.Unity;
using RuntimeStateMachine = StateMachine.StateMachine;

namespace NPC
{
    public sealed class NpcStateMachineRunner : IStartable, ITickable, System.IDisposable
    {
        private readonly StateMachineGraph stateMachineGraph;
        private readonly Transform ownerTransform;
        private readonly StatsController statsController;
        private readonly IEquipmentInventory inventory;
        private readonly CharacterDamageReceiver damageReceiver;
        private readonly CharacterActionState actionState;
        private readonly PlayerRagdollController ragdollController;
        private readonly CharacterController characterController;
        private readonly Animator animator;
        private readonly NpcNavMeshController navMeshController;
        private readonly NpcVision npcVision;
        private readonly NpcItemVisionSensor itemVisionSensor;
        private readonly CharacterVisionSensor characterVisionSensor;
        private readonly NpcItemInterest itemInterest;
        private readonly NpcInventoryPlanner inventoryPlanner;
        private readonly NpcItemPickupService itemPickupService;
        private readonly NpcCombatService combatService;
        private readonly NpcCombatConfig combatConfig;
        private readonly NpcDialogueController dialogueController;
        private readonly ICharacterHitReactionController hitReactionController;
        private readonly Inventory.EquippedWeaponDropService equippedWeaponDropService;
        private readonly NpcItemPickupConfig itemPickupConfig;
        private readonly CorpseLootController corpseLootController;

        private RuntimeStateMachine stateMachine;
        private Container.NpcLifetimeScope npcScope;
        private bool isExternallyControlled;
        private NpcIdleAnimationController idleAnimations;

        /// <summary>
        /// Temporarily gives an owning gameplay session control of this NPC. The normal graph is
        /// preserved and resumes unchanged once control is released.
        /// </summary>
        public void SetExternalControl(bool isControlled)
        {
            isExternallyControlled = isControlled;
            if (isControlled) idleAnimations?.SetAvailable(false);
            if (isControlled)
            {
                navMeshController?.Stop();
                combatService?.ClearAttackRequest();
            }
        }

        public NpcStateMachineRunner(
            StateMachineGraph stateMachineGraph,
            Transform ownerTransform,
            StatsController statsController,
            IEquipmentInventory inventory,
            CharacterDamageReceiver damageReceiver,
            CharacterActionState actionState,
            PlayerRagdollController ragdollController,
            CharacterController characterController,
            Animator animator,
            NpcNavMeshController navMeshController,
            NpcVision npcVision,
            NpcItemVisionSensor itemVisionSensor,
            CharacterVisionSensor characterVisionSensor,
            NpcItemInterest itemInterest,
            NpcInventoryPlanner inventoryPlanner,
            NpcItemPickupService itemPickupService,
            NpcCombatService combatService,
            NpcCombatConfig combatConfig,
            NpcDialogueController dialogueController,
            ICharacterHitReactionController hitReactionController,
            Inventory.EquippedWeaponDropService equippedWeaponDropService,
            NpcItemPickupConfig itemPickupConfig,
            CorpseLootController corpseLootController)
        {
            this.stateMachineGraph = stateMachineGraph;
            this.ownerTransform = ownerTransform;
            this.statsController = statsController;
            this.inventory = inventory;
            this.damageReceiver = damageReceiver;
            this.actionState = actionState;
            this.ragdollController = ragdollController;
            this.characterController = characterController;
            this.animator = animator;
            this.navMeshController = navMeshController;
            this.npcVision = npcVision;
            this.itemVisionSensor = itemVisionSensor;
            this.characterVisionSensor = characterVisionSensor;
            this.itemInterest = itemInterest;
            this.inventoryPlanner = inventoryPlanner;
            this.itemPickupService = itemPickupService;
            this.combatService = combatService;
            this.combatConfig = combatConfig;
            this.dialogueController = dialogueController;
            this.hitReactionController = hitReactionController;
            this.equippedWeaponDropService = equippedWeaponDropService;
            this.itemPickupConfig = itemPickupConfig;
            this.corpseLootController = corpseLootController;
        }

        public void Start()
        {
            npcScope = ownerTransform != null
                ? ownerTransform.GetComponent<Container.NpcLifetimeScope>()
                : null;
            ragdollController?.ConfigureTriggerRagdoll();

            var context = new StateMachineContext
            {
                Owner = ownerTransform != null ? ownerTransform.gameObject : null
            };

            idleAnimations = new NpcIdleAnimationController(animator, inventory, npcScope != null ? npcScope.Gender : Inventory.CharacterGender.Male);
            npcScope?.SetIdleAnimationController(idleAnimations);
            context.SetService(npcScope);
            context.SetService(idleAnimations);
            context.SetService(stateMachineGraph);
            context.SetService(statsController);
            context.SetService(inventory);
            context.SetService(damageReceiver);
            context.SetService(actionState);
            context.SetService(ragdollController);
            context.SetService(characterController);
            context.SetService(animator);
            context.SetService(navMeshController);
            context.SetService(npcVision);
            context.SetService(itemVisionSensor);
            context.SetService(characterVisionSensor);
            context.SetService(itemInterest);
            context.SetService(inventoryPlanner);
            context.SetService(itemPickupService);
            context.SetService(combatService);
            context.SetService(combatConfig);
            context.SetService(dialogueController);
            context.SetService(hitReactionController);
            context.SetService(equippedWeaponDropService);
            context.SetService(itemPickupConfig);
            context.SetService(corpseLootController);

            stateMachine = new RuntimeStateMachine(stateMachineGraph, context);
            stateMachine.Start();
            UpdateRuntimeDebugInfo();
        }

        public void Tick()
        {
            if (isExternallyControlled)
            {
                UpdateRuntimeDebugInfo();
                return;
            }

            combatService?.RefreshTargetVisibility();
            combatService?.BeginStateMachineTick();
            UpdateIdleAnimationAvailability();
            try
            {
                stateMachine?.Tick(Time.deltaTime);
            }
            finally
            {
                combatService?.EndStateMachineTick();
            }
            UpdateRuntimeDebugInfo();
        }

        public void Dispose()
        {
            idleAnimations?.SetAvailable(false);
            npcScope?.SetIdleAnimationController(null);
        }

        private void UpdateRuntimeDebugInfo()
        {
            if (npcScope == null)
            {
                return;
            }

            UpdateIdleAnimationAvailability();
            var stateName = stateMachine?.CurrentState != null
                ? stateMachine.CurrentState.name
                : "None";
            npcScope.SetRuntimeDebugInfo(statsController.Hp.Value.Value, stateName);
        }

        private void UpdateIdleAnimationAvailability()
        {
            idleAnimations?.SetAvailable(!isExternallyControlled && dialogueController?.IsPositioning != true &&
                stateMachine?.CurrentState?.Behaviours != null &&
                stateMachine.CurrentState.Behaviours.Any(b => b is NpcIdleAnimationAvailabilityBehaviour));
        }
    }
}
