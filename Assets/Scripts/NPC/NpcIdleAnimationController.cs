using Inventory;
using Inventory.Inventories;
using Dialogue;
using UnityEngine;

namespace NPC
{
    public sealed class NpcIdleAnimationController
    {
        private static readonly int ActionId = Animator.StringToHash("Idle Action");
        private static readonly int ActionStart = Animator.StringToHash("Idle Action Start");
        private static readonly int ActionEnd = Animator.StringToHash("Idle Action End");
        private static readonly int IsFemale = Animator.StringToHash("Idle Is Female");
        private readonly Animator animator;
        private readonly IEquipmentInventory equipment;
        private readonly CharacterGender gender;
        private float remaining;
        private bool requested;
        private bool active;
        public bool Available { get; private set; }
        public bool Requested => requested;
        public bool Active => active;
        public DialogueAnimation RequestedAnimation { get; private set; }
        private DialogueAnimation activeAnimation;
        public bool CanPickNose => (equipment?.HelmSlot?.ItemConfig?.AllowsNosePicking ?? true)
                                   && (equipment?.FaceSlot?.ItemConfig?.AllowsNosePicking ?? true);
        public NpcIdleAnimationController(Animator animator, IEquipmentInventory equipment, CharacterGender gender = CharacterGender.Male)
        {
            this.animator = animator;
            this.equipment = equipment;
            this.gender = gender;
        }
        public void SetAvailable(bool value)
        {
            Available = value;
            if (!value) Cancel();
        }
        public void SetRequested(bool value) => SetRequested(value, DialogueAnimation.PickNose);
        public void SetRequested(bool value, DialogueAnimation animation)
        {
            if (!value) { requested = false; return; }
            if (active || !Available || !CanPlay(animation)) return;
            RequestedAnimation = animation;
            requested = true;
        }
        public bool CanPlay(DialogueAnimation animation) =>
            NpcNosePickingEquipmentPolicy.CanPlay(animation, CanPickNose) &&
            NpcIdleAnimationGenderSupport.Supports(animation, gender);
        public void Enter(float duration)
        {
            if (!requested || !Available || !CanPlay(RequestedAnimation)) { Cancel(); return; }
            if (!AnimatorReady()) return;
            remaining = Mathf.Max(0f, duration);
            active = true;
            activeAnimation = RequestedAnimation;
            if (animator != null)
            {
                animator.ResetTrigger(ActionEnd);
                animator.SetInteger(ActionId, (int)activeAnimation);
                animator.SetBool(IsFemale, gender == CharacterGender.Female);
                animator.SetTrigger(ActionStart);
            }
        }
        private bool AnimatorReady()
        {
            if (animator == null || !animator.isActiveAndEnabled) return animator == null;
            int layer = animator.GetLayerIndex("Idle Animations");
            return layer < 0 || (!animator.IsInTransition(layer) &&
                                 animator.GetCurrentAnimatorStateInfo(layer).IsName("Empty Idle"));
        }
        public void Tick(float deltaTime)
        {
            if (!active) return;
            remaining -= deltaTime;
            if (!requested || !CanPlay(activeAnimation) || remaining <= 0f) Cancel();
        }
        public void Cancel()
        {
            requested = false;
            if (!active) return;
            active = false;
            if (animator != null)
            {
                animator.ResetTrigger(ActionStart);
                animator.SetTrigger(ActionEnd);
            }
        }
    }
}
