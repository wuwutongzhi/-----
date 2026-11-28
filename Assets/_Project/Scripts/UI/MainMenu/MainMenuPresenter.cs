using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/MainMenu")]
    public sealed class MainMenuPresenter : UIPagePresenter<MainMenuView>
    {
        [Inject] private ISceneNavigator _scenes;
        [Inject] private GameSaveManager _saveManager;
        [Inject] private IObjectResolver _resolver;

        private IAudioService _audio;

        protected override void OnBeforeShow()
        {
            if (_audio == null && _resolver != null && _resolver.TryResolve(typeof(IAudioService), out var audioObj))
                _audio = audioObj as IAudioService;

            View.SetButtonsInteractable(true);
            View.CloseAllModals();

            if (View.NewGame != null) View.NewGame.onClick.AddListener(StartNewGame);
            if (View.LoadToggle != null) View.LoadToggle.onClick.AddListener(OpenLoadPanel);
            if (View.OptionsToggle != null) View.OptionsToggle.onClick.AddListener(OpenOptionsPanel);
            if (View.ModalBackdrop != null) View.ModalBackdrop.onClick.AddListener(View.CloseAllModals);
            if (View.OptionsClose != null) View.OptionsClose.onClick.AddListener(View.CloseAllModals);
            if (View.LoadClose != null) View.LoadClose.onClick.AddListener(View.CloseAllModals);
            if (View.AutoSaveButton != null) View.AutoSaveButton.onClick.AddListener(SelectAutoSave);
            if (View.ManualSaveButton != null) View.ManualSaveButton.onClick.AddListener(SelectManualSave);

            InitializeMenuStateAsync().Forget();
        }

        protected override void OnAfterHide()
        {
            if (View == null)
                return;

            if (View.NewGame != null) View.NewGame.onClick.RemoveListener(StartNewGame);
            if (View.LoadToggle != null) View.LoadToggle.onClick.RemoveListener(OpenLoadPanel);
            if (View.OptionsToggle != null) View.OptionsToggle.onClick.RemoveListener(OpenOptionsPanel);
            if (View.ModalBackdrop != null) View.ModalBackdrop.onClick.RemoveListener(View.CloseAllModals);
            if (View.OptionsClose != null) View.OptionsClose.onClick.RemoveListener(View.CloseAllModals);
            if (View.LoadClose != null) View.LoadClose.onClick.RemoveListener(View.CloseAllModals);
            if (View.AutoSaveButton != null) View.AutoSaveButton.onClick.RemoveListener(SelectAutoSave);
            if (View.ManualSaveButton != null) View.ManualSaveButton.onClick.RemoveListener(SelectManualSave);
            View.ClearSaveSlots();
        }

        private async UniTaskVoid InitializeMenuStateAsync()
        {
            if (_saveManager == null)
                return;

            await _saveManager.EnsureSettingsLoadedAsync();
            if (View != null)
                View.SetSaveModeVisual(_saveManager.IsAutoSave);
        }

        private void OpenOptionsPanel()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            if (_saveManager != null)
                View.SetSaveModeVisual(_saveManager.IsAutoSave);
            View.ShowOptionsPanel();
        }

        private void OpenLoadPanel()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            OpenLoadPanelAsync().Forget();
        }

        private async UniTaskVoid OpenLoadPanelAsync()
        {
            View.ShowLoadPanel();
            await RefreshLoadListAsync();
        }

        private async UniTask RefreshLoadListAsync()
        {
            if (_saveManager == null || View == null)
                return;

            var autoSlot = await _saveManager.GetLatestAutoSlotAsync();
            var manualSlots = await _saveManager.GetManualSlotsStatusAsync();
            if (View != null)
                View.PopulateLoadSlots(autoSlot, manualSlots, OnLoadSlotClicked, OnDeleteSlotClicked);
        }

        private void SelectAutoSave()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            SetSaveModeAsync(true).Forget();
        }

        private void SelectManualSave()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            SetSaveModeAsync(false).Forget();
        }

        private async UniTaskVoid SetSaveModeAsync(bool autoSave)
        {
            if (_saveManager == null)
                return;

            await _saveManager.SetAutoSaveAsync(autoSave);
            if (View != null)
                View.SetSaveModeVisual(_saveManager.IsAutoSave);
        }

        private void OnLoadSlotClicked(string slotId) => LoadSlotAndEnterAsync(slotId).Forget();
        private void OnDeleteSlotClicked(string slotId) => DeleteSlotAsync(slotId).Forget();

        private async UniTaskVoid DeleteSlotAsync(string slotId)
        {
            if (_saveManager == null)
                return;

            await _saveManager.DeleteSlotAsync(slotId);
            await RefreshLoadListAsync();
        }

        private void StartNewGame()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            EnterNewGameAsync().Forget();
        }

        private async UniTaskVoid EnterNewGameAsync()
        {
            if (_scenes.IsLoading)
                return;

            View.SetButtonsInteractable(false);
            try
            {
                if (_saveManager != null)
                {
                    await _saveManager.EnsureSettingsLoadedAsync();
                    // In AutoSave mode, if an auto-save already exists and user clicks "New Game",
                    // still start a clean new game (user can load previous auto-save from "读取").
                    await _saveManager.StartNewGameAsync();
                }
                await _scenes.LoadDesktopAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    View.SetButtonsInteractable(true);
            }
        }

        private async UniTaskVoid LoadSlotAndEnterAsync(string slotId)
        {
            if (_scenes.IsLoading)
                return;

            View.SetButtonsInteractable(false);
            try
            {
                bool loaded = _saveManager == null || await _saveManager.LoadSlotAsync(slotId);
                if (loaded)
                    await _scenes.LoadDesktopAsync();
                else if (View != null)
                    View.SetButtonsInteractable(true);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    View.SetButtonsInteractable(true);
            }
        }
    }
}
