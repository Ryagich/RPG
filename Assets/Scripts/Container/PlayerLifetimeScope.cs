using CameraScripts;
using Combat;
using CharacterAnimation;
using Dialogue;
using Factions;
using Interactable;
using Inventory;
using Inventory.Inventories;
using Inventory.Item;
using Inventory.Looting;
using Money;
using Movement;
using Player;
using Quests;
using Stats;
using TargetLock;
using GameAudio;
using UI;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using Saves;
using World.Grass;

namespace Container
{
    public class PlayerLifetimeScope : LifetimeScope, IFactionMember
    {
        private const string CorpseZoneName = "Corpse Interactable Zone";

        [SerializeField] private CanvasLifetimeScope canvasLifetimeScope;
        [SerializeField] private Character.CharacterInfo characterInfo;
        [SerializeField] private InventoryConfig inventoryConfig;
        [Header("Visuals")]
        [SerializeField] private CharacterVisualConfig defaultVisualConfig;
        [Header("Faction")]
        [SerializeField] private FactionConfig faction;
        [Header("Initial Inventory")]
        [SerializeField] private ItemSetConfig itemSetConfig;
        [SerializeField, Min(0.1f)] private float corpseInteractionRadius = 1.8f;

        public FactionConfig Faction => faction;

        protected override void Configure(IContainerBuilder builder)
        {
            var characterController = GetComponentInChildren<CharacterController>(true);
            builder.RegisterComponentInHierarchy<CharacterController>().UnderTransform(transform).AsSelf();
            if (characterController != null)
            {
                builder.RegisterEntryPoint(resolver => new GrassDeformationSource(
                        characterController, resolver.Resolve<GrassDeformationRegistry>(), isAnchor: true),
                    Lifetime.Scoped).AsSelf();
                var waterContactTracker = characterController.GetComponent<CharacterWaterContactTracker>()
                                          ?? characterController.gameObject.AddComponent<CharacterWaterContactTracker>();
                builder.RegisterComponent(waterContactTracker).AsSelf();
            }
            builder.RegisterComponentInHierarchy<Animator>().UnderTransform(transform).AsSelf();
            var animator = GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                var footIk = animator.GetComponent<CharacterFootIkRuntime>()
                             ?? animator.gameObject.AddComponent<CharacterFootIkRuntime>();
                builder.RegisterComponent(footIk).AsSelf();
                var headLook = animator.GetComponent<PlayerHeadLookRuntime>()
                               ?? animator.gameObject.AddComponent<PlayerHeadLookRuntime>();
                builder.RegisterComponent(headLook).AsSelf();
                var animationEventReceiver = animator.GetComponent<CharacterAnimationEventReceiver>()
                                             ?? animator.gameObject.AddComponent<CharacterAnimationEventReceiver>();
                builder.RegisterComponent(animationEventReceiver).AsSelf();
            }
            var ragdollController = GetComponent<PlayerRagdollController>() ?? gameObject.AddComponent<PlayerRagdollController>();
            builder.RegisterComponent(ragdollController).AsSelf();
            builder.RegisterComponentInHierarchy<CharacterVisualRoot>().UnderTransform(transform).AsSelf();
            var corpseLootController = GetComponent<CorpseLootController>() ?? gameObject.AddComponent<CorpseLootController>();
            builder.RegisterComponent(corpseLootController).AsSelf();
            builder.RegisterComponentInHierarchy<PlayerWeaponHandAnchor>().UnderTransform(transform).AsSelf();
            builder.RegisterComponentInHierarchy<PlayerWeaponAnimationEventReceiver>().UnderTransform(transform).AsSelf();
            var corpseInteractable = GetComponent<Interactable.Interactable>() ?? gameObject.AddComponent<Interactable.Interactable>();
            corpseInteractable.InteractionMode = InteractionMode.Manual;
            builder.RegisterComponent(corpseInteractable).AsSelf();
            var corpseLootAvailability = GetComponent<CorpseLootAvailability>() ?? gameObject.AddComponent<CorpseLootAvailability>();
            builder.RegisterComponent(corpseLootAvailability).AsSelf();
            EnsureCorpseInteractionZone();

            builder.RegisterInstance(transform);
            builder.RegisterInstance("Player").Keyed("Scope ID");

            builder.RegisterInstance(characterInfo).AsSelf();
            if (inventoryConfig != null)
            {
                builder.RegisterInstance(inventoryConfig).AsSelf();
            }

            if (defaultVisualConfig != null)
            {
                builder.RegisterInstance(defaultVisualConfig).AsSelf();
            }

            if (faction != null)
            {
                builder.RegisterInstance(faction).AsSelf();
            }

            if (itemSetConfig != null)
            {
                builder.RegisterInstance(itemSetConfig).AsSelf();
                builder.RegisterEntryPoint<InitialInventoryItemSetApplier>().AsSelf();
            }

            var founder = gameObject.AddComponent<InteractableFounder>();
            builder.RegisterComponent(founder).AsSelf();

            var damageReceiverHost = GetComponent<DamageReceiverHost>() ?? gameObject.AddComponent<DamageReceiverHost>();
            builder.RegisterComponent(damageReceiverHost).AsSelf();
            var targetLockTarget = GetComponent<TargetLockTarget>() ?? gameObject.AddComponent<TargetLockTarget>();
            builder.RegisterComponent(targetLockTarget).AsSelf();

            builder.RegisterBuildCallback(_ =>
                                          {
                                              CreateChildFromPrefab(canvasLifetimeScope);
                                          });

            builder.RegisterEntryPoint<CameraMotor>().AsSelf();
            builder.RegisterEntryPoint<DialogueCameraCoordinator>().AsSelf();
            builder.RegisterEntryPoint<DialogueParticipantPositioningCoordinator>().AsSelf();
            builder.Register<TargetLockTargetFilter>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<TargetLockController>().AsSelf();
            builder.Register<PlayerGravity>(Lifetime.Scoped)
                   .AsSelf()
                   .As<ICharacterVerticalMotionSource>();
            builder.RegisterEntryPoint<PlayerJump>().AsSelf().As<System.IDisposable>();
            builder.Register<PlayerMovementIntent>(Lifetime.Scoped).AsSelf();
            builder.Register<PlayerFacingController>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<PlayerMovementController>().AsSelf();
            builder.RegisterEntryPoint<CharacterWaterDetector>()
                   .AsSelf()
                   .As<ICharacterAirborneStateBlocker>();
            builder.Register<CharacterWaterBottomProbe>(Lifetime.Scoped);
            builder.Register<CharacterWaterSurfaceConstraint>(Lifetime.Scoped)
                   .AsSelf()
                   .As<ICharacterVerticalMotionConstraint>();
            builder.Register<PlayerMovement>(Lifetime.Scoped)
                   .AsSelf()
                   .As<ICharacterPlanarMotionSource>()
                   .As<System.IDisposable>();
            builder.Register<PlayerWadingStaminaMovementState>(Lifetime.Scoped)
                   .As<IStaminaMovementState>();
            builder.RegisterEntryPoint<CharacterMotor>().AsSelf();
            builder.RegisterEntryPoint<SprintCameraCoordinator>();
            builder.RegisterEntryPoint<PlayerFootstepPlayer>().AsSelf();
            builder.RegisterEntryPoint<PlayerAnimationController>()
                   .AsSelf()
                   .As<System.IDisposable>();
            builder.RegisterEntryPoint<CharacterWaterEntryControlLock>()
                   .AsSelf()
                   .As<System.IDisposable>();
            builder.RegisterEntryPoint<PlayerInteractableLogic>().AsSelf();
            builder.RegisterEntryPoint<ItemHolderInteractableLogic>().AsSelf();
            builder.Register<StatsController>(Lifetime.Singleton).AsSelf();
            builder.Register<StatFillers>(Lifetime.Singleton).AsSelf();
            builder.RegisterInstance(new AdditionalStatsPeriodicDrainPolicy(true)).As<IAdditionalStatsPeriodicDrainPolicy>();
            builder.RegisterEntryPoint<StatsPeriodicChanger>().AsSelf();
            builder.RegisterEntryPoint<StaminaPeriodicChanger>().AsSelf();
            builder.RegisterEntryPoint<StaminaMovementChanger>().AsSelf();
            builder.RegisterEntryPoint<WadingStaminaChanger>().AsSelf();
            builder.RegisterEntryPoint<EquippedDefenseStatsChanger>().AsSelf();

            // Player and NPC must keep the same character systems; only the control source differs:
            // player input drives these systems for Player, while the state machine drives them for NPC.
            builder.Register<CharacterActionState>(Lifetime.Scoped).AsSelf();
            builder.Register<PlayerCharacterAnimationState>(Lifetime.Scoped)
                   .As<ICharacterAnimationState>()
                   .AsSelf();
            builder.RegisterEntryPoint<PlayerCharacterAnimationControlHandler>()
                   .AsSelf()
                   .As<System.IDisposable>();
            builder.Register<CharacterRootMotionController>(Lifetime.Scoped)
                   .AsSelf()
                   .As<IStartable>()
                   .As<System.IDisposable>();
            builder.RegisterEntryPoint<CharacterAirborneAnimationController>()
                   .AsSelf()
                   .As<System.IDisposable>();
            builder.RegisterEntryPoint<CharacterFallController>()
                   .AsSelf()
                   .As<System.IDisposable>();
            builder.Register<PlayerHitReactionController>(Lifetime.Scoped)
                   .AsSelf()
                   .As<ICharacterHitReactionController>()
                   .As<IStartable>()
                   .As<ITickable>()
                   .As<System.IDisposable>();
            builder.Register<CharacterDamageReceiver>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<EquippedItemVisualController>().AsSelf();
            builder.RegisterEntryPoint<PlayerDeathController>().AsSelf();
            builder.RegisterEntryPoint<CorpseLootInteractableLogic>().AsSelf();

            builder.RegisterEntryPoint<PlayerInventory>()
                   .As<IInventory>()
                   .As<IEquipmentInventory>()
                   .As<ICharacterInventoryCapacity>()
                   .As<IInventoryOverflow>()
                   .AsSelf();
            builder.Register<CharacterWorldItemDropper>(Lifetime.Scoped).AsSelf();
            builder.Register<EquippedWeaponDropService>(Lifetime.Scoped).AsSelf();
            builder.Register(_ => new MoneyStorage(112), Lifetime.Singleton).AsSelf();
            builder.Register<QuestController>(Lifetime.Singleton).AsSelf();
            builder.RegisterEntryPoint<QuestAutomaticTransitionService>().AsSelf();
            builder.RegisterEntryPoint<PlayerSaveCoordinator>().AsSelf();
            builder.RegisterEntryPoint<InventoryHandController>().AsSelf();
            builder.Register<Trade.TradeHandInteractionService>(Lifetime.Singleton);
            builder.RegisterEntryPoint<PlayerFastSlotsController>().AsSelf();
            builder.Register<PlayerWeaponDrawingBlockState>(Lifetime.Scoped).AsSelf();
            builder.Register<PlayerWeaponInHandController>(Lifetime.Singleton)
                   .AsSelf()
                   .As<IEquippedWeaponVisual>()
                   .As<IStartable>()
                   .As<ITickable>()
                   .As<System.IDisposable>();
            builder.RegisterEntryPoint<PlayerWadingWeaponDrawingBlocker>()
                   .AsSelf()
                   .As<System.IDisposable>();
        }

        private void EnsureCorpseInteractionZone()
        {
            var zoneTransform = transform.Find(CorpseZoneName);
            if (zoneTransform == null)
            {
                var zoneObject = new GameObject(CorpseZoneName);
                zoneTransform = zoneObject.transform;
                zoneTransform.SetParent(transform, false);
                zoneTransform.localPosition = new Vector3(0f, 1f, 0f);
            }

            var interactableLayer = LayerMask.NameToLayer("Interactable");
            if (interactableLayer >= 0)
            {
                zoneTransform.gameObject.layer = interactableLayer;
            }

            var trigger = zoneTransform.GetComponent<SphereCollider>();
            if (trigger == null)
            {
                trigger = zoneTransform.gameObject.AddComponent<SphereCollider>();
            }

            trigger.isTrigger = true;
            trigger.center = Vector3.zero;
            trigger.radius = corpseInteractionRadius;
        }
    }
}
