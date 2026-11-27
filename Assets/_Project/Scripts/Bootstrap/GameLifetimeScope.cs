using DesktopGame;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWFrame.Services.ResourceService;
using WWFrame.Services.SoundService;

public sealed class GameLifetimeScope : LifetimeScope
{
    [SerializeField] private SoundCatalog _soundCatalog;
    [SerializeField] private SceneTransitionOverlay _transitionOverlayPrefab;

    protected override void Configure(IContainerBuilder builder)
    {
        builder.Register<IResourceService, AddressablesResourceService>(Lifetime.Singleton);
        builder.Register<ISceneNavigator, SceneNavigator>(Lifetime.Singleton);
        builder.Register<GameSaveManager>(Lifetime.Singleton);
        builder.Register<BrowserHistoryStore>(Lifetime.Singleton);
        builder.Register<ComputerFileSystemStore>(Lifetime.Singleton);
        builder.RegisterBuildCallback(container =>
        {
            container.Resolve<BrowserHistoryStore>();
            container.Resolve<ComputerFileSystemStore>();
        });

        if (_transitionOverlayPrefab != null)
        {
            var overlay = Instantiate(_transitionOverlayPrefab, transform);
            overlay.name = "SceneTransitionOverlay";
            builder.RegisterInstance<ISceneTransitionService>(overlay);
        }

        if (_soundCatalog != null)
        {
            builder.RegisterInstance(_soundCatalog);
            builder.Register<SoundService>(Lifetime.Singleton);
        }
    }
}
