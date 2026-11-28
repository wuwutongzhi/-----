using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWAudio;
using WWChat;
using WWCraft;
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
        [SerializeField] private CraftDatabase _craftDatabase;
        [SerializeField] private DesktopCursorCatalog _cursorCatalog;
        [SerializeField] private AudioDatabase _fallbackAudioDatabase;
        [SerializeField] private DesktopThemeConfig _fallbackDesktopTheme;
        [SerializeField] private DesktopMediaCatalog _fallbackMediaCatalog;

        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterUIManager(_uiSettings);
            builder.Register<DesktopSession>(Lifetime.Singleton);
            builder.Register(_ => new DesktopCursorService(_cursorCatalog), Lifetime.Scoped);
            builder.RegisterBuildCallback(container => container.Resolve<DesktopCursorService>());

            if (Parent == null)
            {
                if (_fallbackAudioDatabase != null)
                    builder.RegisterInstance(_fallbackAudioDatabase);
                builder.Register<IAudioService>(_ => new AudioService(_fallbackAudioDatabase), Lifetime.Scoped);
                if (_fallbackDesktopTheme != null)
                    builder.RegisterInstance(_fallbackDesktopTheme);
                if (_fallbackMediaCatalog != null)
                    builder.RegisterInstance(_fallbackMediaCatalog);
            }
            else
            {
                if (_fallbackDesktopTheme != null && (Parent.Container == null || !Parent.Container.TryResolve(typeof(DesktopThemeConfig), out _)))
                    builder.RegisterInstance(_fallbackDesktopTheme);
                if (_fallbackMediaCatalog != null && (Parent.Container == null || !Parent.Container.TryResolve(typeof(DesktopMediaCatalog), out _)))
                    builder.RegisterInstance(_fallbackMediaCatalog);
            }

            var craftService = _craftDatabase != null ? new CraftService(_craftDatabase) : null;
            if (_craftDatabase != null)
                builder.RegisterInstance(_craftDatabase);
            if (craftService != null)
                builder.RegisterInstance(craftService);

            builder.Register(container =>
            {
                container.TryResolve(typeof(DesktopThemeConfig), out var themeObj);
                container.TryResolve(typeof(IAudioService), out var audioObj);
                container.TryResolve(typeof(DesktopMediaCatalog), out var mediaObj);
                return new DesktopOsOverlayHost(
                    container.Resolve<ComputerFileSystemStore>(),
                    _craftDatabase,
                    craftService,
                    themeObj as DesktopThemeConfig,
                    audioObj as IAudioService,
                    mediaObj as DesktopMediaCatalog);
            }, Lifetime.Scoped);

            if (_cursorCatalog != null)
                builder.RegisterInstance(_cursorCatalog);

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
                builder.RegisterInstance(new ChatService(_vivianChatDatabase) { AutoDeliverCheckInterval = 1f });
                builder.RegisterEntryPoint<ChatServiceRuntimeDriver>();
            }

            builder.RegisterEntryPoint<DesktopStartup>();
        }
    }

    public sealed class ChatServiceRuntimeDriver : IStartable, ITickable, IDisposable
    {
        private readonly ChatService _chatService;
        private readonly ChatSaveStore _chatSave;

        public ChatServiceRuntimeDriver(ChatService chatService, ChatSaveStore chatSave)
        {
            _chatService = chatService;
            _chatSave = chatSave;
        }

        public void Start()
        {
            _chatSave.Attach(_chatService);
            _chatService.CheckAutoDeliverThreads();
        }

        public void Tick()
        {
            var delta = Time.unscaledDeltaTime;
            _chatService.Tick(delta);
            _chatSave.Tick(delta);
        }

        public void Dispose() => _chatSave.Detach(_chatService);
    }

    public sealed class DesktopStartup : IStartable
    {
        private readonly IUIManager _ui;

        public DesktopStartup(IUIManager ui) => _ui = ui;

        public void Start() => _ui.Page<DesktopPresenter>();
    }
}
