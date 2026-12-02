using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWAudio;
using WWChat;
using WWCraft;
using WWDialogue;
using WWEvent;
using WWFrame.Managers.UIManager;
using WWItem;
using WWWeb;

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
        [SerializeField] private bool _craftItemPetTest;
        [SerializeField] private ItemCatalog _itemCatalog;
        [SerializeField] private WebSiteCatalog _webSiteCatalog;
        [SerializeField] private DesktopCursorCatalog _cursorCatalog;
        [SerializeField] private EventCatalog _fallbackEventCatalog;
        [SerializeField] private AudioDatabase _fallbackAudioDatabase;
        [SerializeField] private DesktopThemeConfig _fallbackDesktopTheme;
        [SerializeField] private DesktopMediaCatalog _fallbackMediaCatalog;

        protected override void Configure(IContainerBuilder builder)
        {
            if (Parent == null || Parent.Container == null || !Parent.Container.TryResolve(typeof(IEventBus), out _))
            {
                var mpOptions = builder.RegisterWWEvent(_fallbackEventCatalog);
                GameLifetimeScope.RegisterDomainEventBrokers(builder, mpOptions);
            }

            builder.RegisterUIManager(_uiSettings);
            builder.Register<DesktopSession>(Lifetime.Scoped);
            if (_craftItemPetTest)
                CraftItemPetTestSetup.Register(builder, _itemCatalog);
            builder.Register<DesktopNetworkService>(Lifetime.Scoped);
            builder.Register<DesktopBrowserService>(Lifetime.Scoped);
            builder.Register<AnonymousThreadSession>(Lifetime.Scoped);
            builder.Register<DesktopMediaWindowService>(Lifetime.Scoped);
            if (_webSiteCatalog != null)
                builder.RegisterInstance(_webSiteCatalog);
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

            if (_itemCatalog != null)
                builder.RegisterInstance(_itemCatalog);

            var craftService = _craftDatabase != null ? new CraftService(_craftDatabase) : null;
            if (_craftDatabase != null)
                builder.RegisterInstance(_craftDatabase);
            if (craftService != null)
                builder.RegisterInstance(craftService);

            builder.Register(container =>
            {
                container.TryResolve(typeof(IEventBus), out var busObj);
                return new DesktopPackService(
                    container.Resolve<ComputerFileSystemStore>(),
                    _itemCatalog,
                    _craftDatabase,
                    craftService,
                    busObj as IEventBus);
            }, Lifetime.Scoped);

            builder.Register(container =>
            {
                container.TryResolve(typeof(DesktopThemeConfig), out var themeObj);
                container.TryResolve(typeof(IAudioService), out var audioObj);
                container.TryResolve(typeof(DesktopMediaCatalog), out var mediaObj);
                return new DesktopOsOverlayHost(
                    container.Resolve<ComputerFileSystemStore>(),
                    container.Resolve<IUIManager>(),
                    container.Resolve<DesktopPackService>(),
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

            builder.Register(container => new DesktopGameBlackboard(
                    container.Resolve<StateBlackboard>(),
                    container.Resolve<IEventBus>(),
                    container.Resolve<PetStateStore>(),
                    container.Resolve<DesktopPetGrowth>(),
                    container.Resolve<StoryProgressService>(),
                    container.Resolve<DesktopAppStore>(),
                    _petStage), Lifetime.Scoped)
                .As<IDialogueConditions>()
                .As<IChatExternalContext>()
                .As<IWebExternalContext>()
                .AsSelf();

            if (_vivianDialogueDatabase != null)
            {
                builder.Register(container =>
                    new DialogueService(_vivianDialogueDatabase, container.Resolve<IDialogueConditions>()),
                    Lifetime.Scoped);
            }

            var resolvedVivian = _vivianCharacter != null
                ? _vivianCharacter
                : (_vivianDialogueDatabase != null && _vivianDialogueDatabase.Characters.Count > 0
                    ? _vivianDialogueDatabase.Characters[0]
                    : null);

            if (resolvedVivian != null)
            {
                builder.RegisterInstance(resolvedVivian);
                if (_petStage != null)
                {
                    builder.Register(container =>
                    {
                        container.TryResolve(typeof(IAudioService), out var audioObj);
                        return new VivianDialogueActor(_petStage, resolvedVivian, audioObj as IAudioService);
                    }, Lifetime.Scoped).As<IDialogueActor>().AsSelf();
                }
            }

            if (_vivianChatDatabase != null)
            {
                builder.Register(container =>
                    new ChatService(_vivianChatDatabase, container.Resolve<IChatExternalContext>())
                    {
                        AutoDeliverCheckInterval = 1f,
                        AllowStampAnytime = true
                    }, Lifetime.Scoped);
                builder.RegisterEntryPoint<ChatServiceRuntimeDriver>();
            }

            builder.RegisterEntryPoint<DesktopEventBridge>();
            builder.RegisterEntryPoint<DesktopStartup>();
        }
    }

    public sealed class ChatServiceRuntimeDriver : IStartable, ITickable, IDisposable
    {
        private readonly ChatService _chatService;
        private readonly ChatSaveStore _chatSave;
        private readonly DesktopNetworkService _network;
        private readonly DesktopSession _session;

        public ChatServiceRuntimeDriver(ChatService chatService, ChatSaveStore chatSave,
            DesktopNetworkService network, DesktopSession session)
        {
            _chatService = chatService;
            _chatSave = chatSave;
            _network = network;
            _session = session;
        }

        public void Start()
        {
            _chatSave.Attach(_chatService);
            _network.Changed += OnNetworkChanged;
            OnNetworkChanged();
            _network.InitializeAsync().Forget();
        }

        public void Tick()
        {
            if (_session.IsRestoringSave)
                return;

            var delta = Time.unscaledDeltaTime;
            if (_network.IsConnected)
                _chatService.Tick(delta);
            _chatSave.Tick(delta);
        }

        private void OnNetworkChanged()
        {
            if (_network.IsConnected)
                _chatService.CheckAutoDeliverThreads();
        }

        public void Dispose()
        {
            _network.Changed -= OnNetworkChanged;
            _chatSave.Detach(_chatService);
        }
    }

    public sealed class DesktopStartup : IStartable
    {
        private readonly IUIManager _ui;

        public DesktopStartup(IUIManager ui) => _ui = ui;

        public void Start() => _ui.Page<DesktopPresenter>();
    }
}
