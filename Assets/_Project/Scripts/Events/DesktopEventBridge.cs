using System;
using Cysharp.Threading.Tasks;
using VContainer;
using VContainer.Unity;
using WWChat;
using WWDialogue;
using WWEvent;

namespace DesktopGame
{
    /// <summary>
    /// Scoped cross-plugin coordinator for Desktop scenes.
    /// Bridges GameSignalEvent dispatches to WWDialogue, WWChat auto-delivery, and StoryProgressService,
    /// and forwards plugin-emitted signals back onto the shared IEventBus.
    /// </summary>
    public sealed class DesktopEventBridge : IStartable, IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IMutableStateBlackboard _blackboard;
        private readonly StoryProgressService _storyProgress;
        private readonly DialogueService _dialogueService;
        private readonly DialogueCharacter _vivianCharacter;
        private readonly ChatService _chatService;
        private readonly PetWorldStage _petStage;
        private readonly IObjectResolver _resolver;

        private IDisposable _signalSubscription;
        private bool _disposed;

        [Inject]
        public DesktopEventBridge(
            IEventBus eventBus,
            IMutableStateBlackboard blackboard,
            StoryProgressService storyProgress = null,
            IObjectResolver resolver = null,
            PetWorldStage petStage = null)
        {
            _eventBus = eventBus;
            _blackboard = blackboard;
            _storyProgress = storyProgress;
            _resolver = resolver;
            _petStage = petStage;

            if (_resolver != null)
            {
                if (_resolver.TryResolve(typeof(DialogueService), out var dlgObj))
                    _dialogueService = dlgObj as DialogueService;
                if (_resolver.TryResolve(typeof(DialogueCharacter), out var charObj))
                    _vivianCharacter = charObj as DialogueCharacter;
                if (_resolver.TryResolve(typeof(ChatService), out var chatObj))
                    _chatService = chatObj as ChatService;
            }
        }

        public void Start()
        {
            if (_eventBus != null)
                _signalSubscription = _eventBus.SubscribeAllSignals(OnSignalReceived);

            if (_dialogueService != null)
                _dialogueService.SignalRaised += OnDialogueSignalRaised;

            if (_chatService != null)
                _chatService.ThreadCompleted += OnChatThreadCompleted;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            _signalSubscription?.Dispose();
            _signalSubscription = null;

            if (_dialogueService != null)
                _dialogueService.SignalRaised -= OnDialogueSignalRaised;

            if (_chatService != null)
                _chatService.ThreadCompleted -= OnChatThreadCompleted;
        }

        private void OnSignalReceived(GameSignalEvent evt)
        {
            if (_disposed || string.IsNullOrWhiteSpace(evt.Key))
                return;

            string key = evt.Key.Trim();
            _blackboard?.MarkEventCompleted(key);

            if (_storyProgress != null &&
                key.StartsWith(DesktopEventKeys.StoryMilestonePrefix, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(evt.Source, nameof(StoryProgressService), StringComparison.Ordinal))
            {
                string milestoneId = key.Substring(DesktopEventKeys.StoryMilestonePrefix.Length);
                if (!string.IsNullOrWhiteSpace(milestoneId))
                    _storyProgress.CompleteMilestoneAsync(milestoneId).Forget();
            }

            if (_dialogueService != null && (_petStage == null || _petStage.IsSummoned))
            {
                bool sameEntryLoop = string.Equals(evt.Source, "WWDialogue", StringComparison.Ordinal) &&
                                     _dialogueService.ActiveEntry != null &&
                                     string.Equals(_dialogueService.ActiveEntry.TriggerEventKey?.Trim(), key, StringComparison.OrdinalIgnoreCase);

                if (!sameEntryLoop)
                    _dialogueService.RequestEvent(key, _vivianCharacter);
            }

            if (_chatService != null && ShouldRefreshChatAutoDeliver(key))
                _chatService.CheckAutoDeliverThreads();
        }

        private void OnDialogueSignalRaised(string signalKey, DialogueLineContext context)
        {
            if (_disposed || string.IsNullOrWhiteSpace(signalKey))
                return;

            _eventBus?.EmitSignal(signalKey, "WWDialogue", context.EntryId);
        }

        private void OnChatThreadCompleted(ChatThread thread)
        {
            if (_disposed || thread == null || string.IsNullOrWhiteSpace(thread.Id))
                return;

            _eventBus?.EmitSignal($"{DesktopEventKeys.ChatThreadCompletedPrefix}{thread.Id.Trim()}", "WWChat", thread.Id);
        }

        private static bool ShouldRefreshChatAutoDeliver(string key) =>
            key.StartsWith(DesktopEventKeys.PetFedPrefix, StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith(DesktopEventKeys.PetEvolvedPrefix, StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith(DesktopEventKeys.CraftPackedPrefix, StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith(DesktopEventKeys.AppUnlockedPrefix, StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("story.", StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("dialogue.", StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("web.", StringComparison.OrdinalIgnoreCase);
    }
}
