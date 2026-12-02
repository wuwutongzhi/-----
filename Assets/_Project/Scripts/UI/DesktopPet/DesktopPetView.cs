using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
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
        [SerializeField] private Image _dialogueBackdrop;
        [SerializeField] private Image _dialogueAccent;

        [Header("2-Level Hollow 8-Wedge Donut Radial Menu")]
        [SerializeField] private Button _menuBackdrop;
        [SerializeField] private DesktopPetCompactMenu _compactMenuPrefab;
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
        private DesktopPetCompactMenu _compactMenu;
        private PetFormUiStyle _presentationStyle;
        private float _bubbleScale = 1f;
        private Transform _menuFocusRoot;
        private GameObject _previousMenuSelection;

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
        public bool IsCompactMenuVisible => _compactMenu != null && _compactMenu.gameObject.activeSelf;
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

        private void OnDisable() => RestoreMenuFocus();

        private void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true &&
                (IsRadialVisible || IsCompactMenuVisible || IsAnySubPanelVisible))
                CloseAllMenus();

            if (!IsDialogueVisible || _bubbleScale >= 1f)
                return;
            _bubbleScale = Mathf.MoveTowards(_bubbleScale, 1f, Time.unscaledDeltaTime * 0.48f);
            _dialogueBubble.localScale = Vector3.one * _bubbleScale;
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

        public void SetPresentation(PetFormUiStyle style) => _presentationStyle = style;

        public void ShowDialogue(string speaker, string text, bool hasMoreLines, bool isGift = false)
        {
            bool compact = _presentationStyle == PetFormUiStyle.Compact;
            Color accent = compact
                ? (isGift ? new Color(0.12f, 0.43f, 0.36f) : new Color(0.18f, 0.32f, 0.55f))
                : (isGift ? new Color(0.60f, 0.91f, 0.85f) : new Color(0.77f, 0.68f, 0.98f));
            if (_dialogueBackdrop != null)
                _dialogueBackdrop.color = compact ? new Color(0.96f, 0.98f, 1f, 0.98f) : new Color(0.10f, 0.11f, 0.19f, 0.97f);
            if (_dialogueAccent != null)
                _dialogueAccent.color = accent;
            if (_dialogueSpeaker != null)
            {
                _dialogueSpeaker.text = speaker;
                _dialogueSpeaker.color = accent;
            }
            if (_dialogueText != null)
            {
                _dialogueText.text = text;
                _dialogueText.color = compact ? new Color(0.12f, 0.19f, 0.31f) : new Color(0.96f, 0.96f, 0.99f);
            }
            if (_dialogueHint != null)
            {
                _dialogueHint.text = isGift ? "投喂反馈 · 点击关闭" : hasMoreLines ? "点击继续" : "点击关闭";
                _dialogueHint.color = compact ? new Color(0.33f, 0.39f, 0.50f) : new Color(0.71f, 0.74f, 0.86f);
            }
            if (_dialogueBubble != null)
            {
                float width = compact ? 352f : 412f;
                float textHeight = _dialogueText != null ? _dialogueText.GetPreferredValues(text, width - 36f, 0f).y : 0f;
                _dialogueBubble.sizeDelta = new Vector2(width, Mathf.Max(100f, Mathf.Ceil(textHeight + 58f)));
                if (!_dialogueBubble.gameObject.activeSelf || isGift)
                {
                    _bubbleScale = 0.94f;
                    _dialogueBubble.localScale = Vector3.one * _bubbleScale;
                }
                _dialogueBubble.gameObject.SetActive(true);
            }
        }

        public void HideDialogue()
        {
            if (_dialogueBubble != null)
                _dialogueBubble.gameObject.SetActive(false);
        }

        public void PositionDialogueBubble(Vector2 screenPoint, Rect petScreenBounds)
        {
            if (_dialogueBubble == null || !_dialogueBubble.gameObject.activeSelf)
                return;

            var parent = _dialogueBubble.parent as RectTransform;
            if (parent == null)
                return;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, null, out Vector2 local))
            {
                Rect screen = parent.rect;
                Rect occupied = ScreenRectToLocal(parent, petScreenBounds);
                Vector2 size = _dialogueBubble.rect.size;
                const float gap = 18f;
                float minX = screen.xMin + size.x * 0.5f + 20f;
                float maxX = screen.xMax - size.x * 0.5f - 20f;
                float minY = screen.yMin + 110f;
                float maxY = screen.yMax - size.y - 20f;
                float x = local.x;
                float y = Mathf.Max(local.y, occupied.yMax) + gap;
                if (y > maxY)
                {
                    float right = occupied.xMax + gap + size.x * 0.5f;
                    float left = occupied.xMin - gap - size.x * 0.5f;
                    if (right <= maxX || left >= minX)
                    {
                        x = right <= maxX ? right : left;
                        y = local.y - size.y * 0.5f;
                    }
                    else
                    {
                        y = occupied.yMin - size.y - gap;
                    }
                }
                _dialogueBubble.anchoredPosition = new Vector2(Mathf.Clamp(x, minX, maxX), Mathf.Clamp(y, minY, maxY));
            }
        }

        internal static Rect ScreenRectToLocal(RectTransform parent, Rect screenBounds)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenBounds.min, null, out Vector2 min);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenBounds.max, null, out Vector2 max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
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
                if (_radialSlotButtons != null && i < _radialSlotButtons.Length && _radialSlotButtons[i] != null &&
                    _radialSlotButtons[i].TryGetComponent<RadialWedgeHover>(out var wedge))
                    wedge.TooltipText = labels[i];
            }
        }

        public void UpdateOutfitSelection(string activeOutfitId, bool swimsuitUnlocked)
        {
            bool isSwimsuit = VivianOutfitIds.Normalize(activeOutfitId) == VivianOutfitIds.Swimsuit;
            ApplyOutfitButtonVisual(_outfitDefaultButton, _outfitDefaultButtonBg, _outfitDefaultButtonLabel, !isSwimsuit);
            ApplyOutfitButtonVisual(_outfitSwimsuitButton, _outfitSwimsuitButtonBg, _outfitSwimsuitButtonLabel, isSwimsuit, swimsuitUnlocked);
        }

        private static void ApplyOutfitButtonVisual(Button button, Image bg, TMP_Text label, bool equipped, bool unlocked = true)
        {
            if (button != null)
                button.interactable = unlocked && !equipped;
            if (bg != null)
                bg.color = equipped || !unlocked ? OsRowSelectedSoft : OsNavy;
            if (label != null)
            {
                label.text = !unlocked ? "投喂解锁" : equipped ? "当前穿戴" : "切换穿戴";
                label.color = equipped || !unlocked ? OsTextDark : Color.white;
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

        public void UpdateSettingsState(bool autoSpin, bool umbrellaVisible, string saveModeHint, bool canRotate, bool canDress)
        {
            if (_settingsAutoSpinToggle != null)
                _settingsAutoSpinToggle.interactable = canRotate;
            if (_settingsFaceFront != null)
                _settingsFaceFront.interactable = canRotate;
            if (_settingsUmbrellaToggle != null)
                _settingsUmbrellaToggle.interactable = canDress;
            if (_settingsAutoSpinLabel != null)
                _settingsAutoSpinLabel.text = canRotate && autoSpin ? "开启中" : "已关闭";
            if (_settingsUmbrellaLabel != null)
                _settingsUmbrellaLabel.text = umbrellaVisible ? "已显示" : "已隐藏";
            if (_settingsSaveModeHint != null)
                _settingsSaveModeHint.text = saveModeHint;
        }

        public void ShowRadialMenu(Vector2 screenPoint)
        {
            if (_radialMenu == null)
                return;

            BindHoverTooltips();
            HideCompactMenu();
            HideAllSubPanels();
            HideTooltip();

            if (_menuBackdrop != null)
                _menuBackdrop.gameObject.SetActive(true);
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

        internal void ShowCompactMenu(Vector2 screenPoint, string title, string description, IReadOnlyList<PetMenuItem> items,
            Sprite avatar, Rect petScreenBounds)
        {
            if (_compactMenuPrefab == null || _menuBackdrop == null)
                return;

            CloseAllMenus();
            if (_compactMenu == null)
                _compactMenu = Instantiate(_compactMenuPrefab, _menuBackdrop.transform.parent);
            _compactMenu.transform.SetAsLastSibling();
            _menuBackdrop.gameObject.SetActive(true);
            _compactMenu.Show(screenPoint, title, description, items,
                _presentationStyle == PetFormUiStyle.Radial, avatar, petScreenBounds, HideCompactMenu);
        }

        private void HideCompactMenu()
        {
            if (_compactMenu != null)
                _compactMenu.gameObject.SetActive(false);
            SyncBackdrop();
        }

        public void SetRadialMenuAvailability(bool actions, bool speech, bool growth, bool settings, bool rotation, bool outfit)
        {
            SetPanelButtonVisible(_mainActionWedge, actions);
            SetPanelButtonVisible(_mainEditWedge, actions);
            SetPanelButtonVisible(_mainDialogueWedge, speech);
            SetPanelButtonVisible(_mainOutfitWedge, growth);
            SetPanelButtonVisible(_mainSettingsWedge, settings);
            SetPanelButtonVisible(_mainRotateWedge, rotation);
            SetPanelButtonVisible(_mainUmbrellaWedge, outfit);
        }

        private static void SetPanelButtonVisible(Button button, bool visible)
        {
            if (button != null)
                button.gameObject.SetActive(visible);
        }

        public void SetRadialLevel(bool showActionSubWheel)
        {
            HideTooltip();
            if (_radialMainWheel != null)
                _radialMainWheel.SetActive(!showActionSubWheel);
            if (_radialActionWheel != null)
                _radialActionWheel.SetActive(showActionSubWheel);

            var wheel = showActionSubWheel ? _radialActionWheel : _radialMainWheel;
            if (IsRadialVisible && wheel != null)
                FocusRadialWheel(wheel, showActionSubWheel ? null : _mainActionWedge);
        }

        private void FocusRadialWheel(GameObject wheel, Button preferred)
        {
            var available = new List<Button>(wheel.GetComponentsInChildren<Button>());
            available.RemoveAll(button => !button.IsActive() || !button.IsInteractable());
            available.Sort((left, right) => ClockwiseAngle(left).CompareTo(ClockwiseAngle(right)));
            for (int i = 0; i < available.Count; i++)
            {
                var prev = available[(i + available.Count - 1) % available.Count];
                var next = available[(i + 1) % available.Count];
                available[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = prev,
                    selectOnLeft = prev,
                    selectOnDown = next,
                    selectOnRight = next
                };
            }

            FocusMenu(wheel.transform, available.Contains(preferred) ? preferred :
                available.Count > 0 ? available[0] : null);
        }

        private static float ClockwiseAngle(Button button) => Mathf.Repeat(-button.transform.localEulerAngles.z, 360f);

        private void FocusMenu(Transform root, Button next)
        {
            var events = EventSystem.current;
            if (events == null)
                return;

            if (_menuFocusRoot == null)
                _previousMenuSelection = events.currentSelectedGameObject;
            _menuFocusRoot = root;
            events.SetSelectedGameObject(next != null ? next.gameObject : null);
        }

        private void RestoreMenuFocus()
        {
            var root = _menuFocusRoot;
            var previous = _previousMenuSelection;
            _menuFocusRoot = null;
            _previousMenuSelection = null;
            var events = EventSystem.current;
            if (root == null || events == null)
                return;

            var current = events.currentSelectedGameObject;
            if (current == null || current.transform.IsChildOf(root))
                events.SetSelectedGameObject(previous != null && previous.activeInHierarchy ? previous : null);
        }

        public void HideRadialMenu()
        {
            HideTooltip();
            if (_radialMenu != null)
                _radialMenu.gameObject.SetActive(false);
            SyncBackdrop();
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
            {
                _radialEditorPanel.SetActive(true);
                FocusMenu(_radialEditorPanel.transform, _editorClose);
            }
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
            {
                _outfitPanel.SetActive(true);
                FocusMenu(_outfitPanel.transform, _outfitClose);
            }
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
            {
                _settingsPanel.SetActive(true);
                FocusMenu(_settingsPanel.transform, _settingsClose);
            }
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
            HideCompactMenu();
            if (_radialMenu != null) _radialMenu.gameObject.SetActive(false);
            if (_radialEditorPanel != null) _radialEditorPanel.SetActive(false);
            if (_outfitPanel != null) _outfitPanel.SetActive(false);
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            SyncBackdrop();
        }

        private void SyncBackdrop()
        {
            if (IsRadialVisible || IsCompactMenuVisible || IsAnySubPanelVisible)
                return;
            if (_menuBackdrop != null)
                _menuBackdrop.gameObject.SetActive(false);
            RestoreMenuFocus();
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
            if (suppressed)
                CloseAllMenus();
            var cg = GetComponent<CanvasGroup>();
            if (cg == null)
                cg = gameObject.AddComponent<CanvasGroup>();

            cg.alpha = suppressed ? 0f : 1f;
            cg.interactable = !suppressed;
            cg.blocksRaycasts = !suppressed;
        }
    }
}
