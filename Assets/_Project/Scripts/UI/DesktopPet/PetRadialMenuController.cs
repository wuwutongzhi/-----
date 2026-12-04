using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    internal sealed class PetRadialMenuController
    {
        private readonly PetWorldStage _petStage;
        private readonly DesktopPetGrowth _growth;
        private readonly PetStateStore _petState;
        private readonly GameSaveManager _saveManager;
        private readonly DesktopOsOverlayHost _osOverlay;
        private readonly IUIManager _ui;
        private readonly List<(Button Button, UnityAction Listener)> _menuListeners = new();
        private readonly List<(Button Button, UnityAction Listener)> _radialSlotListeners = new();
        private readonly List<(Button Button, UnityAction Listener)> _editorSlotListeners = new();

        private DesktopPetView _view;
        private PetDialogueController _dialogue;
        private Action _dismiss;
        private string[] _draftSlotIds = PetActionCatalog.NormalizeSlots(null);
        private int _selectedEditorSlot;

        private bool UsesRadial => _growth.ActiveForm?.UiStyle == PetFormUiStyle.Radial;
        private bool CanRotate => _growth.ActiveForm?.AllowRotation == true && _petStage.Character != null;
        private bool CanDress => _growth.ActiveForm?.AllowOutfits == true && _petStage.Character != null;

        public PetRadialMenuController(PetWorldStage petStage, DesktopPetGrowth growth, PetStateStore petState,
            GameSaveManager saveManager, DesktopOsOverlayHost osOverlay, IUIManager ui)
        {
            _petStage = petStage;
            _growth = growth;
            _petState = petState;
            _saveManager = saveManager;
            _osOverlay = osOverlay;
            _ui = ui;
        }

        internal void Bind(DesktopPetView view, PetDialogueController dialogue, Action dismiss, Func<Vector2> getMenuPoint)
        {
            _view = view;
            _dialogue = dialogue;
            _dismiss = dismiss;
            if (_petState != null)
            {
                _petState.RadialSlotsChanged += RefreshRadialLabels;
                _petState.OutfitChanged += OnOutfitChanged;
            }

            _view.BindHoverTooltips();
            BindMenuButton(_view.MenuBackdrop, CloseMenus);
            BindMenuButton(_view.MainActionWedge, OpenActionSubWheel);
            BindMenuButton(_view.MainEditWedge, OpenRadialEditor);
            BindMenuButton(_view.MainOutfitWedge, () => OpenOutfitPanel(getMenuPoint()));
            BindMenuButton(_view.MainSettingsWedge, OpenSettingsPanel);
            BindMenuButton(_view.MainDialogueWedge, TriggerDialogueFromMenu);
            BindMenuButton(_view.MainRotateWedge, TriggerRotateFromMenu);
            BindMenuButton(_view.MainUmbrellaWedge, TriggerUmbrellaToggleFromMenu);
            BindMenuButton(_view.MainDismissWedge, _dismiss.Invoke);
            BindMenuButton(_view.RadialEditWedge, OpenRadialEditor);
            BindMenuButton(_view.RadialBackWedge, BackToMainWheel);
            BindMenuButton(_view.EditorClose, CloseRadialEditor);
            BindMenuButton(_view.EditorResetDefaults, ResetDraftToDefaults);
            BindMenuButton(_view.EditorCancel, CloseRadialEditor);
            BindMenuButton(_view.EditorConfirm, ConfirmRadialEditor);
            BindMenuButton(_view.OutfitClose, CloseOutfitPanel);
            BindMenuButton(_view.OutfitDefaultButton, SelectDefaultOutfit);
            BindMenuButton(_view.OutfitSwimsuitButton, SelectSwimsuitOutfit);
            BindMenuButton(_view.OutfitUmbrellaToggle, ToggleUmbrellaAndRefreshPanels);
            BindMenuButton(_view.SettingsClose, CloseSettingsPanel);
            BindMenuButton(_view.SettingsAutoSpinToggle, ToggleAutoSpinAndRefresh);
            BindMenuButton(_view.SettingsUmbrellaToggle, ToggleUmbrellaAndRefreshPanels);
            BindMenuButton(_view.SettingsFaceFront, FaceFrontFromSettings);
            BindMenuButton(_view.SettingsResetPose, ResetPoseFromSettings);
            BindSlotButtons(_view.RadialSlotButtons, _radialSlotListeners, ExecuteRadialSlot);
            BindSlotButtons(_view.EditorSlotButtons, _editorSlotListeners, SelectEditorSlot);
            RefreshForGrowth();
        }

        internal void Unbind()
        {
            if (_petState != null)
            {
                _petState.RadialSlotsChanged -= RefreshRadialLabels;
                _petState.OutfitChanged -= OnOutfitChanged;
            }

            UnbindButtons(_menuListeners);
            UnbindButtons(_radialSlotListeners);
            UnbindButtons(_editorSlotListeners);
            if (_view != null)
            {
                _view.ClearEditorCatalog();
                _view.ClearCompactMenuCommands();
                _view.UnbindHoverTooltips();
            }
            _view = null;
        }

        private void BindMenuButton(Button button, UnityAction listener) =>
            BindButton(_menuListeners, button, listener);

        private static void BindButton(List<(Button Button, UnityAction Listener)> listeners, Button button, UnityAction listener)
        {
            if (button == null)
                return;
            button.onClick.AddListener(listener);
            listeners.Add((button, listener));
        }

        private static void BindSlotButtons(Button[] buttons, List<(Button Button, UnityAction Listener)> listeners,
            Action<int> onClick)
        {
            if (buttons == null)
                return;
            for (int i = 0; i < buttons.Length; i++)
            {
                int slotIndex = i;
                BindButton(listeners, buttons[i], () => onClick(slotIndex));
            }
        }

        private static void UnbindButtons(List<(Button Button, UnityAction Listener)> listeners)
        {
            foreach (var (button, listener) in listeners)
                if (button != null)
                    button.onClick.RemoveListener(listener);
            listeners.Clear();
        }

        internal void RefreshForGrowth()
        {
            BuildActionPicker();
            RefreshRadialLabels();
            SyncCharacterStatesToView();
        }

        private void BuildActionPicker() => _view?.BuildEditorCatalog(CollectUsableActions(), OnCatalogActionPicked);

        private List<PetActionDefinition> CollectUsableActions()
        {
            var actions = new List<PetActionDefinition>();
            var seen = new HashSet<string>();
            void Add(string id)
            {
                if (seen.Add(id) && CanPlayAction(id))
                    actions.Add(PetActionCatalog.GetOrDefault(id));
            }

            var defaults = _growth.ActiveForm?.DefaultActions;
            if (defaults != null)
                foreach (string id in defaults)
                    Add(id);
            foreach (string id in _growth.State.LearnedActions)
                Add(id);
            if (_growth.State.LegacyVivianActions)
                foreach (var action in PetActionCatalog.All)
                    Add(action.Id);
            return actions;
        }

        internal bool CanPlayAction(string id)
        {
            if (!PetActionCatalog.Exists(id) || !_growth.KnowsAction(id))
                return false;
            var action = PetActionCatalog.GetOrDefault(id);
            return _petStage.SupportsAction(action) &&
                   (CanRotate || action.Kind is not (PetActionKind.Rotate90 or PetActionKind.FaceFront or PetActionKind.ToggleAutoSpin));
        }

        private void SyncCharacterStatesToView()
        {
            if (_view == null) return;
            bool umbrella = _petStage == null || _petStage.Character == null || _petStage.Character.IsUmbrellaVisible;
            bool autoSpin = _petStage != null && _petStage.Character != null && _petStage.Character.AutoSpin;
            bool isAutoSave = _saveManager == null || _saveManager.IsAutoSave;
            string saveHint = isAutoSave
                ? "存档模式：自动存档（可在主菜单「选项」中切换）"
                : "存档模式：手动存档（请通过左下角「开始 → 存档」保存）";

            _view.UpdateOutfitSelection(_petStage != null ? _petStage.ActiveOutfitId : VivianOutfitIds.Default,
                _growth.CanUseOutfit(VivianOutfitIds.Swimsuit));
            _view.UpdateUmbrellaState(umbrella);
            _view.UpdateSettingsState(autoSpin, umbrella, saveHint, CanRotate, CanDress);
        }

        private void SelectDefaultOutfit() => SelectOutfitAsync(VivianOutfitIds.Default).Forget();
        private void SelectSwimsuitOutfit() => SelectOutfitAsync(VivianOutfitIds.Swimsuit).Forget();

        private async UniTaskVoid SelectOutfitAsync(string outfitId)
        {
            if (!CanDress || !_growth.CanUseOutfit(outfitId))
                return;
            _petStage?.SetOutfit(outfitId);
            if (_petState != null)
                await _petState.SetOutfitAsync(outfitId);
            SyncCharacterStatesToView();
        }

        private void OnOutfitChanged(string outfitId)
        {
            _petStage?.SetOutfit(outfitId);
            SyncCharacterStatesToView();
        }

        private void OpenActionSubWheel()
        {
            if (!UsesRadial || CollectUsableActions().Count == 0)
                return;
            RefreshRadialLabels();
            _view.SetRadialLevel(showActionSubWheel: true);
        }

        private void BackToMainWheel()
        {
            SyncCharacterStatesToView();
            _view.SetRadialLevel(showActionSubWheel: false);
        }

        private void OpenOutfitPanel(Vector2 menuPoint)
        {
            _view.HideRadialMenu();
            ShowGrowthMenu(menuPoint);
        }

        private void ShowVivianOutfits()
        {
            if (!CanDress)
                return;
            SyncCharacterStatesToView();
            _view.ShowOutfitPanel();
        }

        private void CloseOutfitPanel() => _view.HideOutfitPanel();

        private void OpenSettingsPanel()
        {
            if (_petStage.Character == null)
                return;
            SyncCharacterStatesToView();
            _view.ShowSettingsPanel();
        }

        private void CloseSettingsPanel() => _view.HideSettingsPanel();

        private void TriggerDialogueFromMenu()
        {
            if (!_dialogue.CanTalk)
                return;
            _view.CloseAllMenus();
            _dialogue.StartOrAdvance();
        }

        private void TriggerRotateFromMenu()
        {
            if (!CanRotate)
                return;
            _view.HideRadialMenu();
            _petStage.Character.RotateStep(90f);
        }

        private void TriggerUmbrellaToggleFromMenu()
        {
            if (!CanDress)
                return;
            _view.HideRadialMenu();
            _petStage.Character.ToggleUmbrella();
            SyncCharacterStatesToView();
        }

        private void ToggleUmbrellaAndRefreshPanels()
        {
            if (!CanDress)
                return;
            _petStage.Character.ToggleUmbrella();
            SyncCharacterStatesToView();
        }

        private void ToggleAutoSpinAndRefresh()
        {
            if (!CanRotate)
                return;
            _petStage.Character.SetAutoSpin(!_petStage.Character.AutoSpin);
            SyncCharacterStatesToView();
        }

        private void FaceFrontFromSettings()
        {
            if (!CanRotate)
                return;
            _petStage.Character.FaceFront();
            SyncCharacterStatesToView();
        }

        private void ResetPoseFromSettings()
        {
            if (CanRotate)
                _petStage.Character.FaceFront();
            _petStage.Character?.ResetToDefaultPose();
            SyncCharacterStatesToView();
        }

        private void RefreshRadialLabels()
        {
            if (_view == null)
                return;

            var actions = CollectUsableActions();
            var slotIds = GetVisibleSlotIds(actions);
            bool autoSpin = _petStage != null && _petStage.Character != null && _petStage.Character.AutoSpin;

            var labels = new string[PetActionCatalog.RadialSlotCount];
            for (int i = 0; i < labels.Length; i++)
            {
                string id = i < slotIds.Count ? slotIds[i] : PetActionCatalog.DefaultSlotIds[i];
                if (id == null)
                    continue;
                var def = PetActionCatalog.GetOrDefault(id);
                labels[i] = def.Kind == PetActionKind.ToggleAutoSpin && autoSpin
                    ? "停止旋转"
                    : def.WheelLabel;
            }
            _view.SetRadialSlotLabels(labels);
            for (int i = 0; _view.RadialSlotButtons != null && i < _view.RadialSlotButtons.Length && i < slotIds.Count; i++)
                if (_view.RadialSlotButtons[i] != null)
                    _view.RadialSlotButtons[i].gameObject.SetActive(slotIds[i] != null);

            bool hasGrowthMenu = CanDress || _growth.Catalog.Forms.Exists(IsOtherUnlockedForm) ||
                                 _growth.State.LearnedSkills.Count > 0 || !string.IsNullOrEmpty(_growth.State.WallpaperSkillId);
            _view.SetRadialMenuAvailability(actions.Count > 0, _dialogue.CanTalk, hasGrowthMenu,
                _petStage.Character != null, CanRotate, CanDress);
        }

        private IReadOnlyList<string> GetVisibleSlotIds(List<PetActionDefinition> usable)
        {
            var configured = _petState != null
                ? _petState.RadialSlotIds
                : PetActionCatalog.DefaultSlotIds;
            var slots = new string[PetActionCatalog.RadialSlotCount];
            var used = new HashSet<string>();
            for (int i = 0; i < slots.Length && i < configured.Count; i++)
            {
                string id = configured[i];
                if (usable.Exists(action => action.Id == id))
                {
                    slots[i] = id;
                    used.Add(id);
                }
            }
            int free = 0;
            foreach (var action in usable)
            {
                if (!used.Add(action.Id))
                    continue;
                while (free < slots.Length && slots[free] != null)
                    free++;
                if (free == slots.Length)
                    break;
                slots[free] = action.Id;
            }
            return slots;
        }

        private void ExecuteRadialSlot(int slotIndex)
        {
            _view.HideRadialMenu();
            var slotIds = GetVisibleSlotIds(CollectUsableActions());
            if (slotIndex < 0 || slotIndex >= slotIds.Count || slotIds[slotIndex] == null)
                return;
            PlayLearnedAction(slotIds[slotIndex]);
        }

        internal void PlayLearnedAction(string id)
        {
            if (!CanPlayAction(id))
                return;
            var def = PetActionCatalog.GetOrDefault(id);
            if (!_petStage.UsesVivian && def.Kind != PetActionKind.Dismiss)
            {
                _petStage.PlayFormAction(id);
                return;
            }
            switch (def.Kind)
            {
                case PetActionKind.Body:
                    _petStage.Character?.PlayBodyById(def.ClipId);
                    break;
                case PetActionKind.Facial:
                    _petStage.Character?.PlayFacialById(def.ClipId);
                    break;
                case PetActionKind.Rotate90:
                    _petStage.Character?.RotateStep(90f);
                    break;
                case PetActionKind.FaceFront:
                    _petStage.Character?.FaceFront();
                    break;
                case PetActionKind.ToggleAutoSpin:
                    if (_petStage.Character != null)
                        _petStage.Character.SetAutoSpin(!_petStage.Character.AutoSpin);
                    break;
                case PetActionKind.Dismiss:
                    _dismiss();
                    break;
            }
            SyncCharacterStatesToView();
        }

        internal void OpenRadialEditor()
        {
            if (_view == null || !UsesRadial || CollectUsableActions().Count == 0)
                return;
            var current = _petState != null
                ? _petState.RadialSlotIds
                : PetActionCatalog.DefaultSlotIds;
            _draftSlotIds = PetActionCatalog.NormalizeSlots(current);
            _selectedEditorSlot = 0;

            bool isAuto = _saveManager == null || _saveManager.IsAutoSave;
            string hint = isAuto
                ? "当前为自动存档模式：确认后自动保存至自动存档槽"
                : "当前为手动存档模式：确认后请点击左下角「开始 → 存档」选择槽位保存";

            _view.UpdateEditorSlotPreview(_draftSlotIds);
            _view.HighlightEditorSlot(_selectedEditorSlot, _draftSlotIds[_selectedEditorSlot]);
            _view.ShowRadialEditor(hint);
        }

        private void CloseRadialEditor() => _view.HideRadialEditor();

        internal void CloseMenus()
        {
            if (_view != null)
                _view.CloseAllMenus();
        }

        private void SelectEditorSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _draftSlotIds.Length)
                return;

            _selectedEditorSlot = slotIndex;
            _view.HighlightEditorSlot(_selectedEditorSlot, _draftSlotIds[_selectedEditorSlot]);
        }

        private void OnCatalogActionPicked(string actionId)
        {
            if (_selectedEditorSlot < 0 || _selectedEditorSlot >= _draftSlotIds.Length)
                return;

            _draftSlotIds[_selectedEditorSlot] = actionId;
            _view.UpdateEditorSlotPreview(_draftSlotIds);
            _view.HighlightEditorSlot(_selectedEditorSlot, actionId);
        }

        private void ResetDraftToDefaults()
        {
            _draftSlotIds = PetActionCatalog.NormalizeSlots(null);
            _view.UpdateEditorSlotPreview(_draftSlotIds);
            _view.HighlightEditorSlot(_selectedEditorSlot, _draftSlotIds[_selectedEditorSlot]);
        }

        private void ConfirmRadialEditor() => ConfirmRadialEditorAsync().Forget();

        private async UniTaskVoid ConfirmRadialEditorAsync()
        {
            _view.HideRadialEditor();
            if (_petState != null)
                await _petState.SetRadialSlotsAsync(_draftSlotIds);
            RefreshRadialLabels();
        }

        internal void OpenContextMenu(Vector2 screenPos)
        {
            _osOverlay.HideContextMenu();
            _osOverlay.Audio?.Play(DesktopAudioKeys.UiMouseClick);
            if (!UsesRadial)
            {
                ShowGrowthMenu(screenPos);
                return;
            }
            RefreshRadialLabels();
            SyncCharacterStatesToView();
            _view.ShowRadialMenu(screenPos);
        }

        private void ShowGrowthMenu(Vector2 screenPos)
        {
            var options = new List<PetMenuItem>();
            if (CanDress)
                options.Add(new("打开衣橱", PetMenuItemKind.Outfit, ShowVivianOutfits));
            if (!UsesRadial)
            {
                if (_dialogue.CanTalk)
                    options.Add(new("打个招呼", PetMenuItemKind.Speech, TriggerDialogueFromMenu));
                foreach (var action in CollectUsableActions())
                    if (action.Kind != PetActionKind.Dismiss)
                        options.Add(new(action.WheelLabel, PetMenuItemKind.Action, () => PlayLearnedAction(action.Id)));
            }

            foreach (var form in _growth.Catalog.Forms)
            {
                if (IsOtherUnlockedForm(form))
                    options.Add(new($"切换为{form.Label}", PetMenuItemKind.Form, () => SelectPetFormAsync(form.Id).Forget()));
            }
            foreach (var skill in _growth.Catalog.Skills)
            {
                if (skill == null || !_growth.State.LearnedSkills.Contains(skill.Id))
                    continue;
                options.Add(new(skill.Label, PetMenuItemKind.Skill, () => UseSkillAsync(skill).Forget()));
            }
            if (!string.IsNullOrEmpty(_growth.State.WallpaperSkillId))
                options.Add(new("恢复原壁纸", PetMenuItemKind.Skill, () => ApplyWallpaperAsync(null).Forget()));

            options.Add(new("收起桌宠", PetMenuItemKind.Dismiss, _dismiss));
            string title = UsesRadial ? (CanDress ? "成长与衣橱" : "桌宠成长") : _growth.ActiveForm?.Label ?? "桌宠";
            string description = UsesRadial ? "切换形态或使用已学技能" :
                _dialogue.CanTalk ? "已经可以打招呼了" : "拖一个 ZIP 给桌宠";
            _view.ShowCompactMenu(screenPos, title, description, options, _growth.ActiveForm?.IdleSprite, _petStage.GetPetScreenBounds());
        }

        private bool IsOtherUnlockedForm(PetFormOption form) =>
            form?.IsReady == true && form.Id != _growth.ActiveForm?.Id && _growth.State.UnlockedForms.Contains(form.Id);

        private async UniTask SelectPetFormAsync(string id)
        {
            if (!await _growth.SelectFormAsync(id))
                _osOverlay.Notify("桌宠", "暂时无法切换形态。");
        }

        private async UniTask UseSkillAsync(PetSkillOption skill)
        {
            switch (skill.Kind)
            {
                case PetSkillKind.MakeNumberGame:
                    _ui.Modal<PetNumberGamePresenter>().With(skill);
                    break;
                case PetSkillKind.RemodelWallpaper:
                    await ApplyWallpaperAsync(skill);
                    break;
            }
        }

        private async UniTask ApplyWallpaperAsync(PetSkillOption skill)
        {
            if (!await _growth.ApplyWallpaperAsync(skill?.Id))
                _osOverlay.Notify("桌宠", "暂时无法保存桌面改造。");
            else if (_dialogue.CanTalk)
                _dialogue.ShowPetLine(skill?.ResultLine);
            else
                _osOverlay.Notify("桌面改造", skill != null ? "已应用新壁纸。" : "已恢复原壁纸。");
        }
    }
}
