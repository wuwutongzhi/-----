using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using VContainer;
using WWDialogue;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/DesktopPet")]
    public sealed class DesktopPetPresenter : UIOverlayPresenter<DesktopPetView>
    {
        public override UIOverlayArea Area => UIOverlayArea.DesktopPet;

        [Inject] private PetWorldStage _petStage;
        [Inject] private DialogueService _dialogueService;
        [Inject] private DialogueCharacter _vivianDialogueCharacter;
        [Inject] private VivianDialogueActor _vivianDialogueActor;
        [Inject] private DesktopSession _session;
        [Inject] private GameSaveManager _saveManager;
        [Inject] private DesktopPetGrowth _growth;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private IUIManager _ui;

        private readonly List<UnityAction> _radialSlotListeners = new();
        private readonly List<UnityAction> _editorSlotListeners = new();
        private string[] _draftSlotIds = PetActionCatalog.NormalizeSlots(null);
        private int _selectedEditorSlot;

        private Vector2 _dragOffsetScreen;
        private bool _updatingBubble;
        private Vector2 _menuPoint;
        private int _speechIndex;

        protected override void OnBeforeShow()
        {
            View.ResetOverlays();
            View.SetSuppressed(_session != null && _session.IsStageFullscreen);
            _petStage.SetForm(_growth.ActiveForm);
            _petStage.Summon();
            View.SetTexture(_petStage.OutputTexture);
            View.Viewport.SetHitTester(_petStage.HitTestScreenPoint);

            if (_session != null)
                _session.StageFullscreenChanged += OnStageFullscreenChanged;
            if (_saveManager != null)
            {
                _saveManager.RadialSlotsChanged += RefreshRadialLabels;
                _saveManager.OutfitChanged += OnOutfitChanged;
                _saveManager.DialogueProgressRestored += OnDialogueProgressRestored;
                _saveManager.PetGrowthChanged += OnGrowthChanged;
                _petStage.SetOutfit(_saveManager.ActiveOutfitId);
                if (_dialogueService != null && _saveManager.DialogueProgress.Count > 0)
                    _dialogueService.RestoreProgress(_saveManager.DialogueProgress);
            }

            View.Viewport.LeftClicked += OnLeftClicked;
            View.Viewport.LeftDragStarted += OnLeftDragStarted;
            View.Viewport.LeftDragged += OnLeftDragged;
            View.Viewport.LeftDragEnded += OnLeftDragEnded;
            View.Viewport.RightClicked += OnRightClicked;
            View.Viewport.RightDragged += OnRightDragged;

            View.DialogueAdvance.onClick.AddListener(AdvanceDialogue);
            View.MenuBackdrop.onClick.AddListener(CloseMenus);

            // Level 1 Main Wheel
            if (View.MainActionWedge != null)
                View.MainActionWedge.onClick.AddListener(OpenActionSubWheel);
            if (View.MainEditWedge != null)
                View.MainEditWedge.onClick.AddListener(OpenRadialEditor);
            if (View.MainOutfitWedge != null)
                View.MainOutfitWedge.onClick.AddListener(OpenOutfitPanel);
            if (View.MainSettingsWedge != null)
                View.MainSettingsWedge.onClick.AddListener(OpenSettingsPanel);
            if (View.MainDialogueWedge != null)
                View.MainDialogueWedge.onClick.AddListener(TriggerDialogueFromMenu);
            if (View.MainRotateWedge != null)
                View.MainRotateWedge.onClick.AddListener(TriggerRotateFromMenu);
            if (View.MainUmbrellaWedge != null)
                View.MainUmbrellaWedge.onClick.AddListener(TriggerUmbrellaToggleFromMenu);
            if (View.MainDismissWedge != null)
                View.MainDismissWedge.onClick.AddListener(Hide);

            // Level 2 Action Wheel
            if (View.RadialEditWedge != null)
                View.RadialEditWedge.onClick.AddListener(OpenRadialEditor);
            if (View.RadialBackWedge != null)
                View.RadialBackWedge.onClick.AddListener(BackToMainWheel);

            // Editor Window
            if (View.EditorClose != null)
                View.EditorClose.onClick.AddListener(CloseRadialEditor);
            if (View.EditorResetDefaults != null)
                View.EditorResetDefaults.onClick.AddListener(ResetDraftToDefaults);
            if (View.EditorCancel != null)
                View.EditorCancel.onClick.AddListener(CloseRadialEditor);
            if (View.EditorConfirm != null)
                View.EditorConfirm.onClick.AddListener(ConfirmRadialEditor);

            // Outfit Window
            if (View.OutfitClose != null)
                View.OutfitClose.onClick.AddListener(CloseOutfitPanel);
            if (View.OutfitDefaultButton != null)
                View.OutfitDefaultButton.onClick.AddListener(SelectDefaultOutfit);
            if (View.OutfitSwimsuitButton != null)
                View.OutfitSwimsuitButton.onClick.AddListener(SelectSwimsuitOutfit);
            if (View.OutfitUmbrellaToggle != null)
                View.OutfitUmbrellaToggle.onClick.AddListener(ToggleUmbrellaAndRefreshPanels);

            // Settings Window
            if (View.SettingsClose != null)
                View.SettingsClose.onClick.AddListener(CloseSettingsPanel);
            if (View.SettingsAutoSpinToggle != null)
                View.SettingsAutoSpinToggle.onClick.AddListener(ToggleAutoSpinAndRefresh);
            if (View.SettingsUmbrellaToggle != null)
                View.SettingsUmbrellaToggle.onClick.AddListener(ToggleUmbrellaAndRefreshPanels);
            if (View.SettingsFaceFront != null)
                View.SettingsFaceFront.onClick.AddListener(FaceFrontFromSettings);
            if (View.SettingsResetPose != null)
                View.SettingsResetPose.onClick.AddListener(ResetPoseFromSettings);

            BindRadialSlotButtons();
            BindEditorSlotButtons();
            BuildActionPicker();
            RefreshRadialLabels();
            SyncCharacterStatesToView();

            if (_dialogueService != null)
            {
                _dialogueService.Changed += OnDialogueChanged;
                _dialogueService.Ended += OnDialogueEnded;
            }
        }

        protected override void OnAfterHide()
        {
            if (_session != null)
                _session.StageFullscreenChanged -= OnStageFullscreenChanged;
            if (_saveManager != null)
            {
                _saveManager.RadialSlotsChanged -= RefreshRadialLabels;
                _saveManager.OutfitChanged -= OnOutfitChanged;
                _saveManager.DialogueProgressRestored -= OnDialogueProgressRestored;
                _saveManager.PetGrowthChanged -= OnGrowthChanged;
            }

            if (View != null)
            {
                View.SetSuppressed(false);
                View.ClearEditorCatalog();
                if (View.Viewport != null)
                {
                    View.Viewport.SetHitTester(null);
                    View.Viewport.LeftClicked -= OnLeftClicked;
                    View.Viewport.LeftDragStarted -= OnLeftDragStarted;
                    View.Viewport.LeftDragged -= OnLeftDragged;
                    View.Viewport.LeftDragEnded -= OnLeftDragEnded;
                    View.Viewport.RightClicked -= OnRightClicked;
                    View.Viewport.RightDragged -= OnRightDragged;
                }

                if (View.DialogueAdvance != null)
                    View.DialogueAdvance.onClick.RemoveListener(AdvanceDialogue);
                if (View.MenuBackdrop != null)
                    View.MenuBackdrop.onClick.RemoveListener(CloseMenus);

                if (View.MainActionWedge != null)
                    View.MainActionWedge.onClick.RemoveListener(OpenActionSubWheel);
                if (View.MainEditWedge != null)
                    View.MainEditWedge.onClick.RemoveListener(OpenRadialEditor);
                if (View.MainOutfitWedge != null)
                    View.MainOutfitWedge.onClick.RemoveListener(OpenOutfitPanel);
                if (View.MainSettingsWedge != null)
                    View.MainSettingsWedge.onClick.RemoveListener(OpenSettingsPanel);
                if (View.MainDialogueWedge != null)
                    View.MainDialogueWedge.onClick.RemoveListener(TriggerDialogueFromMenu);
                if (View.MainRotateWedge != null)
                    View.MainRotateWedge.onClick.RemoveListener(TriggerRotateFromMenu);
                if (View.MainUmbrellaWedge != null)
                    View.MainUmbrellaWedge.onClick.RemoveListener(TriggerUmbrellaToggleFromMenu);
                if (View.MainDismissWedge != null)
                    View.MainDismissWedge.onClick.RemoveListener(Hide);

                if (View.RadialEditWedge != null)
                    View.RadialEditWedge.onClick.RemoveListener(OpenRadialEditor);
                if (View.RadialBackWedge != null)
                    View.RadialBackWedge.onClick.RemoveListener(BackToMainWheel);

                if (View.EditorClose != null)
                    View.EditorClose.onClick.RemoveListener(CloseRadialEditor);
                if (View.EditorResetDefaults != null)
                    View.EditorResetDefaults.onClick.RemoveListener(ResetDraftToDefaults);
                if (View.EditorCancel != null)
                    View.EditorCancel.onClick.RemoveListener(CloseRadialEditor);
                if (View.EditorConfirm != null)
                    View.EditorConfirm.onClick.RemoveListener(ConfirmRadialEditor);

                if (View.OutfitClose != null)
                    View.OutfitClose.onClick.RemoveListener(CloseOutfitPanel);
                if (View.OutfitDefaultButton != null)
                    View.OutfitDefaultButton.onClick.RemoveListener(SelectDefaultOutfit);
                if (View.OutfitSwimsuitButton != null)
                    View.OutfitSwimsuitButton.onClick.RemoveListener(SelectSwimsuitOutfit);
                if (View.OutfitUmbrellaToggle != null)
                    View.OutfitUmbrellaToggle.onClick.RemoveListener(ToggleUmbrellaAndRefreshPanels);

                if (View.SettingsClose != null)
                    View.SettingsClose.onClick.RemoveListener(CloseSettingsPanel);
                if (View.SettingsAutoSpinToggle != null)
                    View.SettingsAutoSpinToggle.onClick.RemoveListener(ToggleAutoSpinAndRefresh);
                if (View.SettingsUmbrellaToggle != null)
                    View.SettingsUmbrellaToggle.onClick.RemoveListener(ToggleUmbrellaAndRefreshPanels);
                if (View.SettingsFaceFront != null)
                    View.SettingsFaceFront.onClick.RemoveListener(FaceFrontFromSettings);
                if (View.SettingsResetPose != null)
                    View.SettingsResetPose.onClick.RemoveListener(ResetPoseFromSettings);

                UnbindRadialSlotButtons();
                UnbindEditorSlotButtons();
            }

            if (_dialogueService != null)
            {
                _dialogueService.Changed -= OnDialogueChanged;
                _dialogueService.Ended -= OnDialogueEnded;
                if (_dialogueService.IsPlaying)
                    _dialogueService.Cancel();
            }

            if (_petStage != null)
                _petStage.Dismiss();
        }

        public void Greet()
        {
            _petStage.Character?.FaceFront();
            if (_growth.KnowsAction("ui_mainpage"))
                _petStage.Character?.PlayBodyById(VivianCharacterController.UiMainPageId);
            if (_dialogueService != null && !_dialogueService.IsPlaying)
                StartDialogue();
        }

        public void ReceiveArchiveGift(PetFeedResult result, string bodyClipId, string facialClipId)
        {
            if (!_petStage.IsSummoned)
                return;

            if (_dialogueService != null && _dialogueService.IsPlaying)
                _dialogueService.Cancel();

            _petStage.Character?.FaceFront();
            if (!string.IsNullOrWhiteSpace(bodyClipId))
                _petStage.Character?.PlayBodyById(bodyClipId);
            if (!string.IsNullOrWhiteSpace(facialClipId))
                _petStage.Character?.PlayFacialById(facialClipId);

            if (!_petStage.UsesVivian)
            {
                foreach (string id in result.NewActions)
                {
                    if (!_petStage.SupportsAction(PetActionCatalog.GetOrDefault(id)))
                        continue;
                    PlayLearnedAction(id);
                    break;
                }
            }
            ShowPetLine(result.Speech);
        }

        public void ReactToRejectedFile(string speechLine)
        {
            if (!_petStage.IsSummoned)
                return;

            if (_dialogueService != null && _dialogueService.IsPlaying)
                return;

            _petStage.Character?.FaceFront();
            _petStage.Character?.PlayFacialById(VivianCharacterController.FacialThinkId);

            if (_growth.UsesVivianDialogue || _growth.Speech?.Lines?.Length > 0)
                ShowPetLine(speechLine);
        }

        private void ShowPetLine(string line)
        {
            if (View == null || string.IsNullOrWhiteSpace(line))
                return;
            View.HideRadialMenu();
            View.ShowDialogue(_growth.Speech?.Speaker ?? "薇薇安", line, hasMoreLines: false);
            View.PositionDialogueBubble(_petStage.GetSpeechAnchorScreenPoint());
        }

        private void OnGrowthChanged()
        {
            _petStage.SetForm(_growth.ActiveForm);
            if (!_growth.UsesVivianDialogue && _dialogueService?.IsPlaying == true)
                _dialogueService.Cancel();
            _speechIndex = 0;
            BuildActionPicker();
            RefreshRadialLabels();
            if (View != null && View.IsDialogueVisible)
                View.PositionDialogueBubble(_petStage.GetSpeechAnchorScreenPoint());
        }

        private void BuildActionPicker() => View?.BuildEditorCatalog(CollectUsableActions(), OnCatalogActionPicked);

        private List<PetActionDefinition> CollectUsableActions()
        {
            var actions = new List<PetActionDefinition>();
            foreach (var action in PetActionCatalog.All)
                if (_growth.KnowsAction(action.Id) && _petStage.SupportsAction(action))
                    actions.Add(action);
            return actions;
        }

        private void SyncCharacterStatesToView()
        {
            if (View == null) return;
            bool umbrella = _petStage == null || _petStage.Character == null || _petStage.Character.IsUmbrellaVisible;
            bool autoSpin = _petStage != null && _petStage.Character != null && _petStage.Character.AutoSpin;
            bool isAutoSave = _saveManager == null || _saveManager.IsAutoSave;
            string saveHint = isAutoSave
                ? "存档模式：自动存档（可在主菜单「选项」中切换）"
                : "存档模式：手动存档（请通过左下角「开始 → 存档」保存）";

            View.UpdateOutfitSelection(_petStage != null ? _petStage.ActiveOutfitId : VivianOutfitIds.Default);
            View.UpdateUmbrellaState(umbrella);
            View.UpdateSettingsState(autoSpin, umbrella, saveHint);
        }

        private void SelectDefaultOutfit() => SelectOutfitAsync(VivianOutfitIds.Default).Forget();
        private void SelectSwimsuitOutfit() => SelectOutfitAsync(VivianOutfitIds.Swimsuit).Forget();

        private async UniTaskVoid SelectOutfitAsync(string outfitId)
        {
            _petStage?.SetOutfit(outfitId);
            if (_saveManager != null)
                await _saveManager.SetOutfitAsync(outfitId);
            SyncCharacterStatesToView();
        }

        private void OnOutfitChanged(string outfitId)
        {
            _petStage?.SetOutfit(outfitId);
            SyncCharacterStatesToView();
        }

        private void OpenActionSubWheel()
        {
            RefreshRadialLabels();
            View.SetRadialLevel(showActionSubWheel: true);
        }

        private void BackToMainWheel()
        {
            SyncCharacterStatesToView();
            View.SetRadialLevel(showActionSubWheel: false);
        }

        private void OpenOutfitPanel()
        {
            View.HideRadialMenu();
            ShowGrowthMenu(_menuPoint);
        }

        private void ShowVivianOutfits()
        {
            SyncCharacterStatesToView();
            View.ShowOutfitPanel();
        }

        private void CloseOutfitPanel() => View.HideOutfitPanel();

        private void OpenSettingsPanel()
        {
            SyncCharacterStatesToView();
            View.ShowSettingsPanel();
        }

        private void CloseSettingsPanel() => View.HideSettingsPanel();

        private void TriggerDialogueFromMenu()
        {
            View.HideRadialMenu();
            if (_dialogueService != null && _dialogueService.IsPlaying)
                AdvanceDialogue();
            else if (_growth.Speech?.Lines?.Length == 0 || !StartVivianDialogue())
                StartDialogue();
        }

        private void TriggerRotateFromMenu()
        {
            View.HideRadialMenu();
            _petStage.Character?.RotateStep(90f);
        }

        private void TriggerUmbrellaToggleFromMenu()
        {
            View.HideRadialMenu();
            _petStage.Character?.ToggleUmbrella();
            SyncCharacterStatesToView();
        }

        private void ToggleUmbrellaAndRefreshPanels()
        {
            _petStage.Character?.ToggleUmbrella();
            SyncCharacterStatesToView();
        }

        private void ToggleAutoSpinAndRefresh()
        {
            if (_petStage.Character != null)
                _petStage.Character.SetAutoSpin(!_petStage.Character.AutoSpin);
            SyncCharacterStatesToView();
        }

        private void FaceFrontFromSettings()
        {
            _petStage.Character?.FaceFront();
            SyncCharacterStatesToView();
        }

        private void ResetPoseFromSettings()
        {
            _petStage.Character?.FaceFront();
            _petStage.Character?.ResetToDefaultPose();
            SyncCharacterStatesToView();
        }

        private void BindRadialSlotButtons()
        {
            UnbindRadialSlotButtons();
            if (View.RadialSlotButtons == null)
                return;

            for (int i = 0; i < View.RadialSlotButtons.Length; i++)
            {
                int slotIndex = i;
                UnityAction action = () => ExecuteRadialSlot(slotIndex);
                _radialSlotListeners.Add(action);
                if (View.RadialSlotButtons[i] != null)
                    View.RadialSlotButtons[i].onClick.AddListener(action);
            }
        }

        private void UnbindRadialSlotButtons()
        {
            if (View != null && View.RadialSlotButtons != null)
            {
                int count = Mathf.Min(View.RadialSlotButtons.Length, _radialSlotListeners.Count);
                for (int i = 0; i < count; i++)
                {
                    if (View.RadialSlotButtons[i] != null)
                        View.RadialSlotButtons[i].onClick.RemoveListener(_radialSlotListeners[i]);
                }
            }
            _radialSlotListeners.Clear();
        }

        private void BindEditorSlotButtons()
        {
            UnbindEditorSlotButtons();
            if (View.EditorSlotButtons == null)
                return;

            for (int i = 0; i < View.EditorSlotButtons.Length; i++)
            {
                int slotIndex = i;
                UnityAction action = () => SelectEditorSlot(slotIndex);
                _editorSlotListeners.Add(action);
                if (View.EditorSlotButtons[i] != null)
                    View.EditorSlotButtons[i].onClick.AddListener(action);
            }
        }

        private void UnbindEditorSlotButtons()
        {
            if (View != null && View.EditorSlotButtons != null)
            {
                int count = Mathf.Min(View.EditorSlotButtons.Length, _editorSlotListeners.Count);
                for (int i = 0; i < count; i++)
                {
                    if (View.EditorSlotButtons[i] != null)
                        View.EditorSlotButtons[i].onClick.RemoveListener(_editorSlotListeners[i]);
                }
            }
            _editorSlotListeners.Clear();
        }

        private void RefreshRadialLabels()
        {
            if (View == null)
                return;

            var slotIds = GetVisibleSlotIds();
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
            View.SetRadialSlotLabels(labels);
            for (int i = 0; View.RadialSlotButtons != null && i < View.RadialSlotButtons.Length && i < slotIds.Count; i++)
                if (View.RadialSlotButtons[i] != null)
                    View.RadialSlotButtons[i].interactable = slotIds[i] != null;
        }

        private IReadOnlyList<string> GetVisibleSlotIds()
        {
            var configured = _saveManager.RadialSlotIds;
            var usable = CollectUsableActions();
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
            View.HideRadialMenu();
            var slotIds = GetVisibleSlotIds();
            if (slotIndex < 0 || slotIndex >= slotIds.Count || slotIds[slotIndex] == null)
                return;
            PlayLearnedAction(slotIds[slotIndex]);
        }

        private void PlayLearnedAction(string id)
        {
            var def = PetActionCatalog.GetOrDefault(id);
            if (!_growth.KnowsAction(id) || !_petStage.SupportsAction(def))
                return;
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
                    Hide();
                    break;
            }
            SyncCharacterStatesToView();
        }

        public void OpenRadialEditor()
        {
            var current = _saveManager != null
                ? _saveManager.RadialSlotIds
                : PetActionCatalog.DefaultSlotIds;
            _draftSlotIds = PetActionCatalog.NormalizeSlots(current);
            _selectedEditorSlot = 0;

            bool isAuto = _saveManager == null || _saveManager.IsAutoSave;
            string hint = isAuto
                ? "当前为自动存档模式：确认后自动保存至自动存档槽"
                : "当前为手动存档模式：确认后请点击左下角「开始 → 存档」选择槽位保存";

            View.UpdateEditorSlotPreview(_draftSlotIds);
            View.HighlightEditorSlot(_selectedEditorSlot, _draftSlotIds[_selectedEditorSlot]);
            View.ShowRadialEditor(hint);
        }

        private void CloseRadialEditor() => View.HideRadialEditor();

        private void CloseMenus() => View.CloseAllMenus();

        private void SelectEditorSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _draftSlotIds.Length)
                return;

            _selectedEditorSlot = slotIndex;
            View.HighlightEditorSlot(_selectedEditorSlot, _draftSlotIds[_selectedEditorSlot]);
        }

        private void OnCatalogActionPicked(string actionId)
        {
            if (_selectedEditorSlot < 0 || _selectedEditorSlot >= _draftSlotIds.Length)
                return;

            _draftSlotIds[_selectedEditorSlot] = actionId;
            View.UpdateEditorSlotPreview(_draftSlotIds);
            View.HighlightEditorSlot(_selectedEditorSlot, actionId);
        }

        private void ResetDraftToDefaults()
        {
            _draftSlotIds = PetActionCatalog.NormalizeSlots(null);
            View.UpdateEditorSlotPreview(_draftSlotIds);
            View.HighlightEditorSlot(_selectedEditorSlot, _draftSlotIds[_selectedEditorSlot]);
        }

        private void ConfirmRadialEditor() => ConfirmRadialEditorAsync().Forget();

        private async UniTaskVoid ConfirmRadialEditorAsync()
        {
            View.HideRadialEditor();
            if (_saveManager != null)
                await _saveManager.SetRadialSlotsAsync(_draftSlotIds);
            RefreshRadialLabels();
        }

        private void OnLeftClicked()
        {
            View.HideRadialMenu();
            if (_dialogueService != null && _dialogueService.IsPlaying)
                AdvanceDialogue();
            else if (View.IsDialogueVisible)
                View.HideDialogue();
            else
                StartDialogue();
        }

        private void StartDialogue()
        {
            var lines = _growth.Speech?.Lines;
            if (lines?.Length > 0)
            {
                ShowPetLine(lines[_speechIndex++ % lines.Length]);
                return;
            }
            if (!_growth.UsesVivianDialogue)
            {
                if (_growth.KnowsAction("pet_sway") && _petStage.SupportsAction(PetActionCatalog.GetOrDefault("pet_sway")))
                    _petStage.PlayFormAction("pet_sway");
                return;
            }
            StartVivianDialogue();
        }

        private bool StartVivianDialogue()
        {
            if (!_petStage.UsesVivian || _dialogueService == null || _vivianDialogueCharacter == null)
                return false;

            var result = _dialogueService.RequestInteraction(_vivianDialogueCharacter, DialogueTrigger.Click);
            if (result != DialogueStartResult.Started)
                return false;
            RefreshDialogueView();
            return true;
        }

        private void AdvanceDialogue()
        {
            if (_dialogueService == null || !_dialogueService.IsPlaying)
            {
                View.HideDialogue();
                _petStage.Character?.PlayFacialById(VivianCharacterController.FacialNoneId);
                return;
            }

            _dialogueService.Advance();
            RefreshDialogueView();
        }

        private void OnDialogueChanged()
        {
            if (!_updatingBubble)
                RefreshDialogueView();
        }

        private void OnDialogueProgressRestored(IReadOnlyList<DialogueProgressRecord> records)
        {
            _dialogueService?.RestoreProgress(records);
        }

        private void OnDialogueEnded(DialogueConversation conversation, string entryId, DialogueEndReason reason)
        {
            _vivianDialogueActor?.StopPresentation();
            if (View != null)
                View.HideDialogue();
            if (_petStage != null && _petStage.Character != null)
                _petStage.Character.PlayFacialById(VivianCharacterController.FacialNoneId);

            if (reason == DialogueEndReason.Completed && _saveManager != null && _dialogueService != null)
                _saveManager.SetDialogueProgressAsync(_dialogueService.CaptureProgress()).Forget();
        }

        private void RefreshDialogueView()
        {
            if (View == null || _dialogueService == null)
                return;

            _updatingBubble = true;
            try
            {
                if (!_dialogueService.IsPlaying || _dialogueService.CurrentLine == null)
                {
                    _vivianDialogueActor?.StopPresentation();
                    View.HideDialogue();
                    _petStage.Character?.PlayFacialById(VivianCharacterController.FacialNoneId);
                    return;
                }

                var context = _dialogueService.BuildCurrentContext(_vivianDialogueActor);
                var line = context.Line;
                _dialogueService.MarkCurrentLineDisplayed();
                string speaker = line.Speaker != null && !string.IsNullOrEmpty(line.Speaker.DisplayName)
                    ? line.Speaker.DisplayName
                    : "薇薇安";

                View.ShowDialogue(speaker, line.Text, context.HasMoreLines);
                View.PositionDialogueBubble(_petStage.GetSpeechAnchorScreenPoint());

                if (_vivianDialogueActor != null && line.Speaker == _vivianDialogueCharacter)
                    _vivianDialogueActor.PresentLine(line, null);
                else if (_petStage.Character != null && !line.IsNarrator)
                    _petStage.Character.SetExpressionByKey(line.ExpressionKey);
            }
            finally
            {
                _updatingBubble = false;
            }
        }

        private void OnLeftDragStarted(Vector2 pointerScreenPos)
        {
            View.HideRadialMenu();
            _dragOffsetScreen = _petStage.GetPetScreenAnchor() - pointerScreenPos;
            _petStage.Character?.PlayFacialById(VivianCharacterController.FacialSurpriseId);
        }

        private void OnLeftDragged(Vector2 pointerScreenPos)
        {
            _petStage.MoveToScreenPoint(pointerScreenPos + _dragOffsetScreen);
            if (View.IsDialogueVisible)
                View.PositionDialogueBubble(_petStage.GetSpeechAnchorScreenPoint());
        }

        private void OnLeftDragEnded()
        {
            _petStage.Character?.PlayFacialById(VivianCharacterController.FacialNoneId);
            if (View.IsDialogueVisible)
                View.PositionDialogueBubble(_petStage.GetSpeechAnchorScreenPoint());
        }

        private void OnRightDragged(float deltaX)
        {
            View.HideRadialMenu();
            _petStage.Character?.AddYaw(-deltaX * 0.55f);
        }

        private void OnRightClicked(Vector2 screenPos)
        {
            _menuPoint = screenPos;
            if (!_petStage.UsesVivian)
            {
                ShowGrowthMenu(screenPos);
                return;
            }
            RefreshRadialLabels();
            SyncCharacterStatesToView();
            View.ShowRadialMenu(screenPos);
        }

        private void ShowGrowthMenu(Vector2 screenPos)
        {
            var options = new List<OsContextMenuOption>();
            if (_petStage.UsesVivian)
                options.Add(new("3D 服装…", ShowVivianOutfits));
            else
                foreach (var action in CollectUsableActions())
                    if (action.Kind != PetActionKind.Dismiss)
                        options.Add(new(action.WheelLabel, () => PlayLearnedAction(action.Id)));

            foreach (var form in _growth.Catalog.Forms)
            {
                if (form?.IsReady != true || form.Id == _growth.ActiveForm?.Id || !_growth.State.UnlockedForms.Contains(form.Id))
                    continue;
                options.Add(new($"变为{form.Label}", () => SelectPetFormAsync(form.Id).Forget()));
            }
            foreach (var skill in _growth.Catalog.Skills)
            {
                if (skill == null || !_growth.State.LearnedSkills.Contains(skill.Id))
                    continue;
                options.Add(new(skill.Label, () => UseSkillAsync(skill).Forget()));
            }
            if (!string.IsNullOrEmpty(_growth.State.WallpaperSkillId))
                options.Add(new("恢复原壁纸", () => ApplyWallpaperAsync(null).Forget()));

            options.Add(new("收起桌宠", Hide));
            _osOverlay.ShowContextMenu(screenPos, options.ToArray());
        }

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
            else if (_growth.UsesVivianDialogue || _growth.Speech?.Lines?.Length > 0)
                ShowPetLine(skill?.ResultLine);
            else
                _osOverlay.Notify("桌面改造", skill != null ? "已应用新壁纸。" : "已恢复原壁纸。");
        }

        private void OnStageFullscreenChanged(bool fullscreen)
        {
            if (View != null)
                View.SetSuppressed(fullscreen);
        }
    }
}
