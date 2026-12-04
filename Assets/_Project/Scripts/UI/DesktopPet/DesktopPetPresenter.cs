using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/DesktopPet")]
    public sealed class DesktopPetPresenter : UIOverlayPresenter<DesktopPetView>
    {
        public override UIOverlayArea Area => UIOverlayArea.Floating;

        [Inject] private PetWorldStage _petStage;
        [Inject] private DesktopSession _session;
        [Inject] private PetStateStore _petState;
        [Inject] private DesktopPetGrowth _growth;
        [Inject] private PetRadialMenuController _menu;
        [Inject] private PetDialogueController _dialogue;
        [Inject] private PetGiftAndFeedHandler _feedFeedback;

        private PetPointerInteraction _pointer;

        protected override void OnBeforeShow()
        {
            View.ResetOverlays();
            View.SetSuppressed(_session != null && _session.IsStageFullscreen);
            _petStage.SetForm(_growth.ActiveForm);
            View.SetPresentation(_growth.ActiveForm?.UiStyle ?? PetFormUiStyle.Compact);
            _petStage.Summon();
            View.SetTexture(_petStage.OutputTexture);

            if (_session != null)
                _session.StageFullscreenChanged += OnStageFullscreenChanged;
            if (_petState != null)
            {
                _petState.PetGrowthChanged += OnGrowthChanged;
                _petStage.SetOutfit(_petState.ActiveOutfitId);
            }

            _dialogue.Bind(View);
            _pointer = new PetPointerInteraction(View, _petStage, _growth, _dialogue, _menu.OpenContextMenu);
            _pointer.Bind();
            _menu.Bind(View, _dialogue, Hide, () => _pointer.MenuPoint);
        }

        protected override void OnBeforeHide()
        {
            if (_session != null)
                _session.StageFullscreenChanged -= OnStageFullscreenChanged;
            if (_petState != null)
                _petState.PetGrowthChanged -= OnGrowthChanged;

            _pointer?.Unbind();
            _pointer = null;
            _menu.Unbind();
            _dialogue.Unbind();
        }

        protected override void OnAfterHide()
        {
            if (View != null)
                View.SetSuppressed(false);
            _dialogue.Cancel();
            if (_petStage != null)
                _petStage.Dismiss();
        }

        public void Greet()
        {
            if (_growth.ActiveForm?.AllowRotation == true && _petStage.Character != null)
                _petStage.Character.FaceFront();
            if (_growth.KnowsAction("ui_mainpage"))
                _petStage.Character?.PlayBodyById(VivianCharacterController.UiMainPageId);
            _dialogue.Greet();
        }

        public void ReceiveArchiveGift(PetFeedResult result) => _feedFeedback.ReceiveArchiveGift(result, _menu, _dialogue);

        public void ReactToRejectedFile(string speechLine) => _feedFeedback.ReactToRejectedFile(speechLine, _dialogue);

        public void OpenRadialEditor() => _menu.OpenRadialEditor();

        private void OnGrowthChanged()
        {
            _petStage.SetForm(_growth.ActiveForm);
            _pointer?.RefreshDragCapabilities();
            View.CloseAllMenus();
            View.SetPresentation(_growth.ActiveForm?.UiStyle ?? PetFormUiStyle.Compact);
            _dialogue.OnGrowthChanged();
            _menu.RefreshForGrowth();
            _dialogue.RepositionBubble();
        }

        private void OnStageFullscreenChanged(bool fullscreen)
        {
            if (View != null)
                View.SetSuppressed(fullscreen);
        }
    }
}
