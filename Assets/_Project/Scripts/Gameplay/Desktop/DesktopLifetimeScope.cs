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
        [SerializeField] private ItemCatalog _itemCatalog;
        [SerializeField] private WebSiteCatalog _webSiteCatalog;
        [SerializeField] private DesktopCursorCatalog _cursorCatalog;
        [SerializeField] private EventCatalog _fallbackEventCatalog;
        [SerializeField] private AudioDatabase _fallbackAudioDatabase;
        [SerializeField] private DesktopThemeConfig _fallbackDesktopTheme;
        [SerializeField] private DesktopMediaCatalog _fallbackMediaCatalog;

        private DesktopThemeConfig _runtimeFallbackTheme;
        private DesktopMediaCatalog _runtimeFallbackMedia;

        private bool HasParentService<T>() =>
            Parent != null && Parent.Container != null && Parent.Container.TryResolve(typeof(T), out _);

        protected override void Configure(IContainerBuilder builder)
        {
            if (!HasParentService<IEventBus>())
            {
                var mpOptions = builder.RegisterWWEvent(_fallbackEventCatalog);
                GameLifetimeScope.RegisterDomainEventBrokers(builder, mpOptions);
            }

            builder.RegisterUIManager(_uiSettings);
            builder.Register<DesktopSession>(Lifetime.Scoped);
            builder.Register<DesktopNetworkService>(Lifetime.Scoped);
            builder.Register<DesktopBrowserService>(Lifetime.Scoped);
            builder.Register<AnonymousThreadSession>(Lifetime.Scoped);
            builder.Register<DesktopMediaWindowService>(Lifetime.Scoped);
            if (_webSiteCatalog != null)
                builder.RegisterInstance(_webSiteCatalog);
            builder.Register(_ => new DesktopCursorService(_cursorCatalog), Lifetime.Scoped);
            builder.RegisterBuildCallback(container => container.Resolve<DesktopCursorService>());

            if (!HasParentService<IAudioService>())
            {
                if (_fallbackAudioDatabase != null)
                    builder.RegisterInstance(_fallbackAudioDatabase);
                builder.Register<IAudioService>(_ => new AudioService(_fallbackAudioDatabase), Lifetime.Scoped);
            }

            if (!HasParentService<DesktopThemeConfig>())
            {
                var theme = _fallbackDesktopTheme != null
                    ? _fallbackDesktopTheme
                    : (_runtimeFallbackTheme = ScriptableObject.CreateInstance<DesktopThemeConfig>());
                builder.RegisterInstance(theme);
            }

            if (!HasParentService<DesktopMediaCatalog>())
            {
                var media = _fallbackMediaCatalog != null
                    ? _fallbackMediaCatalog
                    : (_runtimeFallbackMedia = ScriptableObject.CreateInstance<DesktopMediaCatalog>());
                builder.RegisterInstance(media);
            }

            if (_itemCatalog != null)
                builder.RegisterInstance(_itemCatalog);

            var craftService = _craftDatabase != null ? new CraftService(_craftDatabase) : null;
            if (_craftDatabase != null)
                builder.RegisterInstance(_craftDatabase);
            if (craftService != null)
                builder.RegisterInstance(craftService);

            builder.Register(container => new DesktopPackService(
                container.Resolve<ComputerFileSystemStore>(),
                _itemCatalog,
                _craftDatabase,
                craftService,
                container.Resolve<IEventBus>()), Lifetime.Scoped);

            builder.Register(container => new DesktopOsOverlayHost(
                container.Resolve<ComputerFileSystemStore>(),
                container.Resolve<IUIManager>(),
                container.Resolve<DesktopPackService>(),
                container.Resolve<DesktopThemeConfig>(),
                container.Resolve<IAudioService>(),
                container.Resolve<DesktopMediaCatalog>()), Lifetime.Scoped);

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
                        new VivianDialogueActor(_petStage, resolvedVivian, container.Resolve<IAudioService>()),
                        Lifetime.Scoped).As<IDialogueActor>().AsSelf();
                }
            }

            builder.Register(container => new PetDialogueController(
                container.Resolve<PetWorldStage>(),
                container.Resolve<DesktopPetGrowth>(),
                container.Resolve<PetStateStore>(),
                _vivianDialogueDatabase != null ? container.Resolve<DialogueService>() : null,
                resolvedVivian,
                resolvedVivian != null && _petStage != null ? container.Resolve<VivianDialogueActor>() : null),
                Lifetime.Transient);
            builder.Register<PetRadialMenuController>(Lifetime.Transient);
            builder.Register<PetGiftAndFeedHandler>(Lifetime.Transient);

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

            builder.Register<DesktopSaveMenuController>(Lifetime.Scoped);
            builder.Register<DesktopAppLauncher>(Lifetime.Scoped);
            builder.Register<DesktopInteractionController>(Lifetime.Scoped);
            builder.Register(container => new DesktopPetAndChatCoordinator(
                container.Resolve<DesktopAppLauncher>(),
                container.Resolve<DesktopOsOverlayHost>(),
                container.Resolve<ComputerFileSystemStore>(),
                _petStage,
                container.Resolve<DesktopPetGrowth>(),
                _vivianChatDatabase != null ? container.Resolve<ChatService>() : null), Lifetime.Scoped);

            builder.RegisterEntryPoint(container =>
            {
                DialogueService dlg = _vivianDialogueDatabase != null ? container.Resolve<DialogueService>() : null;
                ChatService chat = _vivianChatDatabase != null ? container.Resolve<ChatService>() : null;
                return new DesktopEventBridge(
                    container.Resolve<IEventBus>(),
                    container.Resolve<IMutableStateBlackboard>(),
                    container.Resolve<StoryProgressService>(),
                    dlg,
                    resolvedVivian,
                    chat,
                    _petStage);
            }, Lifetime.Scoped);
            builder.RegisterEntryPoint<DesktopStartup>();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            DestroyFallback(_runtimeFallbackTheme);
            _runtimeFallbackTheme = null;
            DestroyFallback(_runtimeFallbackMedia);
            _runtimeFallbackMedia = null;
        }

        private static void DestroyFallback(UnityEngine.Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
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
