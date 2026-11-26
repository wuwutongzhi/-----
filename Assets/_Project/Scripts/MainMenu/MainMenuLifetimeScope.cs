using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class MainMenuLifetimeScope : LifetimeScope
    {
        [SerializeField] private UIManagerSettings _uiSettings;

        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterUIManager(_uiSettings);
            builder.RegisterEntryPoint<MainMenuStartup>();
        }
    }

    public sealed class MainMenuStartup : IStartable
    {
        private readonly IUIManager _ui;

        public MainMenuStartup(IUIManager ui) => _ui = ui;

        public void Start() => _ui.Page<MainMenuPresenter>();
    }
}
