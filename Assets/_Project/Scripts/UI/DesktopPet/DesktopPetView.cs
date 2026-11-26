using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class DesktopPetView : UIView
    {
        [SerializeField] private PetRaycastImage _viewport;

        [Header("Speech Bubble")]
        [SerializeField] private RectTransform _dialogueBubble;
        [SerializeField] private TMP_Text _dialogueSpeaker;
        [SerializeField] private TMP_Text _dialogueText;
        [SerializeField] private TMP_Text _dialogueHint;
        [SerializeField] private Button _dialogueAdvance;

        [Header("2-Level Hollow 8-Wedge Donut Radial Menu")]
        [SerializeField] private Button _menuBackdrop;
        [SerializeField] private RectTransform _radialMenu;
        [SerializeField] private GameObject _radialMainWheel;
        [SerializeField] private GameObject _radialActionWheel;
        [SerializeField] private GameObject _radialTooltipPill;
        [SerializeField] private TMP_Text _radialTooltipLabel;

        [Header("Level 1 Main Wheel (Pure PNG Icons)")]
        [SerializeField] private Button _mainActionWedge;
        [SerializeField] private Button _mainEditWedge;
        [SerializeField] private Button _mainOutfitWedge;
        [SerializeField] private Button _mainSettingsWedge;
        [SerializeField] private Button _mainDialogueWedge;
        [SerializeField] private Button _mainRotateWedge;
        [SerializeField] private Button _mainUmbrellaWedge;
        [SerializeField] private Button _mainDismissWedge;
        [SerializeField] private RadialWedgeHover _mainUmbrellaHover;
        [SerializeField] private RadialWedgeHover[] _allHoverWedges;

        [Header("Level 2 Action Wheel (6 Customizable Slots + Edit + Back)")]
        [SerializeField] private Button[] _radialSlotButtons;
        [SerializeField] private TMP_Text[] _radialSlotLabels;
        [SerializeField] private Button _radialEditWedge;
        [SerializeField] private Button _radialBackWedge;

        [Header("OS-Style Radial Wheel Editor Window")]
        [SerializeField] private GameObject _radialEditorPanel;
        [SerializeField] private Button _editorClose;
        [SerializeField] private Button[] _editorSlotButtons;
        [SerializeField] private TMP_Text[] _editorSlotLabels;
        [SerializeField] private Image[] _editorSlotBackgrounds;
        [SerializeField] private RectTransform _editorCatalogContent;
        [SerializeField] private Button _editorCatalogItemTemplate;
        [SerializeField] private TMP_Text _editorModeHint;
        [SerializeField] private Button _editorResetDefaults;
        [SerializeField] private Button _editorCancel;
        [SerializeField] private Button _editorConfirm;

        [Header("OS-Style Outfit & Accessory Window")]
        [SerializeField] private GameObject _outfitPanel;
        [SerializeField] private Button _outfitClose;
        [SerializeField] private Button _outfitDefaultButton;
        [SerializeField] private Image _outfitDefaultButtonBg;
        [SerializeField] private TMP_Text _outfitDefaultButtonLabel;
        [SerializeField] private Button _outfitSwimsuitButton;
        [SerializeField] private Image _outfitSwimsuitButtonBg;
        [SerializeField] private TMP_Text _outfitSwimsuitButtonLabel;
        [SerializeField] private Button _outfitUmbrellaToggle;
        [SerializeField] private TMP_Text _outfitUmbrellaStatus;
        [SerializeField] private TMP_Text _outfitUmbrellaButtonLabel;

        [Header("OS-Style Pet Settings Window")]
        [SerializeField] private GameObject _settingsPanel;
        [SerializeField] private Button _settingsClose;
        [SerializeField] private Button _settingsAutoSpinToggle;
        [SerializeField] private TMP_Text _settingsAutoSpinLabel;
        [SerializeField] private Button _settingsUmbrellaToggle;
        [SerializeField] private TMP_Text _settingsUmbrellaLabel;
        [SerializeField] private Button _settingsFaceFront;
        [SerializeField] private Button _settingsResetPose;
        [SerializeField] private TMP_Text _settingsSaveModeHint;

        private readonly List<Button> _spawnedCatalogButtons = new();
        private readonly List<Image> _spawnedCatalogBackgrounds = new();
        private readonly List<TMP_Text> _spawnedCatalogTexts = new();
        private readonly List<string> _spawnedCatalogIds = new();
        private bool _hoverBound;

        private static readonly Color OsNavy = new(0.102f, 0.188f, 0.294f, 1f);
        private static readonly Color OsTextDark = new(0.090f, 0.188f, 0.290f, 1f);
        private static readonly Color OsRowIdle = new(1f, 1f, 1f, 1f);
        private static readonly Color OsRowAlt = new(0.945f, 0.965f, 0.984f, 1f);
        private static readonly Color OsRowSelectedSoft = new(0.847f, 0.941f, 0.965f, 1f);

        public PetRaycastImage Viewport => _viewport;
        public Button DialogueAdvance => _dialogueAdvance;
        public Button MenuBackdrop => _menuBackdrop;

        // Level 1 Main Wheel
        public Button MainActionWedge => _mainActionWedge;
        public Button MainEditWedge => _mainEditWedge;
        public Button MainOutfitWedge => _mainOutfitWedge;
        public Button MainSettingsWedge => _mainSettingsWedge;
        public Button MainDialogueWedge => _mainDialogueWedge;
        public Button MainRotateWedge => _mainRotateWedge;
        public Button MainUmbrellaWedge => _mainUmbrellaWedge;
        public Button MainDismissWedge => _mainDismissWedge;

        // Level 2 Action Wheel
        public Button[] RadialSlotButtons => _radialSlotButtons;
        public Button RadialEditWedge => _radialEditWedge;
        public Button RadialBackWedge => _radialBackWedge;

        // Editor Window
        public Button EditorClose => _editorClose;
        public Button[] EditorSlotButtons => _editorSlotButtons;
        public Button EditorResetDefaults => _editorResetDefaults;
        public Button EditorCancel => _editorCancel;
        public Button EditorConfirm => _editorConfirm;

        // Outfit Window
        public Button OutfitClose => _outfitClose;
        public Button OutfitDefaultButton => _outfitDefaultButton;
        public Button OutfitSwimsuitButton => _outfitSwimsuitButton;
        public Button OutfitUmbrellaToggle => _outfitUmbrellaToggle;

        // Settings Window
        public Button SettingsClose => _settingsClose;
        public Button SettingsAutoSpinToggle => _settingsAutoSpinToggle;
        public Button SettingsUmbrellaToggle => _settingsUmbrellaToggle;
        public Button SettingsFaceFront => _settingsFaceFront;
        public Button SettingsResetPose => _settingsResetPose;

        public bool IsDialogueVisible => _dialogueBubble != null && _dialogueBubble.gameObject.activeSelf;
        public bool IsRadialVisible => _radialMenu != null && _radialMenu.gameObject.activeSelf;
        public bool IsEditorVisible => _radialEditorPanel != null && _radialEditorPanel.activeSelf;
        public bool IsOutfitVisible => _outfitPanel != null && _outfitPanel.activeSelf;
        public bool IsSettingsVisible => _settingsPanel != null && _settingsPanel.activeSelf;
        public bool IsAnySubPanelVisible => IsEditorVisible || IsOutfitVisible || IsSettingsVisible;

        private void Awake()
        {
            BindHoverTooltips();
        }

        private void OnDestroy()
        {
            UnbindHoverTooltips();
        }

        private void BindHoverTooltips()
        {
            if (_hoverBound || _allHoverWedges == null)
                return;
            _hoverBound = true;
            for (int i = 0; i < _allHoverWedges.Length; i++)
            {
                if (_allHoverWedges[i] == null) continue;
                _allHoverWedges[i].HoverEntered += ShowTooltip;
                _allHoverWedges[i].HoverExited += HideTooltip;
            }
        }

        private void UnbindHoverTooltips()
        {
            if (!_hoverBound || _allHoverWedges == null)
                return;
            _hoverBound = false;
            for (int i = 0; i < _allHoverWedges.Length; i++)
            {
                if (_allHoverWedges[i] == null) continue;
                _allHoverWedges[i].HoverEntered -= ShowTooltip;
                _allHoverWedges[i].HoverExited -= HideTooltip;
            }
        }

        private void ShowTooltip(string label)
        {
            if (_radialTooltipLabel != null)
                _radialTooltipLabel.text = label;
            if (_radialTooltipPill != null)
                _radialTooltipPill.SetActive(!string.IsNullOrEmpty(label));
        }

        private void HideTooltip()
        {
            if (_radialTooltipPill != null)
                _radialTooltipPill.SetActive(false);
        }

        public void SetTexture(Texture texture)
        {
            if (_viewport != null)
                _viewport.texture = texture;
        }

        public void ResetOverlays()
        {
            HideDialogue();
            CloseAllMenus();
        }

        public void ShowDialogue(string speaker, string text, bool hasMoreLines)
        {
            if (_dialogueSpeaker != null)
                _dialogueSpeaker.text = speaker;
            if (_dialogueText != null)
                _dialogueText.text = text;
            if (_dialogueHint != null)
                _dialogueHint.text = hasMoreLines ? "点击继续 ▸" : "点击关闭";
            if (_dialogueBubble != null)
                _dialogueBubble.gameObject.SetActive(true);
        }

        public void HideDialogue()
        {
            if (_dialogueBubble != null)
                _dialogueBubble.gameObject.SetActive(false);
        }

        public void PositionDialogueBubble(Vector2 screenPoint)
        {
            if (_dialogueBubble == null || !_dialogueBubble.gameObject.activeSelf)
                return;

            var parent = _dialogueBubble.parent as RectTransform;
            if (parent == null)
                return;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, null, out Vector2 local))
            {
                Vector2 parentHalf = parent.rect.size * 0.5f;
                Vector2 size = _dialogueBubble.rect.size;
                float x = Mathf.Clamp(local.x, -parentHalf.x + size.x * 0.5f + 20f, parentHalf.x - size.x * 0.5f - 20f);
                float y = Mathf.Clamp(local.y + 18f, -parentHalf.y + 110f, parentHalf.y - size.y - 20f);
                _dialogueBubble.anchoredPosition = new Vector2(x, y);
            }
        }

        public void SetRadialSlotLabels(IReadOnlyList<string> labels)
        {
            if (_radialSlotLabels == null || labels == null)
                return;

            int count = Mathf.Min(_radialSlotLabels.Length, labels.Count);
            for (int i = 0; i < count; i++)
            {
                if (_radialSlotLabels[i] != null)
                    _radialSlotLabels[i].text = labels[i];
            }
        }

        public void UpdateOutfitSelection(string activeOutfitId)
        {
            bool isSwimsuit = VivianOutfitIds.Normalize(activeOutfitId) == VivianOutfitIds.Swimsuit;
            ApplyOutfitButtonVisual(_outfitDefaultButton, _outfitDefaultButtonBg, _outfitDefaultButtonLabel, !isSwimsuit);
            ApplyOutfitButtonVisual(_outfitSwimsuitButton, _outfitSwimsuitButtonBg, _outfitSwimsuitButtonLabel, isSwimsuit);
        }

        private static void ApplyOutfitButtonVisual(Button button, Image bg, TMP_Text label, bool equipped)
        {
            if (button != null)
                button.interactable = !equipped;
            if (bg != null)
                bg.color = equipped ? OsRowSelectedSoft : OsNavy;
            if (label != null)
            {
                label.text = equipped ? "当前穿戴" : "切换穿戴";
                label.color = equipped ? OsTextDark : Color.white;
            }
        }

        public void UpdateUmbrellaState(bool visible)
        {
            if (_mainUmbrellaHover != null)
                _mainUmbrellaHover.TooltipText = visible ? "收起雨伞" : "展开雨伞";
            if (_outfitUmbrellaStatus != null)
                _outfitUmbrellaStatus.text = visible ? "当前状态：已展开" : "当前状态：已收起";
            if (_outfitUmbrellaButtonLabel != null)
                _outfitUmbrellaButtonLabel.text = visible ? "收起雨伞" : "展开雨伞";
            if (_settingsUmbrellaLabel != null)
                _settingsUmbrellaLabel.text = visible ? "已显示" : "已隐藏";
        }

        public void UpdateSettingsState(bool autoSpin, bool umbrellaVisible, string saveModeHint)
        {
            if (_settingsAutoSpinLabel != null)
                _settingsAutoSpinLabel.text = autoSpin ? "开启中" : "已关闭";
            if (_settingsUmbrellaLabel != null)
                _settingsUmbrellaLabel.text = umbrellaVisible ? "已显示" : "已隐藏";
            if (_settingsSaveModeHint != null)
                _settingsSaveModeHint.text = saveModeHint;
        }

        public void ShowRadialMenu(Vector2 screenPoint)
        {
            BindHoverTooltips();
            HideAllSubPanels();
            HideTooltip();

            if (_menuBackdrop != null)
                _menuBackdrop.gameObject.SetActive(true);
            if (_radialMenu == null)
                return;

            _radialMenu.gameObject.SetActive(true);
            SetRadialLevel(showActionSubWheel: false);

            var parent = _radialMenu.parent as RectTransform;
            if (parent != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, null, out Vector2 local))
            {
                Vector2 parentHalf = parent.rect.size * 0.5f;
                float radiusX = _radialMenu.rect.width * 0.5f + 20f;
                float radiusYTop = _radialMenu.rect.height * 0.5f + 20f;
                float radiusYBottom = _radialMenu.rect.height * 0.5f + 92f;
                float x = Mathf.Clamp(local.x, -parentHalf.x + radiusX, parentHalf.x - radiusX);
                float y = Mathf.Clamp(local.y, -parentHalf.y + radiusYBottom, parentHalf.y - radiusYTop);
                _radialMenu.anchoredPosition = new Vector2(x, y);
            }
        }

        public void SetRadialLevel(bool showActionSubWheel)
        {
            HideTooltip();
            if (_radialMainWheel != null)
                _radialMainWheel.SetActive(!showActionSubWheel);
            if (_radialActionWheel != null)
                _radialActionWheel.SetActive(showActionSubWheel);
        }

        public void HideRadialMenu()
        {
            HideTooltip();
            if (_radialMenu != null)
                _radialMenu.gameObject.SetActive(false);
            if (_menuBackdrop != null && !IsAnySubPanelVisible)
                _menuBackdrop.gameObject.SetActive(false);
        }

        public void ShowRadialEditor(string modeHint)
        {
            HideRadialMenu();
            HideOutfitPanel();
            HideSettingsPanel();

            if (_menuBackdrop != null)
                _menuBackdrop.gameObject.SetActive(true);
            if (_editorModeHint != null)
                _editorModeHint.text = modeHint;
            if (_radialEditorPanel != null)
                _radialEditorPanel.SetActive(true);
        }

        public void HideRadialEditor()
        {
            if (_radialEditorPanel != null)
                _radialEditorPanel.SetActive(false);
            SyncBackdrop();
        }

        public void ShowOutfitPanel()
        {
            HideRadialMenu();
            HideRadialEditor();
            HideSettingsPanel();

            if (_menuBackdrop != null)
                _menuBackdrop.gameObject.SetActive(true);
            if (_outfitPanel != null)
                _outfitPanel.SetActive(true);
        }

        public void HideOutfitPanel()
        {
            if (_outfitPanel != null)
                _outfitPanel.SetActive(false);
            SyncBackdrop();
        }

        public void ShowSettingsPanel()
        {
            HideRadialMenu();
            HideRadialEditor();
            HideOutfitPanel();

            if (_menuBackdrop != null)
                _menuBackdrop.gameObject.SetActive(true);
            if (_settingsPanel != null)
                _settingsPanel.SetActive(true);
        }

        public void HideSettingsPanel()
        {
            if (_settingsPanel != null)
                _settingsPanel.SetActive(false);
            SyncBackdrop();
        }

        public void HideAllSubPanels()
        {
            if (_radialEditorPanel != null) _radialEditorPanel.SetActive(false);
            if (_outfitPanel != null) _outfitPanel.SetActive(false);
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            SyncBackdrop();
        }

        public void CloseAllMenus()
        {
            HideTooltip();
            if (_radialMenu != null) _radialMenu.gameObject.SetActive(false);
            if (_radialEditorPanel != null) _radialEditorPanel.SetActive(false);
            if (_outfitPanel != null) _outfitPanel.SetActive(false);
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            if (_menuBackdrop != null) _menuBackdrop.gameObject.SetActive(false);
        }

        private void SyncBackdrop()
        {
            if (_menuBackdrop != null && !IsRadialVisible && !IsAnySubPanelVisible)
                _menuBackdrop.gameObject.SetActive(false);
        }

        public void UpdateEditorSlotPreview(IReadOnlyList<string> slotActionIds)
        {
            if (_editorSlotLabels == null || slotActionIds == null)
                return;

            int count = Mathf.Min(_editorSlotLabels.Length, slotActionIds.Count);
            for (int i = 0; i < count; i++)
            {
                if (_editorSlotLabels[i] == null)
                    continue;
                var def = PetActionCatalog.GetOrDefault(slotActionIds[i]);
                string posLabel = i < PetActionCatalog.SlotPositionNames.Length
                    ? PetActionCatalog.SlotPositionNames[i]
                    : $"槽位 {i + 1}";
                _editorSlotLabels[i].text = $"{posLabel}  ·  {def.WheelLabel}";
            }
        }

        public void HighlightEditorSlot(int selectedIndex, string assignedActionId)
        {
            if (_editorSlotBackgrounds != null)
            {
                for (int i = 0; i < _editorSlotBackgrounds.Length; i++)
                {
                    bool active = i == selectedIndex;
                    if (_editorSlotBackgrounds[i] != null)
                        _editorSlotBackgrounds[i].color = active ? OsNavy : OsRowIdle;
                    if (_editorSlotLabels != null && i < _editorSlotLabels.Length && _editorSlotLabels[i] != null)
                        _editorSlotLabels[i].color = active ? Color.white : OsTextDark;
                }
            }

            for (int i = 0; i < _spawnedCatalogBackgrounds.Count; i++)
            {
                bool assigned = _spawnedCatalogIds[i] == assignedActionId;
                if (_spawnedCatalogBackgrounds[i] != null)
                    _spawnedCatalogBackgrounds[i].color = assigned ? OsRowSelectedSoft : OsRowAlt;
                if (i < _spawnedCatalogTexts.Count && _spawnedCatalogTexts[i] != null)
                    _spawnedCatalogTexts[i].color = OsTextDark;
            }
        }

        public void BuildEditorCatalog(IReadOnlyList<PetActionDefinition> definitions, Action<string> onPicked)
        {
            ClearEditorCatalog();
            if (_editorCatalogItemTemplate == null || _editorCatalogContent == null || definitions == null)
                return;

            _editorCatalogItemTemplate.gameObject.SetActive(false);

            for (int i = 0; i < definitions.Count; i++)
            {
                string actionId = definitions[i].Id;
                var btn = Instantiate(_editorCatalogItemTemplate, _editorCatalogContent);
                btn.name = "CatalogItem_" + actionId;
                btn.gameObject.SetActive(true);

                var txt = btn.GetComponentInChildren<TMP_Text>(true);
                if (txt != null)
                    txt.text = definitions[i].PickerLabel;

                btn.onClick.AddListener(() => onPicked?.Invoke(actionId));
                _spawnedCatalogButtons.Add(btn);
                _spawnedCatalogBackgrounds.Add(btn.GetComponent<Image>());
                _spawnedCatalogTexts.Add(txt);
                _spawnedCatalogIds.Add(actionId);
            }
        }

        public void ClearEditorCatalog()
        {
            for (int i = 0; i < _spawnedCatalogButtons.Count; i++)
            {
                if (_spawnedCatalogButtons[i] != null)
                {
                    _spawnedCatalogButtons[i].onClick.RemoveAllListeners();
                    Destroy(_spawnedCatalogButtons[i].gameObject);
                }
            }
            _spawnedCatalogButtons.Clear();
            _spawnedCatalogBackgrounds.Clear();
            _spawnedCatalogTexts.Clear();
            _spawnedCatalogIds.Clear();
        }

        public void SetSuppressed(bool suppressed)
        {
            var cg = GetComponent<CanvasGroup>();
            if (cg == null)
                cg = gameObject.AddComponent<CanvasGroup>();

            cg.alpha = suppressed ? 0f : 1f;
            cg.interactable = !suppressed;
            cg.blocksRaycasts = !suppressed;
        }
    }
}
