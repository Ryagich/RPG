using System;
using System.Collections.Generic;
using Container;
using Dialogue;
using Dialogs.Graph.Model;
using VContainer.Unity;

namespace NPC
{
    public sealed class NpcDialogueAnimationCoordinator : IStartable, ITickable, IDisposable
    {
        private readonly DialogueContext context;
        private readonly Interactable.Interactable owner;
        private readonly NpcDialogueController dialogue;
        private readonly NpcLifetimeScope scope;
        private readonly Queue<DialogueAnimation> pending = new();
        private bool isCurrentTarget;
        private bool waitForExitAnimation;

        public NpcDialogueAnimationCoordinator(DialogueContext context, Interactable.Interactable owner,
            NpcDialogueController dialogue, NpcLifetimeScope scope)
        {
            this.context = context;
            this.owner = owner;
            this.dialogue = dialogue;
            this.scope = scope;
        }

        public void Start()
        {
            context.Opened += OnOpened;
            context.Closed += OnClosed;
            context.PhraseEntered += OnPhrase;
            context.AnswerSelected += OnAnswer;
            context.ExitReady += IsExitReady;
        }

        public void Dispose()
        {
            context.Opened -= OnOpened;
            context.Closed -= OnClosed;
            context.PhraseEntered -= OnPhrase;
            context.AnswerSelected -= OnAnswer;
            context.ExitReady -= IsExitReady;
            pending.Clear();
        }

        private void OnOpened()
        {
            pending.Clear();
            isCurrentTarget = context.CurrentTarget == owner;
            waitForExitAnimation = false;
        }

        private void OnClosed()
        {
            pending.Clear();
            isCurrentTarget = false;
            waitForExitAnimation = false;
        }

        private void OnPhrase(DialogPhrase phrase)
        {
            if (isCurrentTarget && phrase != null && phrase.HasAnimation)
                pending.Enqueue(phrase.Animation);
        }

        private void OnAnswer(DialogueAnswerOption answer)
        {
            if (isCurrentTarget && answer.HasAnimation)
            {
                pending.Enqueue(answer.Animation);
                if (answer.ForceExitAfterAnswer) waitForExitAnimation = true;
            }
        }

        private bool IsExitReady()
        {
            var controller = scope.IdleAnimationController;
            return !isCurrentTarget || !waitForExitAnimation || controller == null ||
                   (pending.Count == 0 && !controller.Requested && !controller.Active);
        }

        public void Tick()
        {
            var controller = scope.IdleAnimationController;
            if (!isCurrentTarget || !dialogue.IsInDialogueState || dialogue.IsPositioning || pending.Count == 0 ||
                controller == null || !controller.Available || controller.Requested || controller.Active)
                return;

            var animation = pending.Dequeue();
            controller.SetRequested(true, animation);
        }
    }
}
