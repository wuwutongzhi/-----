using MessagePipe;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWAudio;
using WWEvent;
using WWFrame.Services.ResourceService;

namespace DesktopGame
{
    public sealed class GameLifetimeScope : LifetimeScope
    {
        [SerializeField] private AudioDatabase _audioDatabase;
        [SerializeField] private DesktopThemeConfig _desktopTheme;
        [SerializeField] private DesktopMediaCatalog _mediaCatalog;
        [SerializeField] private DesktopPetGrowthCatalog _petGrowthCatalog;
        [SerializeField] private EventCatalog _eventCatalog;
        [SerializeField] private SceneTransitionOverlay _transitionOverlayPrefab;

        private DesktopThemeConfig _fallbackTheme;
        private DesktopMediaCatalog _fallbackMedia;

        internal static void RegisterDomainEventBrokers(IContainerBuilder builder, MessagePipeOptions options)
        {
            builder.RegisterMessageBroker<PetArchiveFedEvent>(options);
            builder.RegisterMessageBroker<PetFormChangedEvent>(options);
            builder.RegisterMessageBroker<PetRejectedFileEvent>(options);
            builder.RegisterMessageBroker<CraftArchivePackedEvent>(options);
            builder.RegisterMessageBroker<StoryMilestoneCompletedEvent>(options);
            builder.RegisterMessageBroker<StoryDayAdvancedEvent>(options);
            builder.RegisterMessageBroker<DesktopAppUnlockedEvent>(options);
        }

        protected override void Configure(IContainerBuilder builder)
        {
            var mpOptions = builder.RegisterWWEvent(_eventCatalog);
            RegisterDomainEventBrokers(builder, mpOptions);

            builder.Register<IResourceService, AddressablesResourceService>(Lifetime.Singleton);
            builder.Register<ISceneNavigator, SceneNavigator>(Lifetime.Singleton);
            builder.Register<GameSaveManager>(Lifetime.Singleton);
            builder.Register<PetStateStore>(Lifetime.Singleton);
            builder.Register<BrowserHistoryStore>(Lifetime.Singleton);
            builder.Register<BrowserResourceStore>(Lifetime.Singleton);
            builder.Register<XSiteLikeStore>(Lifetime.Singleton);
            builder.Register<XSiteFollowStore>(Lifetime.Singleton);
            builder.Register<ComputerFileSystemStore>(Lifetime.Singleton);
            builder.Register<ChatSaveStore>(Lifetime.Singleton);
            builder.Register<DesktopAppStore>(Lifetime.Singleton);
            builder.Register<StoryProgressService>(Lifetime.Singleton);

            var growthCatalog = _petGrowthCatalog != null
                ? _petGrowthCatalog
                : Resources.Load<DesktopPetGrowthCatalog>(DesktopPetGrowthCatalog.ResourceName);
            if (growthCatalog != null)
                builder.RegisterInstance(growthCatalog);
            builder.Register(container => new DesktopPetGrowth(
                container.Resolve<PetStateStore>(),
                container.Resolve<ComputerFileSystemStore>(),
                growthCatalog,
                container.Resolve<IEventBus>()), Lifetime.Singleton);

            builder.RegisterBuildCallback(container =>
            {
                container.Resolve<PetStateStore>();
                container.Resolve<BrowserHistoryStore>();
                container.Resolve<BrowserResourceStore>();
                container.Resolve<XSiteLikeStore>();
                container.Resolve<XSiteFollowStore>();
                container.Resolve<ComputerFileSystemStore>();
                container.Resolve<ChatSaveStore>();
                container.Resolve<DesktopAppStore>();
                container.Resolve<StoryProgressService>();
            });

            if (_transitionOverlayPrefab != null)
            {
                var overlay = Instantiate(_transitionOverlayPrefab, transform);
                overlay.name = "SceneTransitionOverlay";
                builder.RegisterInstance<ISceneTransitionService>(overlay);
            }

            if (_audioDatabase != null)
                builder.RegisterInstance(_audioDatabase);
            builder.Register<IAudioService>(_ => new AudioService(_audioDatabase), Lifetime.Singleton);

            var theme = _desktopTheme != null
                ? _desktopTheme
                : (_fallbackTheme = ScriptableObject.CreateInstance<DesktopThemeConfig>());
            builder.RegisterInstance(theme);

            var media = _mediaCatalog != null
                ? _mediaCatalog
                : (_fallbackMedia = ScriptableObject.CreateInstance<DesktopMediaCatalog>());
            builder.RegisterInstance(media);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            DestroyFallback(_fallbackTheme);
            _fallbackTheme = null;
            DestroyFallback(_fallbackMedia);
            _fallbackMedia = null;
        }

        private static void DestroyFallback(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
