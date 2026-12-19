using System;
using GameModes;
using MessagePipe;
using Messages;
using Saves;
using VContainer.Unity;

namespace Dialogue
{
    /// <summary>
    /// Completes the active dialogue through the existing game-mode and interaction lifecycle.
    /// </summary>
    public sealed class DialogueExitController : IStartable, ITickable, IDisposable
    {
        private readonly DialogueContext dialogueContext;
        private readonly DialogueSaveCoordinator dialogueSaveCoordinator;
        private readonly IPublisher<ChangeGameModeRequest> changeGameModeRequestPublisher;
        private readonly ISubscriber<DialogueExitRequestedMessage> dialogueExitRequestedSubscriber;
        private IDisposable dialogueExitSubscription;
        private bool exitPending;

        public DialogueExitController(
            DialogueContext dialogueContext,
            DialogueSaveCoordinator dialogueSaveCoordinator,
            IPublisher<ChangeGameModeRequest> changeGameModeRequestPublisher,
            ISubscriber<DialogueExitRequestedMessage> dialogueExitRequestedSubscriber)
        {
            this.dialogueContext = dialogueContext;
            this.dialogueSaveCoordinator = dialogueSaveCoordinator;
            this.changeGameModeRequestPublisher = changeGameModeRequestPublisher;
            this.dialogueExitRequestedSubscriber = dialogueExitRequestedSubscriber;
        }

        public void Start()
        {
            dialogueExitSubscription = dialogueExitRequestedSubscriber.Subscribe(OnDialogueExitRequested);
            dialogueContext.Closed += OnDialogueClosed;
        }

        public void Dispose()
        {
            dialogueExitSubscription?.Dispose();
            dialogueExitSubscription = null;
            dialogueContext.Closed -= OnDialogueClosed;
            exitPending = false;
        }

        private void OnDialogueClosed() => exitPending = false;

        private void OnDialogueExitRequested(DialogueExitRequestedMessage message)
        {
            if (!dialogueContext.TryForceExit(message.ContinueForcedDialogueAfterExit))
            {
                return;
            }

            exitPending = true;
            Tick();
        }

        public void Tick()
        {
            if (!exitPending) return;
            if (dialogueContext.CurrentTarget == null) { exitPending = false; return; }
            if (!dialogueContext.CanCompleteExit()) return;
            exitPending = false;
            dialogueSaveCoordinator.SaveBeforeExit();
            changeGameModeRequestPublisher.Publish(new ChangeGameModeRequest(GameMode.Game));
        }
    }
}
