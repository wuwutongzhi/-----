using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWFrame.Managers.UIManager;
using WWSave;

namespace DesktopGame
{
    internal sealed class DesktopSaveMenuController
    {
        private readonly IUIManager _ui;
        private readonly ISceneNavigator _scenes;
        private readonly DesktopSession _session;
        private readonly GameSaveManager _saveManager;
        private readonly DesktopThemeConfig _theme;
        private readonly DesktopOsOverlayHost _osOverlay;

        private DesktopView _view;
        private SaveSlotPresenter _slotPicker;
        private int _viewVersion;
        private int _slotListRequest;
        private bool _slotActionInProgress;

        public DesktopSaveMenuController(IUIManager ui, ISceneNavigator scenes, DesktopSession session,
            GameSaveManager saveManager, DesktopThemeConfig theme, DesktopOsOverlayHost osOverlay)
        {
            _ui = ui;
            _scenes = scenes;
            _session = session;
            _saveManager = saveManager;
            _theme = theme;
            _osOverlay = osOverlay;
        }

        public bool IsSlotActionInProgress => _slotActionInProgress;
        public bool HasUnsavedChanges => _saveManager.HasUnsavedChanges;

        public void Attach(DesktopView view)
        {
            _view = view;
            if (_saveManager == null)
                return;

            _saveManager.SaveModeChanged += OnSaveStateChanged;
            _saveManager.DirtyStateChanged += OnSaveStateChanged;
            EnsureSaveSettingsAsync().Forget();
            _saveManager.PreloadSlotList();
        }

        public void Detach()
        {
            if (_saveManager != null)
            {
                _saveManager.SaveModeChanged -= OnSaveStateChanged;
                _saveManager.DirtyStateChanged -= OnSaveStateChanged;
            }

            _view = null;
            _viewVersion++;
            _slotListRequest++;
            // 正在执行的存档操作由各自的 finally 释放防重入标志。
            CloseSlotPicker();
        }

        private async UniTaskVoid EnsureSaveSettingsAsync()
        {
            await _saveManager.EnsureSettingsLoadedAsync();
            RefreshSaveButton();
        }

        private void OnSaveStateChanged(bool _) => RefreshSaveButton();

        private void RefreshSaveButton()
        {
            if (_view != null && _saveManager != null)
                _view.UpdateSaveButtonState(_saveManager.IsAutoSave, _saveManager.HasUnsavedChanges);
        }

        public void OpenSaveSlotPicker() => OpenSlotPicker(false);
        public void OpenLoadSlotPicker() => OpenSlotPicker(true);

        private void OpenSlotPicker(bool loadMode)
        {
            if (_saveManager == null || _view == null || _slotPicker != null)
                return;

            _view.CloseMenu();
            _slotPicker = _ui.Modal<SaveSlotPresenter>()
                .With(new SaveSlotPresenter.Options(loadMode, _theme))
                .OnAfterShow(picker => RefreshSlotsAsync(picker, loadMode).Forget())
                .OnAfterHide(OnSlotPickerClosed)
                .OnShowFailed(OnSlotPickerClosed);
        }

        private async UniTask RefreshSlotsAsync(SaveSlotPresenter picker, bool loadMode)
        {
            if (_slotPicker != picker)
                return;

            int request = ++_slotListRequest;
            var (autoSlot, slots) = await _saveManager.GetSlotOverviewAsync();
            if (_slotPicker != picker || request != _slotListRequest)
                return;

            if (loadMode)
            {
                picker.PopulateLoadSlots(autoSlot, slots,
                    slotId => OnLoadSlotSelected(picker, slotId),
                    slotId => OnDeleteSlotSelected(picker, slotId));
            }
            else
            {
                picker.PopulateSaveSlots(slots, _saveManager.IsAutoSave,
                    slotIndex => SaveToSlotAsync(picker, slotIndex).Forget());
            }
        }

        private void OnSlotPickerClosed(SaveSlotPresenter picker)
        {
            if (_slotPicker == picker)
                _slotPicker = null;
        }

        public void CloseSlotPicker()
        {
            var picker = _slotPicker;
            _slotPicker = null;
            picker?.Hide();
        }

        private void OnLoadSlotSelected(SaveSlotPresenter picker, string slotId)
        {
            if (_slotPicker != picker || _slotActionInProgress || _scenes.IsLoading)
                return;

            if (_saveManager.HasUnsavedChanges)
            {
                AlertPresenter.ShowPopup(_ui, "读取存档", "当前进度有未保存的改动。确定读取该存档？",
                    () => LoadSlotAsync(picker, slotId).Forget());
                return;
            }

            LoadSlotAsync(picker, slotId).Forget();
        }

        private async UniTaskVoid LoadSlotAsync(SaveSlotPresenter picker, string slotId)
        {
            if (_slotActionInProgress || _scenes.IsLoading || _view == null || _slotPicker != picker)
                return;

            int viewVersion = _viewVersion;
            _slotActionInProgress = true;
            _session.IsRestoringSave = true;
            try
            {
                if (await _saveManager.LoadSlotAsync(slotId))
                {
                    if (_slotPicker == picker)
                        CloseSlotPicker();
                    await _scenes.LoadDesktopAsync();
                }
                else if (_view != null && viewVersion == _viewVersion)
                    AlertPresenter.ShowPopup(_ui, "读档失败", "无法读取该存档。");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (_view != null && viewVersion == _viewVersion)
                    AlertPresenter.ShowPopup(_ui, "读档失败", "无法进入所选存档。");
            }
            finally
            {
                _session.IsRestoringSave = false;
                _slotActionInProgress = false;
            }
        }

        private void OnDeleteSlotSelected(SaveSlotPresenter picker, string slotId)
        {
            if (_slotPicker == picker && !_slotActionInProgress)
                AlertPresenter.ShowPopup(_ui, "删除存档", "确定删除该存档？删除后无法恢复。",
                    () => DeleteSlotAsync(picker, slotId).Forget());
        }

        private async UniTaskVoid DeleteSlotAsync(SaveSlotPresenter picker, string slotId)
        {
            if (_slotActionInProgress || _slotPicker != picker)
                return;

            int viewVersion = _viewVersion;
            _slotActionInProgress = true;
            try
            {
                if (!await _saveManager.DeleteSlotAsync(slotId) && _view != null && viewVersion == _viewVersion)
                    AlertPresenter.ShowPopup(_ui, "删除失败", "无法删除该存档，请重试。");
                if (_slotPicker == picker)
                    await RefreshSlotsAsync(picker, true);
            }
            finally
            {
                _slotActionInProgress = false;
            }
        }

        private async UniTaskVoid SaveToSlotAsync(SaveSlotPresenter picker, int slotIndex)
        {
            if (_slotPicker != picker || _slotActionInProgress)
                return;

            int viewVersion = _viewVersion;
            _slotActionInProgress = true;
            SaveResult<SaveSlot> result;
            try
            {
                result = await _saveManager.SaveToManualSlotAsync(slotIndex);
            }
            finally
            {
                _slotActionInProgress = false;
            }
            if (_view == null || viewVersion != _viewVersion)
                return;

            RefreshSaveButton();
            if (result.Success)
            {
                if (_slotPicker == picker)
                    CloseSlotPicker();
                if (_osOverlay != null)
                    _osOverlay.Notify("存档完成", $"已保存至 {GameSaveManager.GetManualSlotTitle(slotIndex)} ✓", DesktopNotificationKind.Success);
                else
                    _view.ShowToast($"已保存至 {GameSaveManager.GetManualSlotTitle(slotIndex)} ✓");
            }
            else
            {
                if (_osOverlay != null)
                    _osOverlay.Notify("存档失败", result.Message, DesktopNotificationKind.Error);
                else
                    _view.ShowToast($"存档失败：{result.Message}");
            }
        }
    }
}
