using Combat;
using CharacterAnimation;
using Dialogs.Graph;
using Factions;
using Inventory;
using Inventory.Inventories;
using Inventory.Item;
using Inventory.Looting;
using Money;
using Movement;
using NPC;
using Player;
using Quests;
using Quests.MapTargets;
using StateMachine.Graph;
using Stats;
using TargetLock;
using UnityEngine;
using UnityEngine.AI;
using GameAudio;
using VContainer;
using VContainer.Unity;
using World.Grass;

namespace Container
{
    public class NpcLifetimeScope : LifetimeScope, IFactionMember
    {
        private const string DialogueZoneName = "Dialogue Interactable Zone";

        [Header("Persistence")]
        [SerializeField, ReadOnlyInInspector] private string persistentCharacterId;
        [SerializeField, ReadOnlyInInspector] private bool participatesInPersistence;
        [SerializeField] private Character.CharacterInfo characterInfo;
        [SerializeField] private InventoryConfig inventoryConfig;
        [Header("Visuals")]
        [SerializeField] private CharacterVisualConfig defaultVisualConfig;
        [Header("Dialogue")]
        [SerializeField] private bool canTalk = true;
        [SerializeField] private bool teleportPlayerToDialoguePosition = true;
        [SerializeField, Min(0f)] private float dialogueParticipantDistance = 1.5f;
        [SerializeField] private DialogGraph dialog;
        [SerializeField] private StateMachineGraph stateMachineGraph;
        [Header("Faction")]
        [SerializeField] private FactionConfig faction;
        [Header("Stats")]
        [Tooltip("When enabled, water and food decrease periodically like they do for the player.")]
        [SerializeField] private bool consumeAdditionalStatsOverTime;
        [Header("Initial Inventory")]
        [Tooltip("If empty, this NPC randomly selects an item set from its faction.")]
        [SerializeField] private ItemSetConfig itemSetConfigOverride;
        [SerializeField, Min(0f)] private float pickNoseDuration = 5f;
        [SerializeField] private global::Dialogue.DialogueAnimation idleAnimation;
        private NpcIdleAnimationController idleAnimationController;
        public float PickNoseDuration => pickNoseDuration;
        public CharacterGender Gender => defaultVisualConfig != null ? defaultVisualConfig.Gender : CharacterGender.Male;
        public NpcIdleAnimationController IdleAnimationController => idleAnimationController;
        public void SetIdleAnimationController(NpcIdleAnimationController controller) => idleAnimationController = controller;
        [Header("Combat AI")]
        [Tooltip("If empty, this NPC uses the combat profile assigned to its faction.")]
        [SerializeField] private NpcCombatProfile combatProfileOverride;
        [SerializeField, ReadOnlyInInspector] private float currentHp;
        [SerializeField, ReadOnlyInInspector] private string currentState = "Not Started";
        private NpcCombatProfile assignedCombatProfile;

        public StateMachineGraph StateMachineGraph => stateMachineGraph;
        public FactionConfig Faction => faction;
        public string PersistentCharacterId => characterInfo != null && characterInfo.IsUniqueCharacter
            ? characterInfo.CharacterId
            : persistentCharacterId;
        public bool ParticipatesInPersistence => participatesInPersistence;
        public NpcCombatProfile CombatProfile => assignedCombatProfile ?? combatProfileOverride ?? faction?.CombatProfile;
        public bool CanTalk => canTalk;
        public float CurrentHp => currentHp;
        public string CurrentState => currentState;

        public void SetRuntimeDebugInfo(float hp, string stateName)
        {
            currentHp = hp;
            currentState = string.IsNullOrWhiteSpace(stateName) ? "None" : stateName;
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                return;
            }

#if UNITY_EDITOR
            EnsurePersistentCharacterIdInEditor();
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Assigns an immutable identity to one authored scene instance. Prefab assets deliberately
        /// remain empty: every scene placement must receive its own identity instead of sharing the
        /// prefab's value.
        /// </summary>
        public bool EnsurePersistentCharacterIdInEditor()
        {
            if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            {
                return false;
            }

            bool changed = false;
            if (characterInfo == null || !characterInfo.IsUniqueCharacter)
            {
                // This value is an identity of this particular scene placement.  Do not put
                // a faction, prefab or hierarchy-derived prefix in it: the GUID must remain
                // independent of all mutable authoring and runtime structure.
                if (!System.Guid.TryParse(persistentCharacterId, out _))
                {
                    persistentCharacterId = System.Guid.NewGuid().ToString("N");
                    changed = true;
                }
            }

            if (!participatesInPersistence)
            {
                participatesInPersistence = true;
                changed = true;
            }

            if (changed)
            {
                UnityEditor.EditorUtility.SetDirty(this);
                if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(this))
                {
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
                }
            }

            return changed;
        }
#endif

        protected override void Configure(IContainerBuilder builder)
        {
            assignedCombatProfile = combatProfileOverride ?? faction?.GetRandomCombatProfile();

            var itemVisionSensor = GetItemVisionSensor();
            if (itemVisionSensor == null)
            {
                Debug.LogError($"{nameof(NpcLifetimeScope)} on {name} requires a root {nameof(NpcItemVisionSensor)}.", this);
                return;
            }

            var characterVisionSensor = GetCharacterVisionSensor();
            if (characterVisionSensor == null)
            {
                Debug.LogError($"{nameof(NpcLifetimeScope)} on {name} requires a root {nameof(CharacterVisionSensor)}.", this);
                return;
            }

            if (!HasDialogueInteractionZone())
            {
                Debug.LogError($"{nameof(NpcLifetimeScope)} on {name} requires a child '{DialogueZoneName}' with a {nameof(SphereCollider)}.", this);
                return;
            }

            builder.RegisterComponentInHierarchy<CharacterController>().UnderTransform(transform).AsSelf();
            var grassController = GetComponentInChildren<CharacterController>(true);
            if (grassController != null)
            {
                builder.RegisterEntryPoint(resolver => new GrassDeformationSource(
                        grassController, resolver.Resolve<GrassDeformationRegistry>(), isAnchor: false),
                    Lifetime.Scoped).AsSelf();
            }
            builder.RegisterComponentInHierarchy<Animator>().UnderTransform(transform).AsSelf();
            var animator = GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                var footIk = animator.GetComponent<CharacterFootIkRuntime>()
                             ?? animator.gameObject.AddComponent<CharacterFootIkRuntime>();
                builder.RegisterComponent(footIk).AsSelf();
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
            var npcVision = GetComponent<NpcVision>() ?? gameObject.AddComponent<NpcVision>();
            builder.RegisterComponent(npcVision).AsSelf();
            builder.RegisterComponent(itemVisionSensor).AsSelf();
            builder.RegisterComponent(characterVisionSensor).AsSelf();
            var npcItemInterest = GetComponent<NpcItemInterest>() ?? gameObject.AddComponent<NpcItemInterest>();
            builder.RegisterComponent(npcItemInterest).AsSelf();
            var targetLockTarget = GetComponent<TargetLockTarget>() ?? gameObject.AddComponent<TargetLockTarget>();
            builder.RegisterComponent(targetLockTarget).AsSelf();
            var interactable = GetComponent<Interactable.Interactable>() ?? gameObject.AddComponent<Interactable.Interactable>();
            interactable.InteractionMode = Interactable.InteractionMode.Manual;
            builder.RegisterComponent(interactable).AsSelf();
            var dialogueAvailability = GetComponent<NpcDialogueAvailability>() ?? gameObject.AddComponent<NpcDialogueAvailability>();
            builder.RegisterComponent(dialogueAvailability).AsSelf();
            var forcedDialogueAvailability = GetComponent<NpcForcedDialogueAvailability>() ?? gameObject.AddComponent<NpcForcedDialogueAvailability>();
            builder.RegisterComponent(forcedDialogueAvailability).AsSelf();
            var questMapTarget = GetComponent<QuestMapTarget>();
            if (questMapTarget != null)
            {
                builder.RegisterComponent(questMapTarget).AsSelf();
            }

            var navMeshAgent = GetComponent<NavMeshAgent>() ?? gameObject.AddComponent<NavMeshAgent>();
            builder.RegisterComponent(navMeshAgent).AsSelf();
            builder.RegisterEntryPoint<NpcNavMeshController>()
                   .AsSelf()
                   .As<ICharacterPlanarMotionSource>()
                   .As<IStaminaMovementState>()
                   .As<System.IDisposable>();
            builder.RegisterEntryPoint<NpcFootstepPlayer>().AsSelf();

            builder.RegisterInstance(transform);
            builder.RegisterInstance("NPC").Keyed("Scope ID");
            builder.RegisterInstance(canTalk).Keyed("Can Talk");
            builder.RegisterInstance(
                new NpcDialoguePositioningSettings(teleportPlayerToDialoguePosition, dialogueParticipantDistance));
            builder.Register<NpcDialoguePositioning>(Lifetime.Scoped).AsSelf();
            if (stateMachineGraph != null)
            {
                builder.RegisterInstance(stateMachineGraph).AsSelf();
                builder.RegisterEntryPoint<NpcStateMachineRunner>().AsSelf();
                builder.RegisterEntryPoint(resolver => new NpcDialogueAnimationCoordinator(
                    resolver.Resolve<global::Dialogue.DialogueContext>(),
                    resolver.Resolve<Interactable.Interactable>(),
                    resolver.Resolve<NpcDialogueController>(), this), Lifetime.Scoped).AsSelf();
            }
            else
            {
                Debug.LogWarning($"{nameof(NpcLifetimeScope)} on {name} has no state machine graph assigned.", this);
            }

            if (characterInfo != null)
            {
                builder.RegisterInstance(characterInfo).AsSelf();
            }

            if (dialog != null)
            {
                builder.RegisterInstance(dialog).AsSelf();
            }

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

            var initialItemSetConfig = itemSetConfigOverride ?? faction?.GetRandomItemSetConfig();
            var initialItemLootSetConfig = faction?.GetRandomItemLootSetConfig();
            if (initialItemSetConfig != null || initialItemLootSetConfig != null)
            {
                if (initialItemSetConfig != null)
                {
                    builder.RegisterInstance(initialItemSetConfig).AsSelf();
                }

                if (initialItemLootSetConfig != null)
                {
                    builder.RegisterInstance(initialItemLootSetConfig).AsSelf();
                }

                builder.RegisterEntryPoint<NpcInitialInventoryLoadoutApplier>(Lifetime.Scoped)
                       .AsSelf();
            }

            var damageReceiverHost = GetComponent<DamageReceiverHost>() ?? gameObject.AddComponent<DamageReceiverHost>();
            builder.RegisterComponent(damageReceiverHost).AsSelf();

            builder.Register<PlayerGravity>(Lifetime.Scoped)
                   .AsSelf()
                   .As<ICharacterVerticalMotionSource>();
            builder.RegisterEntryPoint<CharacterMotor>().AsSelf();
            builder.Register<StatsController>(Lifetime.Singleton).AsSelf();
            builder.Register<StatFillers>(Lifetime.Singleton).AsSelf();
            builder.RegisterInstance(new AdditionalStatsPeriodicDrainPolicy(consumeAdditionalStatsOverTime)).As<IAdditionalStatsPeriodicDrainPolicy>();
            builder.RegisterEntryPoint<StatsPeriodicChanger>().AsSelf();
            builder.RegisterEntryPoint<StaminaPeriodicChanger>().AsSelf();
            builder.RegisterEntryPoint<StaminaMovementChanger>().AsSelf();
            builder.RegisterEntryPoint<EquippedDefenseStatsChanger>().AsSelf();

            // Player and NPC must keep the same character systems; only the control source differs:
            // player input drives these systems for Player, while the state machine drives them for NPC.
            builder.Register<CharacterActionState>(Lifetime.Scoped).AsSelf();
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
            builder.RegisterEntryPoint<NpcCharacterAnimationControlHandler>()
                   .AsSelf()
                   .As<System.IDisposable>();
            builder.Register<NpcHitReactionController>(Lifetime.Scoped)
                   .AsSelf()
                   .As<ICharacterHitReactionController>()
                   .As<IStartable>()
                   .As<ITickable>()
                   .As<System.IDisposable>();
            builder.Register<CharacterDamageReceiver>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<EquippedItemVisualController>().AsSelf();
            builder.Register<NpcWeaponInHandController>(Lifetime.Scoped)
                   .AsSelf()
                   .As<IEquippedWeaponVisual>()
                   .As<IStartable>()
                   .As<ITickable>()
                   .As<System.IDisposable>();

            RegisterCharacterInventory(builder);
            builder.Register<CharacterWorldItemDropper>(Lifetime.Scoped).AsSelf();
            builder.Register<NpcInventoryPlanner>(Lifetime.Scoped).AsSelf();
            builder.Register<NpcItemPickupService>(Lifetime.Scoped).AsSelf();
            builder.Register<NpcTargetLockController>(Lifetime.Scoped).AsSelf();
            builder.Register<NpcCombatService>(Lifetime.Scoped)
                   .AsSelf()
                   .As<IStartable>()
                   .As<ITickable>()
                   .As<System.IDisposable>();
            builder.Register<NpcDialogueController>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<NpcDialogueInteractableLogic>().AsSelf();
            builder.RegisterEntryPoint<NpcForcedDialogueInteractableLogic>().AsSelf();
            builder.Register<EquippedWeaponDropService>(Lifetime.Scoped).AsSelf();
            RegisterMoneyStorage(builder);
            builder.Register<QuestController>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<Saves.NpcSaveCoordinator>()
                   .AsSelf()
                   .As<System.IDisposable>();

        }

        protected virtual void RegisterCharacterInventory(IContainerBuilder builder)
        {
            builder.RegisterEntryPoint<PlayerInventory>()
                   .As<IInventory>()
                   .As<IEquipmentInventory>()
                   .As<ICharacterInventoryCapacity>()
                   .As<IInventoryOverflow>()
                   .AsSelf();
        }

        protected virtual void RegisterMoneyStorage(IContainerBuilder builder)
        {
            builder.Register(_ => new MoneyStorage(0), Lifetime.Scoped).AsSelf();
        }

        private bool HasDialogueInteractionZone()
        {
            var zoneTransform = transform.Find(DialogueZoneName);
            return zoneTransform != null && zoneTransform.GetComponent<SphereCollider>() != null;
        }

        private NpcItemVisionSensor GetItemVisionSensor()
        {
            return GetComponent<NpcItemVisionSensor>();
        }

        private CharacterVisionSensor GetCharacterVisionSensor()
        {
            return GetComponent<CharacterVisionSensor>();
        }
    }
}
