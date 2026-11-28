using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    /// <summary>
    /// Minimal Windows Notepad-style text editor View (Prefab-driven, loaded via UIManager).
    /// Supports native mouse caret placement & drag-selection, copy/cut/paste/delete,
    /// right-click edit menu, top font-size controls, edge/corner resizing (proportional on corners),
    /// consistent non-dimming white canvas, Ctrl+S save, and an unsaved-changes confirmation dialog.
    /// </summary>
    public sealed class TextEditorView : DesktopWindowView
    {
        private sealed class InputRightClickHandler : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
        {
            public TextEditorView Owner;

            public void OnPointerEnter(PointerEventData eventData)
            {
                if (Owner != null && !Owner.IsSaveConfirmOpen)
                    DesktopCursorService.Current?.SetCursor(this, DesktopCursorKind.TextIBeam, DesktopCursorService.PriorityTextHover);
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                DesktopCursorService.Current?.ClearCursor(this);
            }

            private void OnDisable()
            {
                DesktopCursorService.Current?.ClearCursor(this);
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Right && Owner != null)
                    Owner.NotifyTextRightClicked(eventData.position);
            }
        }

        private static readonly float[] FontSizeSteps = { 14f, 16f, 18f, 20f, 22f, 24f, 28f, 32f, 36f };
        private static readonly System.Reflection.FieldInfo DoubleClickDelayField =
            typeof(TMP_InputField).GetField("m_DoubleClickDelay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        [Header("Minimal Title")]
        [SerializeField] private TMP_Text _title;

        [Header("Minimal Font Size Bar")]
        [SerializeField] private Button _fontDecreaseButton;
        [SerializeField] private Button _fontIncreaseButton;
        [SerializeField] private TMP_Text _fontSizeLabel;

        [Header("Editor Body")]
        [SerializeField] private TMP_InputField _inputField;

        [Header("Unsaved Changes Confirmation Dialog")]
        [SerializeField] private GameObject _saveConfirmOverlay;
        [SerializeField] private TMP_Text _saveConfirmMessage;
        [SerializeField] private Button _saveConfirmSaveButton;
        [SerializeField] private Button _saveConfirmDiscardButton;
        [SerializeField] private Button _saveConfirmCancelButton;

        private Vector2 _initialWindowSize;
        private string _savedText = string.Empty;
        private string _fileName = string.Empty;
        private int _fontSizeIndex = 3; // 20pt default
        private bool _isDirty;
        private bool _suppressChangeNotify;
        private bool _handlersBound;

        public bool IsDirty => _isDirty;
        public string CurrentText => _inputField != null ? (_inputField.text ?? string.Empty) : string.Empty;
        public bool IsSaveConfirmOpen => _saveConfirmOverlay != null && _saveConfirmOverlay.activeSelf;

        public Button SaveConfirmSaveButton => _saveConfirmSaveButton;
        public Button SaveConfirmDiscardButton => _saveConfirmDiscardButton;
        public Button SaveConfirmCancelButton => _saveConfirmCancelButton;

        public event Action SaveShortcutPressed;
        public event Action<Vector2> TextAreaRightClicked;
        public event Action CharacterTyped;

        public override void OnInitializeView()
        {
            base.OnInitializeView();
            _initialWindowSize = RectTransform.sizeDelta;
            EnsureInputConfigured();
        }

        public void EnsureInputConfigured()
        {
            if (_inputField == null)
                return;

            // Keep pure white background identical regardless of focus/hover/press state
            _inputField.transition = Selectable.Transition.None;
            if (_inputField.targetGraphic != null)
                _inputField.targetGraphic.color = Color.white;

            _inputField.lineType = TMP_InputField.LineType.MultiLineNewline;
            _inputField.onFocusSelectAll = false;
            _inputField.resetOnDeActivation = false;
            _inputField.restoreOriginalTextOnEscape = false;
            _inputField.richText = false;
            _inputField.customCaretColor = true;
            _inputField.caretColor = new Color(0.09f, 0.11f, 0.15f, 1f);
            _inputField.caretWidth = 2;
            _inputField.caretBlinkRate = 0.85f;
            _inputField.selectionColor = new Color(0.20f, 0.56f, 0.94f, 0.38f);

            // Disable TMP's 0.5s double-click whole-word (whole Chinese sentence) auto-selection
            // so clicking strictly sets the caret and drag-selection strictly spans start -> end.
            DoubleClickDelayField?.SetValue(_inputField, -1f);

            if (_inputField.textComponent != null)
            {
                _inputField.textComponent.raycastTarget = false;
                _inputField.textComponent.richText = false;
            }

            SanitizeCaretRaycasts();

            if (!_handlersBound)
            {
                _handlersBound = true;
                var rightClick = _inputField.gameObject.GetComponent<InputRightClickHandler>()
                    ?? _inputField.gameObject.AddComponent<InputRightClickHandler>();
                rightClick.Owner = this;
                _inputField.onValueChanged.AddListener(OnInputValueChanged);

                if (_fontDecreaseButton != null)
                    _fontDecreaseButton.onClick.AddListener(DecreaseFontSize);
                if (_fontIncreaseButton != null)
                    _fontIncreaseButton.onClick.AddListener(IncreaseFontSize);
            }

            ApplyFontSize(_fontSizeIndex);
        }

        public void ResetEditorWindowSize()
        {
            if (_initialWindowSize.x > 100f && _initialWindowSize.y > 100f)
                RectTransform.sizeDelta = _initialWindowSize;
        }

        public void BindFile(string fileName, string content)
        {
            EnsureInputConfigured();
            HideSaveConfirmDialog();

            _fileName = fileName ?? string.Empty;
            _savedText = content ?? string.Empty;
            _isDirty = false;

            _suppressChangeNotify = true;
            if (_inputField != null)
            {
                _inputField.SetTextWithoutNotify(_savedText);
                _inputField.ForceLabelUpdate();
            }
            _suppressChangeNotify = false;

            RefreshTitle();
            FocusAtEndAsync().Forget();
        }

        public void UpdateFileName(string fileName)
        {
            _fileName = fileName ?? string.Empty;
            RefreshTitle();
        }

        public void MarkSaved(string savedText)
        {
            _savedText = savedText ?? string.Empty;
            _isDirty = !string.Equals(CurrentText, _savedText, StringComparison.Ordinal);
            RefreshTitle();
        }

        public void IncreaseFontSize() => ApplyFontSize(_fontSizeIndex + 1);
        public void DecreaseFontSize() => ApplyFontSize(_fontSizeIndex - 1);

        public void ApplyFontSize(int index)
        {
            _fontSizeIndex = Mathf.Clamp(index, 0, FontSizeSteps.Length - 1);
            float size = FontSizeSteps[_fontSizeIndex];

            if (_inputField != null)
            {
                _inputField.pointSize = size;
                if (_inputField.textComponent != null)
                    _inputField.textComponent.fontSize = size;
                _inputField.ForceLabelUpdate();
            }

            if (_fontSizeLabel != null)
                _fontSizeLabel.text = $"{Mathf.RoundToInt(size)}";
            if (_fontDecreaseButton != null)
                _fontDecreaseButton.interactable = _fontSizeIndex > 0;
            if (_fontIncreaseButton != null)
                _fontIncreaseButton.interactable = _fontSizeIndex < FontSizeSteps.Length - 1;
        }

        public void ShowSaveConfirmDialog()
        {
            if (_inputField != null)
            {
                var hover = _inputField.GetComponent<InputRightClickHandler>();
                if (hover != null)
                    DesktopCursorService.Current?.ClearCursor(hover);
            }

            if (_saveConfirmMessage != null)
                _saveConfirmMessage.text = $"是否将更改保存到「{_fileName}」？";
            if (_saveConfirmOverlay != null)
            {
                _saveConfirmOverlay.SetActive(true);
                _saveConfirmOverlay.transform.SetAsLastSibling();
            }
        }

        public void HideSaveConfirmDialog()
        {
            if (_saveConfirmOverlay != null)
                _saveConfirmOverlay.SetActive(false);
        }

        public bool HasSelection()
        {
            GetSelectionRange(out int start, out int end);
            return end > start;
        }

        public void CopySelection()
        {
            if (_inputField == null) return;
            GetSelectionRange(out int start, out int end);
            if (end > start)
                GUIUtility.systemCopyBuffer = CurrentText.Substring(start, end - start);
            RefocusKeepSelection(start, end);
        }

        public void CutSelection()
        {
            if (_inputField == null) return;
            GetSelectionRange(out int start, out int end);
            if (end <= start) return;
            GUIUtility.systemCopyBuffer = CurrentText.Substring(start, end - start);
            DeleteSelection();
        }

        public void PasteClipboard()
        {
            if (_inputField == null) return;
            string clip = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(clip)) return;
            clip = clip.Replace("\r\n", "\n").Replace('\r', '\n');

            string current = CurrentText;
            GetSelectionRange(out int start, out int end);
            string next = current.Substring(0, start) + clip + current.Substring(end);
            ApplyProgrammaticEdit(next, start + clip.Length);
        }

        public void DeleteSelection()
        {
            if (_inputField == null) return;
            string current = CurrentText;
            GetSelectionRange(out int start, out int end);
            if (end > start)
            {
                string next = current.Substring(0, start) + current.Substring(end);
                ApplyProgrammaticEdit(next, start);
            }
            else if (start < current.Length)
            {
                string next = current.Substring(0, start) + current.Substring(start + 1);
                ApplyProgrammaticEdit(next, start);
            }
        }

        public void SelectAllText()
        {
            if (_inputField == null) return;
            int len = CurrentText.Length;
            _inputField.ActivateInputField();
            _inputField.selectionStringAnchorPosition = 0;
            _inputField.selectionStringFocusPosition = len;
            _inputField.stringPosition = len;
            _inputField.ForceLabelUpdate();
        }

        private void SanitizeCaretRaycasts()
        {
            if (_inputField == null || _inputField.textViewport == null)
                return;

            // Ensure TMP_SelectionCaret never blocks raycasts or carries an event-swallowing relay
            foreach (var caret in _inputField.textViewport.GetComponentsInChildren<TMP_SelectionCaret>(true))
            {
                caret.raycastTarget = false;
                var relays = caret.GetComponents<MonoBehaviour>();
                for (int i = 0; i < relays.Length; i++)
                {
                    if (relays[i] != null && relays[i].GetType().Name == "UIWindowFocusRelay")
                        Destroy(relays[i]);
                }
            }
        }

        private void NotifyTextRightClicked(Vector2 screenPos)
        {
            if (IsSaveConfirmOpen)
                return;
            TextAreaRightClicked?.Invoke(screenPos);
        }

        private void OnInputValueChanged(string newText)
        {
            if (_suppressChangeNotify)
                return;

            CharacterTyped?.Invoke();
            bool dirty = !string.Equals(newText ?? string.Empty, _savedText, StringComparison.Ordinal);
            if (dirty != _isDirty)
            {
                _isDirty = dirty;
                RefreshTitle();
            }
        }

        private void RefreshTitle()
        {
            if (_title != null)
                _title.text = _isDirty ? $"*{_fileName}" : _fileName;
        }

        private void GetSelectionRange(out int start, out int end)
        {
            string current = CurrentText;
            int len = current.Length;
            if (_inputField == null)
            {
                start = end = 0;
                return;
            }
            int a = Mathf.Clamp(_inputField.selectionStringAnchorPosition, 0, len);
            int b = Mathf.Clamp(_inputField.selectionStringFocusPosition, 0, len);
            start = Mathf.Min(a, b);
            end = Mathf.Max(a, b);
        }

        private void RefocusKeepSelection(int start, int end)
        {
            if (_inputField == null) return;
            _inputField.ActivateInputField();
            _inputField.selectionStringAnchorPosition = start;
            _inputField.selectionStringFocusPosition = end;
            _inputField.stringPosition = end;
        }

        private void ApplyProgrammaticEdit(string nextText, int nextCaret)
        {
            if (_inputField == null) return;
            _inputField.text = nextText;
            _inputField.ActivateInputField();
            int clamped = Mathf.Clamp(nextCaret, 0, nextText.Length);
            _inputField.stringPosition = clamped;
            _inputField.selectionStringAnchorPosition = clamped;
            _inputField.selectionStringFocusPosition = clamped;
            _inputField.ForceLabelUpdate();
        }

        private async UniTaskVoid FocusAtEndAsync()
        {
            await UniTask.Yield();
            if (this == null || !gameObject.activeInHierarchy || _inputField == null || IsSaveConfirmOpen)
                return;

            SanitizeCaretRaycasts();
            _inputField.ActivateInputField();
            int end = CurrentText.Length;
            _inputField.stringPosition = end;
            _inputField.selectionStringAnchorPosition = end;
            _inputField.selectionStringFocusPosition = end;
            _inputField.ForceLabelUpdate();
        }

        private void Update()
        {
            if (_inputField == null || IsSaveConfirmOpen)
                return;

            var kb = Keyboard.current;
            if (kb != null && _inputField.isFocused)
            {
                bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
                if (ctrl && kb.sKey.wasPressedThisFrame)
                    SaveShortcutPressed?.Invoke();

                if (ctrl && Mouse.current != null)
                {
                    float scrollY = Mouse.current.scroll.ReadValue().y;
                    if (scrollY > 0.1f) IncreaseFontSize();
                    else if (scrollY < -0.1f) DecreaseFontSize();
                }
            }
        }
    }
}
