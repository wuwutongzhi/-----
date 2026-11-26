using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Desktop")]
    public sealed class DesktopPresenter : UIPagePresenter<DesktopView>
    {
        [Inject] private IUIManager _ui;
        [Inject] private ISceneNavigator _scenes;
        [Inject] private DesktopSession _session;
        [Inject] private GameSaveManager _saveManager;

        private ComputerPresenter _computer;
        private BrowserPresenter _browser;
        private StagePresenter _stage;
        private DesktopPetPresenter _pet;

        protected override void OnBeforeShow()
        {
            View.ResetDesktop();
            View.Background.onClick.AddListener(View.CloseMenu);
            View.Computer.onClick.AddListener(OpenComputer);
            View.Browser.onClick.AddListener(OpenBrowser);
            View.Pet.onClick.AddListener(OpenPet);
            if (View.Stage != null)
                View.Stage.onClick.AddListener(OpenStage);
            if (View.Game != null)
                View.Game.onClick.AddListener(OpenCombatGame);
            View.Start.onClick.AddListener(View.ToggleMenu);
            if (View.Save != null)
                View.Save.onClick.AddListener(OpenSaveSlotPicker);
            if (View.SaveSlotClose != null)
                View.SaveSlotClose.onClick.AddListener(View.HideSaveSlotPanel);
            if (View.SaveSlotBackdrop != null)
                View.SaveSlotBackdrop.onClick.AddListener(View.HideSaveSlotPanel);
            View.Shutdown.onClick.AddListener(Shutdown);
            View.ComputerTask.onClick.AddListener(OpenComputer);
            View.BrowserTask.onClick.AddListener(OpenBrowser);
            if (View.StageTask != null)
                View.StageTask.onClick.AddListener(OpenStage);

            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged += OnSaveStateChanged;
                _saveManager.DirtyStateChanged += OnSaveStateChanged;
                EnsureSaveSettingsAsync().Forget();
            }
        }

        protected override void OnAfterHide()
        {
            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged -= OnSaveStateChanged;
                _saveManager.DirtyStateChanged -= OnSaveStateChanged;
            }

            if (View == null)
                return;

            View.InputEnabled = true;
            View.ClearSaveSlotRows();
            View.Background.onClick.RemoveListener(View.CloseMenu);
            View.Computer.onClick.RemoveListener(OpenComputer);
            View.Browser.onClick.RemoveListener(OpenBrowser);
            View.Pet.onClick.RemoveListener(OpenPet);
            if (View.Stage != null)
                View.Stage.onClick.RemoveListener(OpenStage);
            if (View.Game != null)
                View.Game.onClick.RemoveListener(OpenCombatGame);
            View.Start.onClick.RemoveListener(View.ToggleMenu);
            if (View.Save != null)
                View.Save.onClick.RemoveListener(OpenSaveSlotPicker);
            if (View.SaveSlotClose != null)
                View.SaveSlotClose.onClick.RemoveListener(View.HideSaveSlotPanel);
            if (View.SaveSlotBackdrop != null)
                View.SaveSlotBackdrop.onClick.RemoveListener(View.HideSaveSlotPanel);
            View.Shutdown.onClick.RemoveListener(Shutdown);
            View.ComputerTask.onClick.RemoveListener(OpenComputer);
            View.BrowserTask.onClick.RemoveListener(OpenBrowser);
            if (View.StageTask != null)
                View.StageTask.onClick.RemoveListener(OpenStage);
        }

        private async UniTaskVoid EnsureSaveSettingsAsync()
        {
            await _saveManager.EnsureSettingsLoadedAsync();
            RefreshSaveButton();
        }

        private void OnSaveStateChanged(bool _) => RefreshSaveButton();

        private void RefreshSaveButton()
        {
            if (View != null && _saveManager != null)
                View.UpdateSaveButtonState(_saveManager.IsAutoSave, _saveManager.HasUnsavedChanges);
        }

        private void OpenSaveSlotPicker() => OpenSaveSlotPickerAsync().Forget();

        private async UniTaskVoid OpenSaveSlotPickerAsync()
        {
            if (_saveManager == null)
                return;

            await _saveManager.EnsureSettingsLoadedAsync();
            if (View == null)
                return;

            View.ShowSaveSlotPanel(_saveManager.IsAutoSave);
            var slots = await _saveManager.GetManualSlotsStatusAsync();
            if (View != null)
                View.PopulateManualSaveSlots(slots, OnManualSlotSelected);
        }

        private void OnManualSlotSelected(int slotIndex) => SaveToSlotAsync(slotIndex).Forget();

        private async UniTaskVoid SaveToSlotAsync(int slotIndex)
        {
            if (_saveManager == null)
                return;

            var result = await _saveManager.SaveToManualSlotAsync(slotIndex);
            if (View == null)
                return;

            RefreshSaveButton();
            if (result.Success)
            {
                View.HideSaveSlotPanel();
                View.ShowToast($"已保存至 {GameSaveManager.GetManualSlotTitle(slotIndex)} ✓");
            }
            else
            {
                View.ShowToast($"存档失败：{result.Message}");
            }
        }

        private void OpenComputer()
        {
            View.CloseMenu();
            if (_computer != null)
            {
                _computer.Restore();
                return;
            }

            _computer = _ui.Overlay<ComputerPresenter>()
                .OnAfterShow(_ => View.SetComputerOpen(true))
                .OnAfterHide(_ => ComputerClosed())
                .OnShowFailed(_ => ComputerClosed());
        }

        private void OpenBrowser()
        {
            View.CloseMenu();
            if (_browser != null)
            {
                _browser.Restore();
                return;
            }

            _browser = _ui.Overlay<BrowserPresenter>()
                .With(_session.SearchHistory)
                .OnAfterShow(_ => View.SetBrowserOpen(true))
                .OnAfterHide(_ => BrowserClosed())
                .OnShowFailed(_ => BrowserClosed());
        }

        private void OpenStage()
        {
            View.CloseMenu();
            if (_stage != null)
            {
                _stage.Restore();
                return;
            }

            _stage = _ui.Overlay<StagePresenter>()
                .OnAfterShow(_ => View.SetStageOpen(true))
                .OnAfterHide(_ => StageClosed())
                .OnShowFailed(_ => StageClosed());
        }

        private void OpenPet()
        {
            View.CloseMenu();
            if (_pet != null)
            {
                _pet.Greet();
                return;
            }

            _pet = _ui.Overlay<DesktopPetPresenter>()
                .OnAfterHide(_ => _pet = null)
                .OnShowFailed(_ => _pet = null);
        }

        private void ComputerClosed()
        {
            _computer = null;
            View.SetComputerOpen(false);
        }

        private void BrowserClosed()
        {
            _browser = null;
            View.SetBrowserOpen(false);
        }

        private void StageClosed()
        {
            _stage = null;
            View.SetStageOpen(false);
        }

        private void OpenCombatGame() => OpenCombatGameAsync().Forget();

        private async UniTaskVoid OpenCombatGameAsync()
        {
            if (_scenes.IsLoading)
                return;

            View.CloseMenu();
            View.HideSaveSlotPanel();
            View.InputEnabled = false;
            _pet?.Hide();
            _stage?.Hide();
            try
            {
                await _scenes.LoadCombatGameAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    View.InputEnabled = true;
            }
        }

        private void Shutdown() => ShutdownAsync().Forget();

        private async UniTaskVoid ShutdownAsync()
        {
            if (_scenes.IsLoading)
                return;

            View.CloseMenu();
            View.HideSaveSlotPanel();
            View.InputEnabled = false;
            _pet?.Hide();
            _stage?.Hide();
            try
            {
                await _scenes.LoadMainMenuAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (View != null)
                    View.InputEnabled = true;
            }
        }
    }
}
