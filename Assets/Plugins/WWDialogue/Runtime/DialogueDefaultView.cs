using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace WWDialogue
{
    /// <summary>
    /// Built-in UI Toolkit presentation view supporting DialogueBox, Thought, and BarkSubtitle out of the box.
    /// Automatically registers with DialogueSceneController as an IDialoguePresentationView.
    /// </summary>
    [AddComponentMenu("WWDialogue/Default Dialogue View")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class DialogueDefaultView : MonoBehaviour, IDialoguePresentationView
    {
        private const string ResourcePath = "WWDialogue/";
        private static readonly string[] CjkFonts =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "PingFang SC",
            "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Zen Hei"
        };

        [SerializeField, Tooltip("Defaults to the Dialogue Scene Controller on this GameObject or in the scene.")]
        private DialogueSceneController _controller;
        [SerializeField, Tooltip("Optional. Uses the UI Document's panel or creates a runtime panel when left empty.")]
        private PanelSettings _panelSettings;
        [SerializeField, Tooltip("Optional. Assign a font that covers the languages in your dialogue.")]
        private Font _font;
        [SerializeField] private bool _handleDialogueBox = true;
        [SerializeField] private bool _handleThought = true;
        [SerializeField] private bool _handleBarkSubtitle = true;
        [SerializeField, Min(1)] private float _charactersPerSecond = 38f;
        [SerializeField, Min(0.02f)] private float _fastForwardInterval = 0.12f;
        [SerializeField, Tooltip("Use L for the log and Ctrl for fast-forward with the legacy Input Manager.")]
        private bool _useBuiltInShortcuts = true;

        private UIDocument _document;
        private PanelSettings _originalSettings;
        private PanelSettings _activeSettings;
        private PanelSettings _runtimeSettings;
        private FontAsset _runtimeFont;
        private VisualElement _layer;
        private VisualElement _card;
        private Label _speaker;
        private Label _text;
        private ScrollView _body;
        private VisualElement _buttonsRow;
        private Button _next;
        private Button _close;
        private Button _openLog;
        private VisualElement _log;
        private ScrollView _logList;
        private Button _logClose;
        private IReadOnlyList<DialogueHistoryEntry> _drawnHistory;
        private DialogueHistoryEntry _drawnHistoryTail;
        private int _drawnHistoryCount = -1;
        private DialogueLineContext _currentContext;
        private bool _hasActiveContext;
        private string _fullText;
        private int[] _elementStarts = Array.Empty<int>();
        private int _visibleElements;
        private float _typingTime;
        private bool _recordedLine;
        private bool _externalFastForward;
        private bool _legacyFastForward;
        private float _fastForwardWait;
        private bool _useChineseLabels;

        public VisualElement Root => _layer;
        public bool IsVisible => _card != null && _card.style.display.value == DisplayStyle.Flex;
        public bool IsTyping => IsVisible && _visibleElements < _elementStarts.Length;
        public bool IsLogOpen { get; private set; }

        private void Reset() => _controller = GetComponent<DialogueSceneController>();

        private void OnEnable()
        {
            if (!_controller)
                _controller = GetComponent<DialogueSceneController>();
            if (!_controller)
                _controller = FindAnyObjectByType<DialogueSceneController>();
            if (!_controller)
            {
                Debug.LogWarning("DialogueDefaultView requires a DialogueSceneController in the scene.", this);
                return;
            }

            _document = GetComponent<UIDocument>();
            if (_document.rootVisualElement == null)
                return;

            ConfigurePanel();
            BuildView();
            _controller.RegisterView(this);
        }

        private void OnDisable()
        {
            if (_controller)
                _controller.UnregisterView(this);

            if (_layer != null)
            {
                _next.clicked -= ContinueFromButton;
                _close.clicked -= Close;
                _openLog.clicked -= ToggleLog;
                _logClose.clicked -= ToggleLog;
                _layer.UnregisterCallback<GeometryChangedEvent>(ResizeBody);
                _text.UnregisterCallback<GeometryChangedEvent>(ResizeBody);
                _card.UnregisterCallback<ClickEvent>(OnCardClicked);
                _layer.RemoveFromHierarchy();
            }

            _layer = null;
            _card = null;
            _speaker = null;
            _text = null;
            _body = null;
            _buttonsRow = null;
            _next = null;
            _close = null;
            _openLog = null;
            _log = null;
            _logList = null;
            _logClose = null;
            _drawnHistory = null;
            _drawnHistoryTail = null;
            _drawnHistoryCount = -1;
            _hasActiveContext = false;
            IsLogOpen = false;
            _externalFastForward = false;
            _legacyFastForward = false;
            ResetFastForwardWait();

            if (_document && !_document.parentUI && _document.panelSettings == _activeSettings &&
                _activeSettings != _originalSettings)
                _document.panelSettings = _originalSettings;

            if (_runtimeSettings) Destroy(_runtimeSettings);
            if (_runtimeFont) Destroy(_runtimeFont);
            _document = null;
            _originalSettings = null;
            _activeSettings = null;
            _runtimeSettings = null;
            _runtimeFont = null;
        }

        public bool Supports(DialoguePresentationStyle style, string customStyleKey)
        {
            return style switch
            {
                DialoguePresentationStyle.DialogueBox => _handleDialogueBox,
                DialoguePresentationStyle.Thought => _handleThought,
                DialoguePresentationStyle.BarkSubtitle => _handleBarkSubtitle,
                _ => false
            };
        }

        public void ShowLine(DialogueLineContext context)
        {
            if (_card == null || context.Line == null)
                return;

            _currentContext = context;
            _hasActiveContext = true;

            ApplyStyleClasses(context.EffectiveStyle, context.AutoAdvance);

            _card.style.display = DisplayStyle.Flex;
            _layer.style.display = DisplayStyle.Flex;

            _fullText = context.Line.Text ?? string.Empty;
            _elementStarts = ParseTextElements(_fullText);
            _visibleElements = context.EffectiveStyle == DialoguePresentationStyle.BarkSubtitle ? _elementStarts.Length : 0;
            _typingTime = 0f;
            _recordedLine = false;
            ResetFastForwardWait();
            _body.style.height = context.EffectiveStyle == DialoguePresentationStyle.BarkSubtitle ? StyleKeyword.Auto : 54;
            _body.scrollOffset = Vector2.zero;

            var speaker = context.Line.Speaker;
            bool showSpeaker = speaker != null;
            _speaker.style.display = showSpeaker ? DisplayStyle.Flex : DisplayStyle.None;
            if (showSpeaker)
            {
                _speaker.text = string.IsNullOrWhiteSpace(speaker.DisplayName) ? speaker.name : speaker.DisplayName;
                _speaker.style.color = speaker.AccentColor;
            }

            DrawCurrentText();
            if (!IsLogOpen && !IsTyping)
                RecordCurrentLine();
        }

        public void Hide()
        {
            _hasActiveContext = false;
            _fullText = null;
            _elementStarts = Array.Empty<int>();
            if (_card != null)
                _card.style.display = DisplayStyle.None;
            if (_layer != null)
                _layer.style.display = IsLogOpen ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public bool TryContinue()
        {
            if (!IsVisible || IsLogOpen)
                return false;

            if (IsTyping)
            {
                FinishTyping();
                return true;
            }

            return false;
        }

        private void ApplyStyleClasses(DialoguePresentationStyle style, bool autoAdvance)
        {
            _layer.EnableInClassList("ww-style-thought", style == DialoguePresentationStyle.Thought);
            _layer.EnableInClassList("ww-style-bark", style == DialoguePresentationStyle.BarkSubtitle);
            _card.EnableInClassList("ww-dialogue-card--thought", style == DialoguePresentationStyle.Thought);
            _card.EnableInClassList("ww-dialogue-card--bark", style == DialoguePresentationStyle.BarkSubtitle);

            bool isBark = style == DialoguePresentationStyle.BarkSubtitle;
            _card.pickingMode = isBark ? PickingMode.Ignore : PickingMode.Position;
            _buttonsRow.style.display = isBark && autoAdvance ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void ConfigurePanel()
        {
            if (_document.parentUI)
                return;

            _originalSettings = _document.panelSettings;
            _activeSettings = _panelSettings ? _panelSettings : _originalSettings;
            if (!_activeSettings)
            {
                _runtimeSettings = ScriptableObject.CreateInstance<PanelSettings>();
                _runtimeSettings.name = "WWDialogue Panel";
                _runtimeSettings.hideFlags = HideFlags.DontSave;
                _runtimeSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ResourcePath + "DialogueDefaultTheme");
                _runtimeSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _runtimeSettings.referenceResolution = new Vector2Int(1280, 720);
                _runtimeSettings.screenMatchMode = PanelScreenMatchMode.Expand;
                _runtimeSettings.sortingOrder = 60;
                _activeSettings = _runtimeSettings;
            }

            _document.panelSettings = _activeSettings;
        }

        private void BuildView()
        {
            _layer = new VisualElement { name = "ww-dialogue-view", pickingMode = PickingMode.Ignore };
            _layer.AddToClassList("ww-dialogue-layer");
            _layer.style.display = DisplayStyle.None;
            var style = Resources.Load<StyleSheet>(ResourcePath + "DialogueDefaultView");
            if (style)
                _layer.styleSheets.Add(style);

            _runtimeFont = CreateFont();
            _useChineseLabels = _runtimeFont && _runtimeFont.HasCharacter('下', false, true);
            if (_runtimeFont)
            {
                _runtimeFont.hideFlags = HideFlags.DontSave;
                _layer.style.unityFontDefinition = FontDefinition.FromSDFFont(_runtimeFont);
            }

            _card = new VisualElement { name = "ww-dialogue-card" };
            _card.AddToClassList("ww-dialogue-card");
            _layer.Add(_card);

            _speaker = new Label { name = "ww-dialogue-speaker", enableRichText = false };
            _speaker.AddToClassList("ww-dialogue-speaker");
            _card.Add(_speaker);

            _body = new ScrollView(ScrollViewMode.Vertical)
            {
                name = "ww-dialogue-scroll",
                verticalScrollerVisibility = ScrollerVisibility.Auto,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            _body.AddToClassList("ww-dialogue-scroll");
            _card.Add(_body);

            _text = new Label { name = "ww-dialogue-text", enableRichText = true, pickingMode = PickingMode.Position };
            _text.AddToClassList("ww-dialogue-text");
            _card.RegisterCallback<ClickEvent>(OnCardClicked);
            _body.Add(_text);

            _buttonsRow = new VisualElement();
            _buttonsRow.AddToClassList("ww-dialogue-buttons");
            _close = new Button(Close) { name = "ww-dialogue-close", text = _useChineseLabels ? "关闭" : "Close" };
            _openLog = new Button(ToggleLog) { name = "ww-dialogue-open-log", text = _useChineseLabels ? "日志" : "Log" };
            _next = new Button(ContinueFromButton) { name = "ww-dialogue-next" };
            _close.AddToClassList("ww-dialogue-button");
            _openLog.AddToClassList("ww-dialogue-button");
            _next.AddToClassList("ww-dialogue-button");
            _next.AddToClassList("ww-dialogue-next");
            _buttonsRow.Add(_openLog);
            _buttonsRow.Add(_close);
            _buttonsRow.Add(_next);
            _card.Add(_buttonsRow);
            BuildLog();

            _layer.RegisterCallback<GeometryChangedEvent>(ResizeBody);
            _text.RegisterCallback<GeometryChangedEvent>(ResizeBody);
            _document.rootVisualElement.Add(_layer);
        }

        private void BuildLog()
        {
            _log = new VisualElement { name = "ww-dialogue-log" };
            _log.AddToClassList("ww-dialogue-log-overlay");
            _log.style.display = DisplayStyle.None;
            var panel = new VisualElement();
            panel.AddToClassList("ww-dialogue-card");
            panel.AddToClassList("ww-dialogue-log-card");
            _log.Add(panel);

            var header = new VisualElement();
            header.AddToClassList("ww-dialogue-log-header");
            var title = new Label(_useChineseLabels ? "对话日志" : "Dialogue Log");
            title.AddToClassList("ww-dialogue-log-title");
            header.Add(title);
            _logClose = new Button(ToggleLog) { name = "ww-dialogue-log-close", text = _useChineseLabels ? "关闭" : "Close" };
            _logClose.AddToClassList("ww-dialogue-button");
            header.Add(_logClose);
            panel.Add(header);

            _logList = new ScrollView(ScrollViewMode.Vertical)
            {
                name = "ww-dialogue-log-list",
                verticalScrollerVisibility = ScrollerVisibility.Auto,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            _logList.AddToClassList("ww-dialogue-log-list");
            panel.Add(_logList);
            _layer.Add(_log);
        }

        private FontAsset CreateFont()
        {
            if (_font)
            {
                var font = FontAsset.CreateFontAsset(_font);
                if (font) return font;
            }

#if !UNITY_WEBGL || UNITY_EDITOR
            var installed = Font.GetOSInstalledFontNames();
            foreach (var family in CjkFonts)
            {
                if (!Array.Exists(installed, name => string.Equals(name, family, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var font = FontAsset.CreateFontAsset(family, null, 48);
                if (font) return font;
            }
#endif
            return null;
        }

        private void ResizeBody(GeometryChangedEvent _)
        {
            if (_hasActiveContext && _currentContext.EffectiveStyle == DialoguePresentationStyle.BarkSubtitle)
                return;

            float availableHeight = _layer.layout.height;
            float textHeight = _text.layout.height;
            if (!(availableHeight > 0) || !(textHeight > 0))
                return;

            float limit = Mathf.Clamp(availableHeight * 0.28f, 54, 205);
            _body.style.height = Mathf.Clamp(textHeight + 8, 54, limit);
        }

        private void LateUpdate()
        {
            if (_layer == null)
                return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (_useBuiltInShortcuts && Input.GetKeyDown(KeyCode.L))
                ToggleLog();
            var held = _useBuiltInShortcuts && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
            if (_legacyFastForward != held)
            {
                _legacyFastForward = held;
                ResetFastForwardWait();
            }
#endif

            if (IsLogOpen)
            {
                DrawLogIfChanged();
                return;
            }

            if (!IsVisible)
                return;

            float elapsed = Time.unscaledDeltaTime;
            if (_legacyFastForward || _externalFastForward)
            {
                if (IsTyping)
                {
                    FinishTyping();
                    ResetFastForwardWait();
                }
                else
                {
                    _fastForwardWait -= elapsed;
                    if (_fastForwardWait <= 0f)
                        Continue();
                }
                return;
            }

            if (!IsTyping)
                return;

            _typingTime += elapsed * Mathf.Max(1f, _charactersPerSecond);
            int count = Mathf.FloorToInt(_typingTime);
            if (count <= 0)
                return;

            _typingTime -= count;
            _visibleElements = Mathf.Min(_elementStarts.Length, _visibleElements + count);
            DrawCurrentText();
            if (!IsTyping)
                RecordCurrentLine();
        }

        public bool Continue()
        {
            if (!IsVisible || IsLogOpen || !_controller || !_controller.IsPresenting)
                return false;

            if (IsTyping)
            {
                FinishTyping();
                return true;
            }

            return _controller.Advance();
        }

        public void SetFastForward(bool enabled)
        {
            if (_externalFastForward == enabled)
                return;

            _externalFastForward = enabled;
            ResetFastForwardWait();
        }

        public void ToggleLog()
        {
            if (_log == null)
                return;

            IsLogOpen = !IsLogOpen;
            _log.style.display = IsLogOpen ? DisplayStyle.Flex : DisplayStyle.None;
            _layer.style.display = IsLogOpen || IsVisible ? DisplayStyle.Flex : DisplayStyle.None;
            _card.SetEnabled(!IsLogOpen);
            ResetFastForwardWait();
            if (IsLogOpen)
            {
                DrawLogIfChanged();
                _logList.scrollOffset = Vector2.zero;
                _logClose.Focus();
            }
            else if (IsVisible && !IsTyping)
            {
                RecordCurrentLine();
            }
        }

        private void DrawLogIfChanged()
        {
            var history = _controller?.Service?.History;
            int count = history?.Count ?? 0;
            var tail = count > 0 ? history[count - 1] : null;
            if (ReferenceEquals(history, _drawnHistory) && count == _drawnHistoryCount &&
                ReferenceEquals(tail, _drawnHistoryTail))
                return;

            _drawnHistory = history;
            _drawnHistoryCount = count;
            _drawnHistoryTail = tail;
            _logList.Clear();
            if (count == 0)
            {
                var empty = new Label(_useChineseLabels ? "暂无对话日志" : "No dialogue recorded yet.");
                empty.AddToClassList("ww-dialogue-log-empty");
                _logList.Add(empty);
                return;
            }

            foreach (var entry in history)
            {
                var row = new VisualElement();
                row.AddToClassList("ww-dialogue-log-row");
                var name = new Label(string.IsNullOrWhiteSpace(entry.SpeakerName)
                    ? (_useChineseLabels ? "旁白" : "Narrator")
                    : entry.SpeakerName) { enableRichText = false };
                name.AddToClassList("ww-dialogue-log-speaker");
                var text = new Label(entry.Text) { enableRichText = true };
                text.AddToClassList("ww-dialogue-text");
                row.Add(name);
                row.Add(text);
                _logList.Add(row);
            }
        }

        private static int[] ParseTextElements(string text)
        {
            if (string.IsNullOrEmpty(text))
                return Array.Empty<int>();

            var starts = StringInfo.ParseCombiningCharacters(text);
            int count = 0;
            int regionalIndicators = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                int index = starts[i];
                int end = i + 1 < starts.Length ? starts[i + 1] : text.Length;
                int codePoint = char.IsSurrogatePair(text, index) ? char.ConvertToUtf32(text, index) : text[index];
                bool regional = codePoint >= 0x1f1e6 && codePoint <= 0x1f1ff;
                bool joinsPrevious = index > 0 && ((text[index - 1] == '\r' && codePoint == '\n') ||
                    codePoint == 0x200d || text[index - 1] == '\u200d' ||
                    (codePoint >= 0x1f3fb && codePoint <= 0x1f3ff) ||
                    (codePoint >= 0xe0020 && codePoint <= 0xe007f) ||
                    (regional && regionalIndicators % 2 != 0));
                if (!joinsPrevious)
                    starts[count++] = index;

                regionalIndicators = regional ? regionalIndicators + (end - index) / 2 : 0;
            }

            if (count != starts.Length)
                Array.Resize(ref starts, count);
            return starts;
        }

        private void DrawCurrentText()
        {
            if (IsTyping)
            {
                _text.text = _fullText.Substring(0, _elementStarts[_visibleElements]);
                _next.text = _useChineseLabels ? "显示全文" : "Show line";
                return;
            }

            _text.text = _fullText;
            bool isLastLine = !_hasActiveContext || !_currentContext.HasMoreLines;
            _next.text = _useChineseLabels ? (isLastLine ? "结束" : "下一句") : (isLastLine ? "Finish" : "Next");
        }

        private void FinishTyping()
        {
            _visibleElements = _elementStarts.Length;
            DrawCurrentText();
            RecordCurrentLine();
        }

        private void RecordCurrentLine()
        {
            var service = _controller?.Service;
            if (_recordedLine || service == null || !service.IsPlaying)
                return;

            _recordedLine = true;
            service.MarkCurrentLineDisplayed();
        }

        private void ResetFastForwardWait() => _fastForwardWait = Mathf.Max(0.02f, _fastForwardInterval);
        private void ContinueFromButton() => Continue();

        private void OnCardClicked(ClickEvent evt)
        {
            if (evt.button != 0)
                return;

            for (var element = evt.target as VisualElement; element != null && element != _card; element = element.parent)
            {
                if (element is Button or Scroller)
                    return;
            }

            if (Continue())
                evt.StopPropagation();
        }

        private void Close()
        {
            if (IsVisible && !IsLogOpen && _controller)
                _controller.Cancel();
        }
    }
}
