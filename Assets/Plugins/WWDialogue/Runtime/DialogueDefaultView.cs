using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace WWDialogue
{
    [AddComponentMenu("WWDialogue/Default Dialogue View")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class DialogueDefaultView : MonoBehaviour
    {
        private const string ResourcePath = "WWDialogue/";
        private static readonly string[] CjkFonts =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "PingFang SC",
            "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Zen Hei"
        };

        [SerializeField, Tooltip("Defaults to the Dialogue Scene Controller on this GameObject.")]
        private DialogueSceneController _controller;
        [SerializeField, Tooltip("Optional. Uses the UI Document's panel or creates a runtime panel when left empty.")]
        private PanelSettings _panelSettings;
        [SerializeField, Tooltip("Optional. Assign a font that covers the languages in your dialogue.")]
        private Font _font;
        [SerializeField, Min(1)] private float _charactersPerSecond = 36;
        [SerializeField, Min(0.02f)] private float _fastForwardInterval = 0.12f;
        [SerializeField, Tooltip("Use L for the log and either Ctrl key for fast-forward with the legacy Input Manager.")]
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
        private Button _next;
        private Button _close;
        private Button _openLog;
        private VisualElement _log;
        private ScrollView _logList;
        private Button _logClose;
        private IReadOnlyList<DialogueHistoryEntry> _drawnHistory;
        private DialogueHistoryEntry _drawnHistoryTail;
        private int _drawnHistoryCount = -1;
        private DialogueService _shownService;
        private DialogueLine _shownLine;
        private ulong _shownSession;
        private int _shownLineIndex;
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
            {
                Debug.LogWarning("Dialogue Default View requires a Dialogue Scene Controller reference.", this);
                return;
            }

            _document = GetComponent<UIDocument>();
            if (_document.rootVisualElement == null)
                return;

            ConfigurePanel();
            BuildView();
            _controller.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (_controller)
                _controller.Changed -= Refresh;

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
            _next = null;
            _close = null;
            _openLog = null;
            _log = null;
            _logList = null;
            _logClose = null;
            _drawnHistory = null;
            _drawnHistoryTail = null;
            _drawnHistoryCount = -1;
            IsLogOpen = false;
            _externalFastForward = false;
            _legacyFastForward = false;
            ResetFastForwardWait();

            if (_document && !_document.parentUI && _document.panelSettings == _activeSettings &&
                _activeSettings != _originalSettings)
                _document.panelSettings = _originalSettings;

            if (_runtimeSettings)
                Destroy(_runtimeSettings);
            if (_runtimeFont)
                Destroy(_runtimeFont);
            _document = null;
            _originalSettings = null;
            _activeSettings = null;
            _runtimeSettings = null;
            _runtimeFont = null;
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

            _text = new Label { name = "ww-dialogue-text", enableRichText = false, pickingMode = PickingMode.Position };
            _text.AddToClassList("ww-dialogue-text");
            _card.RegisterCallback<ClickEvent>(OnCardClicked);
            _body.Add(_text);

            var buttons = new VisualElement();
            buttons.AddToClassList("ww-dialogue-buttons");
            _close = new Button(Close) { name = "ww-dialogue-close", text = _useChineseLabels ? "关闭" : "Close" };
            _openLog = new Button(ToggleLog) { name = "ww-dialogue-open-log", text = _useChineseLabels ? "日志" : "Log" };
            _next = new Button(ContinueFromButton) { name = "ww-dialogue-next" };
            _close.AddToClassList("ww-dialogue-button");
            _openLog.AddToClassList("ww-dialogue-button");
            _next.AddToClassList("ww-dialogue-button");
            _next.AddToClassList("ww-dialogue-next");
            buttons.Add(_openLog);
            buttons.Add(_close);
            buttons.Add(_next);
            _card.Add(buttons);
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
            var title = new Label(_useChineseLabels ? "对话日志" : "Dialogue log");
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
                if (font)
                    return font;
            }

#if !UNITY_WEBGL || UNITY_EDITOR
            var installed = Font.GetOSInstalledFontNames();
            foreach (var family in CjkFonts)
            {
                if (!Array.Exists(installed, name => string.Equals(name, family, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var font = FontAsset.CreateFontAsset(family, null, 48);
                if (font)
                    return font;
            }
#endif
            return null;
        }

        private void ResizeBody(GeometryChangedEvent _)
        {
            float availableHeight = _layer.layout.height;
            float textHeight = _text.layout.height;
            if (!(availableHeight > 0) || !(textHeight > 0))
                return;

            float limit = Mathf.Clamp(availableHeight * 0.28f, 54, 205);
            _body.style.height = Mathf.Clamp(textHeight + 8, 54, limit);
        }

        private void Refresh()
        {
            var service = _controller.Service;
            var line = _controller.IsPresenting ? service?.CurrentLine : null;
            _card.style.display = line != null ? DisplayStyle.Flex : DisplayStyle.None;
            _layer.style.display = line != null || IsLogOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (line == null)
            {
                _shownLine = null;
                _shownService = null;
                _fullText = null;
                _elementStarts = Array.Empty<int>();
                return;
            }

            if (!IsSameLine(service, line))
            {
                _shownService = service;
                _shownLine = line;
                _shownSession = service.SessionVersion;
                _shownLineIndex = service.CurrentLineIndex;
                _fullText = line.Text ?? string.Empty;
                _elementStarts = ParseTextElements(_fullText);
                _visibleElements = 0;
                _typingTime = 0;
                _recordedLine = false;
                ResetFastForwardWait();
                _body.style.height = 54;
                _body.scrollOffset = Vector2.zero;
            }

            _speaker.text = DisplaySpeaker(line.Speaker ? line.Speaker.DisplayName : null);
            DrawCurrentText();
            if (!IsLogOpen && !IsTyping)
                RecordCurrentLine();
        }

        private bool IsSameLine(DialogueService service, DialogueLine line) =>
            ReferenceEquals(_shownService, service) && ReferenceEquals(_shownLine, line) &&
            _shownSession == service.SessionVersion && _shownLineIndex == service.CurrentLineIndex;

        private string DisplaySpeaker(string name) => string.IsNullOrWhiteSpace(name)
            ? (_useChineseLabels ? "旁白" : "Narrator") : name;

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
                    if (_fastForwardWait <= 0)
                        Continue();
                }
                return;
            }

            if (!IsTyping)
                return;

            _typingTime += elapsed * Mathf.Max(1, _charactersPerSecond);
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
            var history = _controller.Service?.History;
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
                var name = new Label(DisplaySpeaker(entry.SpeakerName)) { enableRichText = false };
                name.AddToClassList("ww-dialogue-log-speaker");
                var text = new Label(entry.Text) { enableRichText = false };
                text.AddToClassList("ww-dialogue-text");
                row.Add(name);
                row.Add(text);
                _logList.Add(row);
            }
        }

        private static int[] ParseTextElements(string text)
        {
            var starts = StringInfo.ParseCombiningCharacters(text);
            int count = 0;
            int regionalIndicators = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                int index = starts[i];
                int end = i + 1 < starts.Length ? starts[i + 1] : text.Length;
                int codePoint = char.IsSurrogatePair(text, index) ? char.ConvertToUtf32(text, index) : text[index];
                bool regional = codePoint >= 0x1f1e6 && codePoint <= 0x1f1ff;
                // Unity's legacy Unicode tables can split CRLF and common emoji sequences into multiple text elements.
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
            bool isLastLine = _shownLineIndex + 1 >= _shownService.ActiveEntry.Conversation.Lines.Count;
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
            var service = _controller.Service;
            if (_recordedLine || service == null || !service.IsPlaying || !IsSameLine(service, service.CurrentLine))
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
