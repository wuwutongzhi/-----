using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWChat;
using WWDialogue;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class DesktopLifetimeScope : LifetimeScope
    {
        [SerializeField] private UIManagerSettings _uiSettings;
        [SerializeField] private PetWorldStage _petStage;
        [SerializeField] private StagePreviewWorld _stagePreview;
        [SerializeField] private DialogueDatabase _vivianDialogueDatabase;
        [SerializeField] private DialogueCharacter _vivianCharacter;
        [SerializeField] private ChatDatabase _vivianChatDatabase;

        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterUIManager(_uiSettings);
            builder.Register<DesktopSession>(Lifetime.Singleton);
            builder.Register<DesktopOsOverlayHost>(Lifetime.Scoped);

            if (_petStage != null)
                builder.RegisterComponent(_petStage);
            if (_stagePreview != null)
                builder.RegisterComponent(_stagePreview);

            var conditions = new DesktopPetDialogueConditions(_petStage);
            builder.RegisterInstance(conditions).As<IDialogueConditions>().AsSelf();

            if (_vivianDialogueDatabase != null)
                builder.RegisterInstance(new DialogueService(_vivianDialogueDatabase, conditions));

            var resolvedVivian = _vivianCharacter != null
                ? _vivianCharacter
                : (_vivianDialogueDatabase != null && _vivianDialogueDatabase.Characters.Count > 0
                    ? _vivianDialogueDatabase.Characters[0]
                    : null);

            if (resolvedVivian != null)
            {
                builder.RegisterInstance(resolvedVivian);
                if (_petStage != null)
                    builder.Register(_ => new VivianDialogueActor(_petStage, resolvedVivian), Lifetime.Scoped).As<IDialogueActor>().AsSelf();
            }

            if (_vivianChatDatabase != null)
            {
                builder.RegisterInstance(new ChatService(_vivianChatDatabase));
                builder.RegisterEntryPoint<ChatServiceRuntimeDriver>();
            }

            builder.RegisterEntryPoint<DesktopStartup>();
        }
    }

    public sealed class ChatServiceRuntimeDriver : IStartable, ITickable
    {
        private readonly ChatService _chatService;

        public ChatServiceRuntimeDriver(ChatService chatService) => _chatService = chatService;

        public void Start() => _chatService?.CheckAutoDeliverThreads();

        public void Tick() => _chatService?.Tick(Time.unscaledDeltaTime);
    }

    public sealed class DesktopStartup : IStartable
    {
        private readonly IUIManager _ui;

        public DesktopStartup(IUIManager ui) => _ui = ui;

        public void Start() => _ui.Page<DesktopPresenter>();
    }
}
