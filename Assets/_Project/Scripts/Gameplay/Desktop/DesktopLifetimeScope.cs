using UnityEngine;
using VContainer;
using VContainer.Unity;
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

        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterUIManager(_uiSettings);
            builder.Register<DesktopSession>(Lifetime.Singleton);

            if (_petStage != null)
                builder.RegisterComponent(_petStage);
            if (_stagePreview != null)
                builder.RegisterComponent(_stagePreview);

            if (_vivianDialogueDatabase != null)
                builder.RegisterInstance(new DialogueService(_vivianDialogueDatabase));
            if (_vivianCharacter != null)
                builder.RegisterInstance(_vivianCharacter);

            builder.RegisterEntryPoint<DesktopStartup>();
        }
    }

    public sealed class DesktopStartup : IStartable
    {
        private readonly IUIManager _ui;

        public DesktopStartup(IUIManager ui) => _ui = ui;

        public void Start() => _ui.Page<DesktopPresenter>();
    }
}
