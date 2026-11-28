using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WWChat
{
    /// <summary>
    /// Built-in Modern Dark-Glass UGUI Desktop Chat View for WWChat (2-column, zero UI Toolkit, zero procedural textures):
    /// - Left CHATS card sidebar (Direct & Group channels, unread red dots, auto-float, timestamps)
    /// - Right dark conversation pane (visible Scrollbar, reliable auto-scroll, history pagination,
    ///   image bubbles with "查看" + fullscreen lightbox + local PNG download, right-click "添加到表情",
    ///   emoji tray, and bottom input field supporting /reply & /replay to pop up reply choices).
    /// </summary>
    [AddComponentMenu("WWChat/Default Chat View (UGUI)")]
    [DisallowMultipleComponent]
    public sealed class ChatDefaultView : MonoBehaviour
    {
        [Header("Core Binding")]
        [SerializeField] private ChatController _controller;
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private bool _startVisible = true;
        [SerializeField] private int _sortingOrder = 55;

        [Header("Scrolling & History Pagination")]
        [SerializeField, Min(10)] private int _initialVisibleMessages = 50;
        [SerializeField, Min(10)] private int _loadMoreBatchSize = 30;
        [SerializeField, Min(1f)] private float _scrollSensitivity = 40f;

        [Header("Optional Modern UI Sprite Skin")]
        [SerializeField] private Sprite _windowBgSprite;
        [SerializeField] private Sprite _sidebarBgSprite;
        [SerializeField] private Sprite _cardItemSprite;
        [SerializeField] private Sprite _cardSelectedSprite;
        [SerializeField] private Sprite _bubbleLeftSprite;
        [SerializeField] private Sprite _bubbleRightSprite;
        [SerializeField] private Sprite _inputBgSprite;
        [SerializeField] private Sprite _buttonDarkSprite;
        [SerializeField] private Sprite _buttonBlueSprite;
        [SerializeField] private Sprite _popupBgSprite;
        [SerializeField] private Sprite _redDotSprite;

        private Canvas _ownedCanvas;
        private GameObject _windowRoot;
        private RectTransform _channelListContent;
        private TMP_Text _chatHeaderTitle;
        private TMP_Text _chatHeaderStatus;
        private ScrollRect _messageScrollRect;
        private RectTransform _messageListContent;
        private GameObject _replyPopupObj;
        private RectTransform _choicesContainer;
        private Button _emojiToggleBtn;
        private GameObject _stampTrayObj;
        private RectTransform _stampTrayContent;
        private TMP_InputField _inputField;
        private TMP_Text _inputPlaceholder;
        private GameObject _contextMenuBackdrop;
        private GameObject _lightboxBackdrop;
        private GameObject _toastObj;
        private TMP_Text _toastText;
        private float _toastTimer;

        private ChatService _service;
        private ChatChannelState _shownChannel;
        private int _visibleStartIndex;
        private int _shownMessageCount;
        private ChatRuntimeMessage _firstShownMessage;
        private string _lastShownTimestamp;
        private GameObject _loadMoreBtnObj;
        private bool _stampTrayExpanded;
        private bool _replyPopupOpen;
        private bool _isVisible;
        private bool _refreshPending;
        private int _scrollToBottomFrames;
        private bool _forceScrollNextRefresh;
        private bool _lastFooterShowReply;
        private bool _lastFooterShowTray;

        private readonly List<GameObject> _spawnedChannels = new();
        private readonly List<GameObject> _spawnedTimestamps = new();
        private readonly Dictionary<ChatRuntimeMessage, GameObject> _messageRows = new();
        private readonly HashSet<ChatRuntimeMessage> _changedMessages = new();
        private readonly List<GameObject> _spawnedChoices = new();
        private readonly List<GameObject> _spawnedStamps = new();

        private static readonly Color ColWindowBg = new(0.09f, 0.11f, 0.15f, 0.94f);
        private static readonly Color ColSidebarBg = new(0.11f, 0.14f, 0.18f, 0.96f);
        private static readonly Color ColCard = new(0.14f, 0.18f, 0.24f, 0.94f);
        private static readonly Color ColCardSelected = new(0.17f, 0.23f, 0.31f, 0.98f);
        private static readonly Color ColBubbleOther = new(0.15f, 0.20f, 0.25f, 0.96f);
        private static readonly Color ColBubbleSelf = new(0.10f, 0.41f, 0.67f, 0.98f);
        private static readonly Color ColButtonDark = new(0.18f, 0.23f, 0.30f, 0.96f);
        private static readonly Color ColButtonBlue = new(0.11f, 0.45f, 0.72f, 0.98f);
        private static readonly Color ColInput = new(0.12f, 0.16f, 0.21f, 0.96f);
        private static readonly Color ColPopup = new(0.11f, 0.14f, 0.19f, 0.98f);
        private static readonly Color ColTextPrimary = new(0.93f, 0.96f, 0.99f, 1f);
        private static readonly Color ColTextSecondary = new(0.60f, 0.67f, 0.76f, 1f);
        private static readonly Color ColTextMuted = new(0.47f, 0.54f, 0.63f, 1f);

        private sealed class PointerActionTrigger : MonoBehaviour, IPointerClickHandler
        {
            private Action<Vector2> _onRight;
            private Action _onLeft;
            public void Init(Action<Vector2> onRight, Action onLeft = null) { _onRight = onRight; _onLeft = onLeft; }
            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Right) _onRight?.Invoke(eventData.position);
                else if (eventData.button == PointerEventData.InputButton.Left) _onLeft?.Invoke();
            }
        }

        private sealed class BackdropDismissTrigger : MonoBehaviour, IPointerDownHandler
        {
            private Action _onDismiss;
            public void Init(Action onDismiss) => _onDismiss = onDismiss;
            public void OnPointerDown(PointerEventData eventData) => _onDismiss?.Invoke();
        }

        public bool IsVisible => _isVisible;

        private void Reset() => _controller = GetComponent<ChatController>();

        private void OnEnable()
        {
            if (!_controller)
                _controller = GetComponent<ChatController>() ?? FindAnyObjectByType<ChatController>();

            BuildUI();

            if (_controller)
                _controller.ServiceChanged += BindControllerService;
            BindControllerService();
            SetVisible(_startVisible);
        }

        private void Start()
        {
            if (_service == null)
                BindControllerService();
            QueueRefresh();
        }

        private void OnDisable()
        {
            if (_controller)
                _controller.ServiceChanged -= BindControllerService;
            UnbindService();
            TeardownUI();
        }

        public void SetVisible(bool visible)
        {
            _isVisible = visible;
            if (_windowRoot != null)
                _windowRoot.SetActive(visible);

            if (!visible)
            {
                DismissContextMenu();
                DismissLightbox();
                _service?.CloseOpenChannel();
            }
            else
            {
                _forceScrollNextRefresh = true;
                QueueRefresh();
            }
        }

        public void ToggleVisible() => SetVisible(!_isVisible);

        public void BindService(ChatService service)
        {
            if (ReferenceEquals(_service, service))
            {
                QueueRefresh();
                return;
            }

            UnbindService();
            _service = service;
            if (_service != null)
            {
                _service.ChannelsChanged += QueueRefresh;
                _service.ChannelUpdated += OnChannelUpdated;
                _service.MessageUpdated += OnMessageUpdated;
                _service.StampUnlocked += OnStampUnlocked;
            }
            QueueRefresh();
        }

        private void BindControllerService() => BindService(_controller ? _controller.Service : null);

        private void UnbindService()
        {
            if (_service != null)
            {
                _service.ChannelsChanged -= QueueRefresh;
                _service.ChannelUpdated -= OnChannelUpdated;
                _service.MessageUpdated -= OnMessageUpdated;
                _service.StampUnlocked -= OnStampUnlocked;
                _service = null;
            }
            DismissContextMenu();
            DismissLightbox();
            ClearMessages();
        }

        private void OnChannelUpdated(ChatChannelState state)
        {
            if (ReferenceEquals(state, _service?.OpenChannelState))
                QueueRefresh();
        }

        private void OnMessageUpdated(ChatChannelState state, ChatRuntimeMessage message)
        {
            if (_isVisible && ReferenceEquals(state, _shownChannel))
            {
                _changedMessages.Add(message);
                QueueRefresh();
            }
        }

        private void OnStampUnlocked(ChatStamp stamp) => QueueRefresh();

        private void QueueRefresh()
        {
            if (_isVisible)
                _refreshPending = true;
        }

        private void LateUpdate()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && _toastObj != null)
                    _toastObj.SetActive(false);
            }

            if (_refreshPending && _isVisible)
                RefreshAll();

            if (_scrollToBottomFrames > 0 && _messageScrollRect != null && _messageListContent != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_messageListContent);
                _messageScrollRect.velocity = Vector2.zero;
                _messageScrollRect.verticalNormalizedPosition = 0f;
                _scrollToBottomFrames--;
            }
        }

        // ==================== MODERN 2-COLUMN UGUI CONSTRUCTION ====================

        private void BuildUI()
        {
            if (_windowRoot != null) return;

            Transform parent = transform;
            if (GetComponentInParent<Canvas>() == null)
            {
                var canvasGo = new GameObject("WWChatCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvasGo.transform.SetParent(transform, false);
                _ownedCanvas = canvasGo.GetComponent<Canvas>();
                _ownedCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _ownedCanvas.sortingOrder = _sortingOrder;

                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280f, 720f);
                scaler.matchWidthOrHeight = 0.5f;
                parent = canvasGo.transform;

                if (EventSystem.current == null)
                    new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }

            // 2-column Modern Dark Window (NO narrow far-left nav bar, NO useless tabs)
            _windowRoot = new GameObject("WWChatWindow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            _windowRoot.transform.SetParent(parent, false);
            var winRect = _windowRoot.GetComponent<RectTransform>();
            winRect.anchorMin = new Vector2(0.5f, 0.5f);
            winRect.anchorMax = new Vector2(0.5f, 0.5f);
            winRect.pivot = new Vector2(0.5f, 0.5f);
            winRect.sizeDelta = new Vector2(880f, 580f);
            ApplySpriteOrColor(_windowRoot.GetComponent<Image>(), _windowBgSprite, ColWindowBg);
            var wHlg = _windowRoot.GetComponent<HorizontalLayoutGroup>();
            wHlg.childControlWidth = true;
            wHlg.childControlHeight = true;
            wHlg.childForceExpandWidth = false;
            wHlg.childForceExpandHeight = true;

            // Left CHATS Column
            var sidebar = new GameObject("ChatsSidebar", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            sidebar.transform.SetParent(_windowRoot.transform, false);
            sidebar.GetComponent<LayoutElement>().preferredWidth = 264f;
            ApplySpriteOrColor(sidebar.GetComponent<Image>(), _sidebarBgSprite, ColSidebarBg);
            var sVlg = sidebar.GetComponent<VerticalLayoutGroup>();
            sVlg.padding = new RectOffset(10, 10, 14, 10);
            sVlg.spacing = 8f;
            sVlg.childControlWidth = true;
            sVlg.childControlHeight = true;
            sVlg.childForceExpandWidth = true;
            sVlg.childForceExpandHeight = false;

            var sideTitle = CreateTmp("ChatsTitle", sidebar.transform, "CHATS", 14f, ColTextPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            sideTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

            var chScroll = CreateScrollView("ChannelScroll", sidebar.transform, out _channelListContent, withScrollbar: true);
            chScroll.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            _channelListContent.GetComponent<VerticalLayoutGroup>().spacing = 6f;

            // Right Chat Room Column
            var pane = new GameObject("ChatPane", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            pane.transform.SetParent(_windowRoot.transform, false);
            pane.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var pVlg = pane.GetComponent<VerticalLayoutGroup>();
            pVlg.padding = new RectOffset(14, 14, 10, 12);
            pVlg.spacing = 8f;
            pVlg.childControlWidth = true;
            pVlg.childControlHeight = true;
            pVlg.childForceExpandWidth = true;
            pVlg.childForceExpandHeight = false;

            // Minimal Header: Contact Name + Typing Status + Close ×
            var roomHdr = new GameObject("RoomHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            roomHdr.transform.SetParent(pane.transform, false);
            roomHdr.GetComponent<LayoutElement>().preferredHeight = 36f;
            var rhHlg = roomHdr.GetComponent<HorizontalLayoutGroup>();
            rhHlg.spacing = 10f;
            rhHlg.childAlignment = TextAnchor.MiddleLeft;
            rhHlg.childControlWidth = true;
            rhHlg.childControlHeight = true;

            _chatHeaderTitle = CreateTmp("RoomTitle", roomHdr.transform, "选择一个联系人", 16f, ColTextPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            _chatHeaderTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _chatHeaderStatus = CreateTmp("RoomStatus", roomHdr.transform, string.Empty, 12.5f, new Color(0.45f, 0.76f, 1f, 1f), FontStyles.Italic, TextAlignmentOptions.MidlineRight);
            _chatHeaderStatus.gameObject.AddComponent<LayoutElement>().preferredWidth = 96f;
            CreateSimpleButton("CloseBtn", roomHdr.transform, "×", 30f, 28f, new Color(1f, 1f, 1f, 0.06f), ColTextPrimary, () => SetVisible(false), _buttonDarkSprite);

            // Message Feed ScrollView
            _messageScrollRect = CreateScrollView("MessageScroll", pane.transform, out _messageListContent, withScrollbar: true);
            _messageScrollRect.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            var msgVlg = _messageListContent.GetComponent<VerticalLayoutGroup>();
            msgVlg.padding = new RectOffset(4, 10, 6, 8);
            msgVlg.spacing = 8f;

            // Floating /reply Choices Popup
            _replyPopupObj = new GameObject("ReplyPopup", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            _replyPopupObj.transform.SetParent(pane.transform, false);
            ApplySpriteOrColor(_replyPopupObj.GetComponent<Image>(), _popupBgSprite, ColPopup);
            var rpVlg = _replyPopupObj.GetComponent<VerticalLayoutGroup>();
            rpVlg.padding = new RectOffset(10, 10, 8, 8);
            rpVlg.spacing = 5f;
            rpVlg.childControlWidth = true;
            rpVlg.childControlHeight = true;
            rpVlg.childForceExpandWidth = true;
            _replyPopupObj.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var rpHdr = CreateTmp("ReplyHdr", _replyPopupObj.transform, "可选回复", 12f, ColTextSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            rpHdr.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;
            var choicesHolder = new GameObject("Choices", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            choicesHolder.transform.SetParent(_replyPopupObj.transform, false);
            var chVlg = choicesHolder.GetComponent<VerticalLayoutGroup>();
            chVlg.spacing = 5f;
            chVlg.childControlWidth = true;
            chVlg.childControlHeight = true;
            chVlg.childForceExpandWidth = true;
            choicesHolder.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _choicesContainer = choicesHolder.GetComponent<RectTransform>();
            _replyPopupObj.SetActive(false);

            // Emoji / Stamp Tray
            _stampTrayObj = new GameObject("StampTray", typeof(RectTransform), typeof(Image), typeof(GridLayoutGroup), typeof(LayoutElement));
            _stampTrayObj.transform.SetParent(pane.transform, false);
            _stampTrayObj.GetComponent<LayoutElement>().preferredHeight = 104f;
            ApplySpriteOrColor(_stampTrayObj.GetComponent<Image>(), _popupBgSprite, ColPopup);
            var grid = _stampTrayObj.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(78f, 78f);
            grid.spacing = new Vector2(6f, 6f);
            grid.padding = new RectOffset(10, 10, 8, 8);
            _stampTrayContent = _stampTrayObj.GetComponent<RectTransform>();
            _stampTrayObj.SetActive(false);

            // Modern Bottom Input Row: [Emoji] [TMP_InputField (/reply)] — slim single row, no right arrow
            var inputBar = new GameObject("InputBar", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            inputBar.transform.SetParent(pane.transform, false);
            var ibLe = inputBar.GetComponent<LayoutElement>();
            ibLe.minHeight = 38f;
            ibLe.preferredHeight = 38f;
            ibLe.flexibleHeight = 0f;
            var iHlg = inputBar.GetComponent<HorizontalLayoutGroup>();
            iHlg.spacing = 8f;
            iHlg.childControlWidth = true;
            iHlg.childControlHeight = true;
            iHlg.childForceExpandWidth = false;

            _emojiToggleBtn = CreateSimpleButton("EmojiBtn", inputBar.transform, "☺", 38f, 38f, ColButtonDark, ColTextPrimary, () =>
            {
                bool wasNearBottom = IsNearBottom();
                _stampTrayExpanded = !_stampTrayExpanded;
                if (_stampTrayExpanded) _replyPopupOpen = false;
                if (RefreshFooter(_service?.OpenChannelState) && wasNearBottom)
                    _scrollToBottomFrames = 2;
            }, _buttonDarkSprite);

            var fieldGo = new GameObject("InputField", typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
            fieldGo.transform.SetParent(inputBar.transform, false);
            fieldGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            ApplySpriteOrColor(fieldGo.GetComponent<Image>(), _inputBgSprite, ColInput);

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(fieldGo.transform, false);
            Stretch(textArea.GetComponent<RectTransform>(), 12f, 6f);

            _inputPlaceholder = CreateTmp("Placeholder", textArea.transform, "Type something...  (输入 /reply 弹出回复)", 14f, ColTextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            Stretch(_inputPlaceholder.rectTransform);
            var inputText = CreateTmp("Text", textArea.transform, string.Empty, 14f, ColTextPrimary, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            Stretch(inputText.rectTransform);

            _inputField = fieldGo.GetComponent<TMP_InputField>();
            _inputField.textViewport = textArea.GetComponent<RectTransform>();
            _inputField.textComponent = inputText;
            _inputField.placeholder = _inputPlaceholder;
            _inputField.caretColor = ColTextPrimary;
            _inputField.onValueChanged.AddListener(OnInputValueChanged);
            _inputField.onSubmit.AddListener(_ => HandleInputSubmit());
        }

        private static bool IsReplyCommand(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            return string.Equals(s, "/reply", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, "/replay", StringComparison.OrdinalIgnoreCase);
        }

        private void OnInputValueChanged(string value)
        {
            var open = _service?.OpenChannelState;
            if (open == null) return;
            if (IsReplyCommand(value) && open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
            {
                _stampTrayExpanded = false;
                _replyPopupOpen = true;
                bool wasNearBottom = IsNearBottom();
                if (RefreshFooter(open) && wasNearBottom)
                    _scrollToBottomFrames = 2;
            }
        }

        private void HandleInputSubmit()
        {
            var open = _service?.OpenChannelState;
            if (open == null) return;
            string text = _inputField != null ? _inputField.text.Trim() : string.Empty;

            if (IsReplyCommand(text))
            {
                if (_inputField != null) _inputField.SetTextWithoutNotify(string.Empty);
                if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
                {
                    _stampTrayExpanded = false;
                    _replyPopupOpen = true;
                    bool wasNearBottom = IsNearBottom();
                    if (RefreshFooter(open) && wasNearBottom)
                        _scrollToBottomFrames = 2;
                }
                else
                {
                    ShowToast("当前没有可选回复");
                }
                return;
            }

            if (string.IsNullOrEmpty(text) && open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
            {
                _stampTrayExpanded = false;
                _replyPopupOpen = !_replyPopupOpen;
                RefreshFooter(open);
            }
        }

        private ScrollRect CreateScrollView(string name, Transform parent, out RectTransform content, bool withScrollbar)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(ScrollRect));
            go.transform.SetParent(parent, false);
            var sr = go.GetComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = _scrollSensitivity;

            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vp.transform.SetParent(go.transform, false);
            var vpRect = vp.GetComponent<RectTransform>();
            Stretch(vpRect);
            vpRect.offsetMax = withScrollbar ? new Vector2(-10f, 0f) : Vector2.zero;
            vp.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            sr.viewport = vpRect;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vp.transform, false);
            content = contentGo.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = content;

            if (withScrollbar)
            {
                var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
                sbGo.transform.SetParent(go.transform, false);
                var sbRect = sbGo.GetComponent<RectTransform>();
                sbRect.anchorMin = new Vector2(1f, 0f);
                sbRect.anchorMax = new Vector2(1f, 1f);
                sbRect.pivot = new Vector2(1f, 0.5f);
                sbRect.sizeDelta = new Vector2(8f, 0f);
                sbGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.04f);

                var slideArea = new GameObject("SlidingArea", typeof(RectTransform));
                slideArea.transform.SetParent(sbGo.transform, false);
                Stretch(slideArea.GetComponent<RectTransform>(), 1f, 2f);

                var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
                handleGo.transform.SetParent(slideArea.transform, false);
                var handleRect = handleGo.GetComponent<RectTransform>();
                Stretch(handleRect);
                var handleImg = handleGo.GetComponent<Image>();
                handleImg.color = new Color(0.42f, 0.50f, 0.62f, 0.72f);

                var sb = sbGo.GetComponent<Scrollbar>();
                sb.direction = Scrollbar.Direction.BottomToTop;
                sb.handleRect = handleRect;
                sb.targetGraphic = handleImg;

                sr.verticalScrollbar = sb;
                sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
                sr.verticalScrollbarSpacing = -2f;
            }

            return sr;
        }

        private void TeardownUI()
        {
            DismissContextMenu();
            DismissLightbox();
            ClearMessages();
            ClearList(_spawnedChannels);
            ClearList(_spawnedChoices);
            ClearList(_spawnedStamps);
            if (_ownedCanvas != null)
            {
                Destroy(_ownedCanvas.gameObject);
                _ownedCanvas = null;
            }
            else if (_windowRoot != null)
            {
                Destroy(_windowRoot);
            }
            _windowRoot = null;
        }

        // ==================== REFRESH ====================

        private void RefreshAll()
        {
            _refreshPending = false;
            if (!_isVisible || _service == null || _windowRoot == null)
                return;

            RefreshChannelList();
            RefreshOpenChat(_service.OpenChannelState);
        }

        private void RefreshChannelList()
        {
            ClearList(_spawnedChannels);
            if (_channelListContent == null || _service == null) return;

            var ordered = _service.GetOrderedChannels();
            for (int i = 0; i < ordered.Count; i++)
            {
                var st = ordered[i];
                var ch = st.Channel;
                bool selected = string.Equals(_service.OpenChannelId, ch.Id, StringComparison.Ordinal);

                var rowGo = new GameObject($"Ch_{ch.Id}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                rowGo.transform.SetParent(_channelListContent, false);
                var le = rowGo.GetComponent<LayoutElement>();
                le.preferredHeight = 64f;
                le.minHeight = 64f;
                ApplySpriteOrColor(rowGo.GetComponent<Image>(), selected ? _cardSelectedSprite : _cardItemSprite, selected ? ColCardSelected : ColCard);

                string chId = ch.Id;
                rowGo.GetComponent<Button>().onClick.AddListener(() =>
                {
                    _replyPopupOpen = false;
                    _stampTrayExpanded = false;
                    if (_inputField != null) _inputField.SetTextWithoutNotify(string.Empty);
                    _forceScrollNextRefresh = true;
                    _service.OpenChannel(chId);
                });

                string prefix = ch.Kind == ChatChannelKind.Group ? "[群] " : string.Empty;
                var nameTmp = CreateTmp("Name", rowGo.transform, prefix + _service.ResolveChannelTitle(ch), 14f, ColTextPrimary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
                SetAnchors(nameTmp.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(12f, 0f), new Vector2(-56f, -4f));
                nameTmp.overflowMode = TextOverflowModes.Ellipsis;
                nameTmp.textWrappingMode = TextWrappingModes.NoWrap;

                var timeTmp = CreateTmp("Time", rowGo.transform, st.LastTimestampText ?? string.Empty, 11.5f, ColTextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
                SetAnchors(timeTmp.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 1f), new Vector2(-54f, 0f), new Vector2(-10f, -4f));

                string prev = st.LastMessage != null ? st.LastMessage.PreviewSummary : "暂无消息";
                var prevTmp = CreateTmp("Preview", rowGo.transform, prev, 12f, ColTextSecondary, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                SetAnchors(prevTmp.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(12f, 4f), new Vector2(-38f, 0f));
                prevTmp.overflowMode = TextOverflowModes.Ellipsis;
                prevTmp.textWrappingMode = TextWrappingModes.NoWrap;

                if (st.UnreadCount > 0)
                {
                    var badge = new GameObject("RedDot", typeof(RectTransform), typeof(Image));
                    badge.transform.SetParent(rowGo.transform, false);
                    var br = badge.GetComponent<RectTransform>();
                    br.anchorMin = new Vector2(1f, 0f);
                    br.anchorMax = new Vector2(1f, 0f);
                    br.pivot = new Vector2(1f, 0f);
                    br.anchoredPosition = new Vector2(-10f, 10f);
                    br.sizeDelta = new Vector2(st.UnreadCount > 9 ? 26f : 19f, 19f);
                    ApplySpriteOrColor(badge.GetComponent<Image>(), _redDotSprite, new Color(0.95f, 0.26f, 0.30f, 1f));
                    var cnt = CreateTmp("Cnt", badge.transform, st.UnreadCount > 99 ? "99+" : st.UnreadCount.ToString(), 11f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
                    Stretch(cnt.rectTransform);
                }

                _spawnedChannels.Add(rowGo);
            }
        }

        private void RefreshOpenChat(ChatChannelState state)
        {
            bool switched = !ReferenceEquals(_shownChannel, state);
            bool trimmedOrCleared = !switched && state != null &&
                (state.Messages.Count < _shownMessageCount ||
                 (_firstShownMessage != null && _visibleStartIndex < state.Messages.Count && !ReferenceEquals(state.Messages[_visibleStartIndex], _firstShownMessage)) ||
                 (_firstShownMessage != null && state.Messages.Count == 0));

            bool wasNearBottom = switched || _forceScrollNextRefresh || _scrollToBottomFrames > 0 || IsNearBottom();
            _forceScrollNextRefresh = false;

            if (switched || trimmedOrCleared)
            {
                ClearMessages();
                _shownChannel = state;
                if (state != null)
                {
                    _visibleStartIndex = Mathf.Max(0, state.Messages.Count - _initialVisibleMessages);
                    _shownMessageCount = _visibleStartIndex;
                }
            }

            if (state == null)
            {
                _chatHeaderTitle.text = "选择一个联系人或群聊";
                _chatHeaderStatus.text = string.Empty;
                RefreshFooter(null);
                return;
            }

            var ch = state.Channel;
            string title = _service.ResolveChannelTitle(ch);
            _chatHeaderTitle.text = ch.Kind == ChatChannelKind.Group ? $"{title} ({ch.Members.Count})" : title;
            _chatHeaderStatus.text = ch.Kind == ChatChannelKind.Direct && state.TypingContact != null ? "正在输入…" : string.Empty;

            UpdateLoadMoreButton(state);

            foreach (var msg in _changedMessages)
            {
                if (!_messageRows.TryGetValue(msg, out var oldRow)) continue;
                var row = SpawnMessageRow(ch, msg);
                row.transform.SetSiblingIndex(oldRow.transform.GetSiblingIndex());
                oldRow.SetActive(false);
                Destroy(oldRow);
                _messageRows[msg] = row;
            }
            _changedMessages.Clear();

            bool appended = _shownMessageCount < state.Messages.Count;
            while (_shownMessageCount < state.Messages.Count)
            {
                var msg = state.Messages[_shownMessageCount];
                if (_firstShownMessage == null) _firstShownMessage = msg;
                _shownMessageCount++;
                if (!string.IsNullOrEmpty(msg.TimestampText) && msg.TimestampText != _lastShownTimestamp && msg.Kind != ChatMessageKind.SystemNotice)
                {
                    _lastShownTimestamp = msg.TimestampText;
                    _spawnedTimestamps.Add(SpawnCenteredNotice(msg.TimestampText));
                }
                _messageRows[msg] = SpawnMessageRow(ch, msg);
            }

            if (state.WaitMode != ChatWaitMode.WaitingForChoice)
                _replyPopupOpen = false;

            bool footerChanged = RefreshFooter(state);
            if (wasNearBottom && (switched || trimmedOrCleared || appended || footerChanged))
                _scrollToBottomFrames = 2;
        }

        private void UpdateLoadMoreButton(ChatChannelState state)
        {
            if (_visibleStartIndex <= 0)
            {
                if (_loadMoreBtnObj != null)
                {
                    _loadMoreBtnObj.SetActive(false);
                    Destroy(_loadMoreBtnObj);
                    _loadMoreBtnObj = null;
                }
                return;
            }

            if (_loadMoreBtnObj == null)
            {
                var btn = CreateSimpleButton("LoadMore", _messageListContent, string.Empty, 200f, 28f, ColButtonDark, ColTextSecondary, () => LoadEarlierMessages(state), _buttonDarkSprite);
                _loadMoreBtnObj = btn.gameObject;
            }
            _loadMoreBtnObj.transform.SetAsFirstSibling();
            var lbl = _loadMoreBtnObj.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
                lbl.text = $"▲ 查看更早消息 (还有 {_visibleStartIndex} 条)";
        }

        private void LoadEarlierMessages(ChatChannelState state)
        {
            if (state == null || _visibleStartIndex <= 0) return;

            float prevHeight = _messageListContent.rect.height;
            float prevY = _messageListContent.anchoredPosition.y;
            int newStart = Mathf.Max(0, _visibleStartIndex - _loadMoreBatchSize);

            ClearMessages();
            _shownChannel = state;
            _visibleStartIndex = newStart;
            _shownMessageCount = newStart;
            UpdateLoadMoreButton(state);

            while (_shownMessageCount < state.Messages.Count)
            {
                var msg = state.Messages[_shownMessageCount];
                if (_firstShownMessage == null) _firstShownMessage = msg;
                _shownMessageCount++;
                if (!string.IsNullOrEmpty(msg.TimestampText) && msg.TimestampText != _lastShownTimestamp && msg.Kind != ChatMessageKind.SystemNotice)
                {
                    _lastShownTimestamp = msg.TimestampText;
                    _spawnedTimestamps.Add(SpawnCenteredNotice(msg.TimestampText));
                }
                _messageRows[msg] = SpawnMessageRow(state.Channel, msg);
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_messageListContent);
            float deltaH = _messageListContent.rect.height - prevHeight;
            _messageListContent.anchoredPosition = new Vector2(_messageListContent.anchoredPosition.x, prevY + Mathf.Max(0f, deltaH));
        }

        private bool IsNearBottom()
        {
            if (_messageScrollRect == null || _messageListContent == null) return true;
            var viewport = _messageScrollRect.viewport != null ? _messageScrollRect.viewport : (RectTransform)_messageScrollRect.transform;
            float contentH = _messageListContent.rect.height;
            float viewH = viewport.rect.height;
            if (contentH <= viewH + 2f) return true;
            float scrollable = contentH - viewH;
            float distFromBottom = _messageScrollRect.verticalNormalizedPosition * scrollable;
            return distFromBottom <= 80f;
        }

        private bool RefreshFooter(ChatChannelState state)
        {
            ClearList(_spawnedChoices);
            ClearList(_spawnedStamps);

            if (state == null || _service == null)
            {
                if (_replyPopupObj != null) _replyPopupObj.SetActive(false);
                if (_stampTrayObj != null) _stampTrayObj.SetActive(false);
                bool changed = _lastFooterShowReply || _lastFooterShowTray;
                _lastFooterShowReply = false;
                _lastFooterShowTray = false;
                return changed;
            }

            bool hasChoices = state.WaitMode == ChatWaitMode.WaitingForChoice && state.ActiveChoices.Count > 0;
            bool showReply = hasChoices && _replyPopupOpen;
            if (_replyPopupObj != null) _replyPopupObj.SetActive(showReply);
            if (showReply && _choicesContainer != null)
            {
                for (int i = 0; i < state.ActiveChoices.Count; i++)
                {
                    var opt = state.ActiveChoices[i];
                    string optId = opt.Id;
                    var btn = CreateSimpleButton($"Choice_{i}", _choicesContainer, _service.ResolveChoiceLabel(state, opt), 0f, 34f, ColButtonDark, ColTextPrimary, () =>
                    {
                        _replyPopupOpen = false;
                        if (_inputField != null) _inputField.SetTextWithoutNotify(string.Empty);
                        _forceScrollNextRefresh = true;
                        _service.SubmitChoice(state.Channel.Id, optId);
                    }, _buttonDarkSprite);
                    _spawnedChoices.Add(btn.gameObject);
                }
            }

            bool waitingStamp = state.WaitMode == ChatWaitMode.WaitingForStamp;
            bool canFreeStamp = !state.HasActiveThread && !state.IsBusySending && state.Channel.AllowFreeStamp;
            bool allowStamps = waitingStamp || canFreeStamp;
            bool showTray = allowStamps && (waitingStamp || _stampTrayExpanded);

            if (_emojiToggleBtn != null) _emojiToggleBtn.interactable = allowStamps;
            if (_stampTrayObj != null) _stampTrayObj.SetActive(showTray);
            if (_inputPlaceholder != null)
            {
                _inputPlaceholder.text = hasChoices
                    ? "输入 /reply 弹出可选回复…"
                    : waitingStamp ? "请点击左侧表情图标回复…" : "输入消息或点击表情互动…";
            }

            if (showTray && _stampTrayContent != null)
            {
                var stamps = state.RestrictsReplyStamps ? state.AllowedStamps : _service.GetUnlockedStamps();
                for (int i = 0; i < stamps.Count; i++)
                {
                    var st = stamps[i];
                    var sGo = new GameObject($"Stamp_{st.Id}", typeof(RectTransform), typeof(Image), typeof(Button));
                    sGo.transform.SetParent(_stampTrayContent, false);
                    ApplySpriteOrColor(sGo.GetComponent<Image>(), _cardItemSprite, ColCard);
                    var captured = st;
                    sGo.GetComponent<Button>().onClick.AddListener(() =>
                    {
                        _stampTrayExpanded = false;
                        _forceScrollNextRefresh = true;
                        _service.SubmitStamp(state.Channel.Id, captured);
                    });

                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    iconGo.transform.SetParent(sGo.transform, false);
                    SetAnchors(iconGo.GetComponent<RectTransform>(), new Vector2(0.1f, 0.28f), new Vector2(0.9f, 0.94f), Vector2.zero, Vector2.zero);
                    var iconImg = iconGo.GetComponent<Image>();
                    iconImg.sprite = st.Sprite;
                    iconImg.preserveAspect = true;

                    var lbl = CreateTmp("Lbl", sGo.transform, _service.ResolveStampLabel(st), 11.5f, ColTextPrimary, FontStyles.Normal, TextAlignmentOptions.Center);
                    SetAnchors(lbl.rectTransform, Vector2.zero, new Vector2(1f, 0.28f), Vector2.zero, Vector2.zero);
                    _spawnedStamps.Add(sGo);
                }
            }

            bool layoutChanged = showReply != _lastFooterShowReply || showTray != _lastFooterShowTray;
            _lastFooterShowReply = showReply;
            _lastFooterShowTray = showTray;
            return layoutChanged;
        }

        private GameObject SpawnCenteredNotice(string text)
        {
            var go = new GameObject("Notice", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_messageListContent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 22f;
            var tmp = CreateTmp("Text", go.transform, text, 12f, ColTextMuted, FontStyles.Normal, TextAlignmentOptions.Center);
            Stretch(tmp.rectTransform);
            return go;
        }

        private GameObject SpawnMessageRow(ChatChannel channel, ChatRuntimeMessage msg)
        {
            if (msg.IsRecalled || msg.Kind == ChatMessageKind.SystemNotice)
                return SpawnCenteredNotice(msg.IsRecalled ? msg.RecallNotice : msg.Text);

            bool isSelf = msg.IsFromPlayer;
            var row = new GameObject(isSelf ? "MsgRight" : "MsgLeft", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            row.transform.SetParent(_messageListContent, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = isSelf ? TextAnchor.LowerRight : TextAnchor.LowerLeft;
            hlg.spacing = 8f;
            hlg.padding = new RectOffset(isSelf ? 64 : 8, isSelf ? 8 : 64, 2, 4);
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            row.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (isSelf)
                SpawnTimeMeta(row.transform, msg, true);

            var col = new GameObject("Col", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            col.transform.SetParent(row.transform, false);
            var vlg = col.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = isSelf ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            var cf = col.GetComponent<ContentSizeFitter>();
            cf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            cf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (!isSelf && channel.Kind == ChatChannelKind.Group && msg.Sender != null)
            {
                var nameTmp = CreateTmp("Sender", col.transform, _service.ResolveContactName(msg.Sender), 11.5f, ColTextSecondary, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
                nameTmp.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            }

            if (msg.Kind == ChatMessageKind.Stamp)
            {
                var stGo = new GameObject("Stamp", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                stGo.transform.SetParent(col.transform, false);
                var sLe = stGo.GetComponent<LayoutElement>();
                sLe.preferredWidth = 88f;
                sLe.preferredHeight = 88f;
                var sImg = stGo.GetComponent<Image>();
                sImg.sprite = msg.Stamp ? msg.Stamp.Sprite : null;
                sImg.preserveAspect = true;

                if (_service != null && _service.CanSaveStamp(msg))
                {
                    sImg.raycastTarget = true;
                    var captured = msg.Stamp;
                    stGo.AddComponent<PointerActionTrigger>().Init(pos => ShowStampContextMenu(captured, pos));
                }
            }
            else if (msg.Kind == ChatMessageKind.Image && msg.Image != null)
            {
                var card = new GameObject("ImageBubble", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                card.transform.SetParent(col.transform, false);
                ApplySpriteOrColor(card.GetComponent<Image>(), isSelf ? _bubbleRightSprite : _bubbleLeftSprite, isSelf ? ColBubbleSelf : ColBubbleOther);
                var cv = card.GetComponent<VerticalLayoutGroup>();
                cv.padding = new RectOffset(8, 8, 8, 8);
                cv.spacing = 6f;
                cv.childControlWidth = true;
                cv.childControlHeight = true;
                cv.childForceExpandWidth = true;
                var ccf = card.GetComponent<ContentSizeFitter>();
                ccf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                ccf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var capturedImg = msg.Image;
                string imgTitle = msg.Sender != null ? $"{msg.Sender.DisplayName}_{capturedImg.name}" : capturedImg.name;

                var pGo = new GameObject("Photo", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                pGo.transform.SetParent(card.transform, false);
                var pLe = pGo.GetComponent<LayoutElement>();
                pLe.preferredWidth = 200f;
                pLe.preferredHeight = 136f;
                var pImg = pGo.GetComponent<Image>();
                pImg.sprite = capturedImg;
                pImg.preserveAspect = true;
                pImg.raycastTarget = true;
                pGo.AddComponent<PointerActionTrigger>().Init(null, () => ShowImageLightbox(capturedImg, imgTitle));

                CreateSimpleButton("ViewBtn", card.transform, "查看", 0f, 30f, isSelf ? ColButtonBlue : ColButtonDark, ColTextPrimary, () => ShowImageLightbox(capturedImg, imgTitle), isSelf ? _buttonBlueSprite : _buttonDarkSprite);
            }
            else
            {
                var bGo = new GameObject("Bubble", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
                bGo.transform.SetParent(col.transform, false);
                ApplySpriteOrColor(bGo.GetComponent<Image>(), isSelf ? _bubbleRightSprite : _bubbleLeftSprite, isSelf ? ColBubbleSelf : ColBubbleOther);
                var bHlg = bGo.GetComponent<HorizontalLayoutGroup>();
                bHlg.padding = new RectOffset(12, 12, 9, 9);
                bHlg.childControlWidth = true;
                bHlg.childControlHeight = true;
                bHlg.childForceExpandWidth = false;
                var bFit = bGo.GetComponent<ContentSizeFitter>();
                bFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                bFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var txt = CreateTmp("Text", bGo.transform, msg.Text, 14.5f, ColTextPrimary, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                txt.textWrappingMode = TextWrappingModes.Normal;
                var pref = txt.GetPreferredValues(msg.Text, 320f, 0f);
                txt.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Min(320f, Mathf.Max(24f, pref.x + 6f));
            }

            if (!isSelf)
                SpawnTimeMeta(row.transform, msg, false);

            return row;
        }

        private void SpawnTimeMeta(Transform parent, ChatRuntimeMessage msg, bool alignRight)
        {
            string meta = msg.IsFromPlayer && msg.IsRead ? $"已读 {msg.TimestampText}" : (msg.TimestampText ?? string.Empty);
            if (string.IsNullOrEmpty(meta)) return;
            var tmp = CreateTmp("Time", parent, meta, 11f, ColTextMuted, FontStyles.Normal,
                alignRight ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft);
            var le = tmp.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = msg.IsFromPlayer && msg.IsRead ? 64f : 40f;
            le.preferredHeight = 18f;
        }

        // ==================== LIGHTBOX & CONTEXT MENU ====================

        private void ShowImageLightbox(Sprite sprite, string nameHint)
        {
            DismissContextMenu();
            DismissLightbox();
            if (_windowRoot == null || sprite == null) return;
            var hostRect = _windowRoot.GetComponent<RectTransform>();

            _lightboxBackdrop = new GameObject("Lightbox", typeof(RectTransform), typeof(Image));
            _lightboxBackdrop.transform.SetParent(hostRect, false);
            _lightboxBackdrop.transform.SetAsLastSibling();
            Stretch(_lightboxBackdrop.GetComponent<RectTransform>());
            var bg = _lightboxBackdrop.GetComponent<Image>();
            bg.color = new Color(0.03f, 0.05f, 0.08f, 0.88f);
            bg.raycastTarget = true;
            _lightboxBackdrop.AddComponent<BackdropDismissTrigger>().Init(DismissLightbox);

            var frame = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(_lightboxBackdrop.transform, false);
            SetAnchors(frame.GetComponent<RectTransform>(), new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), Vector2.zero, Vector2.zero);
            ApplySpriteOrColor(frame.GetComponent<Image>(), _popupBgSprite, ColPopup);

            var imgGo = new GameObject("BigImage", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(frame.transform, false);
            SetAnchors(imgGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(18f, 58f), new Vector2(-18f, -40f));
            var bigImg = imgGo.GetComponent<Image>();
            bigImg.sprite = sprite;
            bigImg.preserveAspect = true;
            bigImg.raycastTarget = false;

            var closeBtn = CreateSimpleButton("Close", frame.transform, "×", 30f, 30f, ColButtonDark, ColTextPrimary, DismissLightbox, _buttonDarkSprite);
            var cr = closeBtn.GetComponent<RectTransform>();
            cr.anchorMin = Vector2.one;
            cr.anchorMax = Vector2.one;
            cr.pivot = Vector2.one;
            cr.anchoredPosition = new Vector2(-10f, -10f);
            cr.sizeDelta = new Vector2(30f, 30f);

            var bar = new GameObject("Bar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bar.transform.SetParent(frame.transform, false);
            var br = bar.GetComponent<RectTransform>();
            br.anchorMin = new Vector2(0f, 0f);
            br.anchorMax = new Vector2(1f, 0f);
            br.pivot = new Vector2(0.5f, 0f);
            br.anchoredPosition = new Vector2(0f, 12f);
            br.sizeDelta = new Vector2(0f, 36f);
            var bh = bar.GetComponent<HorizontalLayoutGroup>();
            bh.childAlignment = TextAnchor.MiddleCenter;
            bh.spacing = 10f;
            bh.childControlWidth = false;
            bh.childControlHeight = true;

            string savedPath = null;
            Button openBtn = null;
            CreateSimpleButton("Download", bar.transform, "下载到本地", 136f, 34f, ColButtonBlue, Color.white, () =>
            {
                if (ChatImageExporter.SaveSpriteToLocal(sprite, nameHint, out string path, out string err))
                {
                    savedPath = path;
                    if (openBtn != null) openBtn.gameObject.SetActive(true);
                    ShowToast($"已保存到本地：{System.IO.Path.GetFileName(path)}");
                }
                else ShowToast($"保存失败：{err}");
            }, _buttonBlueSprite);

            openBtn = CreateSimpleButton("OpenDir", bar.transform, "打开文件夹", 112f, 34f, ColButtonDark, ColTextPrimary, () =>
            {
                if (!string.IsNullOrEmpty(savedPath)) ChatImageExporter.OpenContainingFolder(savedPath);
            }, _buttonDarkSprite);
            openBtn.gameObject.SetActive(false);
        }

        private void DismissLightbox()
        {
            if (_lightboxBackdrop != null)
            {
                _lightboxBackdrop.SetActive(false);
                Destroy(_lightboxBackdrop);
                _lightboxBackdrop = null;
            }
        }

        private void ShowStampContextMenu(ChatStamp stamp, Vector2 screenPos)
        {
            DismissContextMenu();
            if (_windowRoot == null || _service == null || stamp == null) return;
            var hostRect = _windowRoot.GetComponent<RectTransform>();

            _contextMenuBackdrop = new GameObject("ContextBackdrop", typeof(RectTransform), typeof(Image));
            _contextMenuBackdrop.transform.SetParent(hostRect, false);
            _contextMenuBackdrop.transform.SetAsLastSibling();
            Stretch(_contextMenuBackdrop.GetComponent<RectTransform>());
            var bImg = _contextMenuBackdrop.GetComponent<Image>();
            bImg.color = new Color(0f, 0f, 0f, 0f);
            bImg.raycastTarget = true;
            _contextMenuBackdrop.AddComponent<BackdropDismissTrigger>().Init(DismissContextMenu);

            var menuGo = new GameObject("ContextMenu", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            menuGo.transform.SetParent(_contextMenuBackdrop.transform, false);
            var mr = menuGo.GetComponent<RectTransform>();
            mr.anchorMin = new Vector2(0.5f, 0.5f);
            mr.anchorMax = new Vector2(0.5f, 0.5f);
            mr.pivot = new Vector2(0f, 1f);

            var canvas = GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(hostRect, screenPos, cam, out var localPt))
            {
                Rect bounds = hostRect.rect;
                mr.anchoredPosition = new Vector2(
                    Mathf.Clamp(localPt.x + 4f, bounds.xMin + 8f, bounds.xMax - 148f),
                    Mathf.Clamp(localPt.y - 4f, bounds.yMin + 48f, bounds.yMax - 8f));
            }

            ApplySpriteOrColor(menuGo.GetComponent<Image>(), _popupBgSprite, ColPopup);
            var vlg = menuGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(5, 5, 5, 5);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            var csf = menuGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            bool owned = _service.IsStampUnlocked(stamp);
            var btn = CreateSimpleButton("SaveStamp", menuGo.transform, owned ? "已在表情库中" : "添加到表情", 132f, 30f, ColButtonDark, owned ? ColTextMuted : ColTextPrimary, () =>
            {
                bool added = _service.TrySaveStamp(stamp);
                DismissContextMenu();
                if (added) ShowToast($"已添加到表情：{_service.ResolveStampLabel(stamp)}");
            }, _buttonDarkSprite);
            btn.interactable = !owned;
        }

        private void DismissContextMenu()
        {
            if (_contextMenuBackdrop != null)
            {
                _contextMenuBackdrop.SetActive(false);
                Destroy(_contextMenuBackdrop);
                _contextMenuBackdrop = null;
            }
        }

        private void ShowToast(string message)
        {
            if (_windowRoot == null) return;
            if (_toastObj == null)
            {
                _toastObj = new GameObject("Toast", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
                _toastObj.transform.SetParent(_windowRoot.transform, false);
                var rt = _toastObj.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.14f);
                rt.anchorMax = new Vector2(0.5f, 0.14f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;

                var bg = _toastObj.GetComponent<Image>();
                ApplySpriteOrColor(bg, _popupBgSprite, ColPopup);
                bg.raycastTarget = false;
                var hlg = _toastObj.GetComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(14, 14, 7, 7);
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                var csf = _toastObj.GetComponent<ContentSizeFitter>();
                csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                _toastText = CreateTmp("Text", _toastObj.transform, message, 13.5f, ColTextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            }
            _toastText.text = message;
            _toastObj.transform.SetAsLastSibling();
            _toastObj.SetActive(true);
            _toastTimer = 2.0f;
        }

        // ==================== HELPERS ====================

        private void ClearMessages()
        {
            DismissContextMenu();
            if (_loadMoreBtnObj != null)
            {
                _loadMoreBtnObj.SetActive(false);
                Destroy(_loadMoreBtnObj);
                _loadMoreBtnObj = null;
            }
            foreach (var row in _messageRows.Values)
            {
                if (row == null) continue;
                row.SetActive(false);
                Destroy(row);
            }
            ClearList(_spawnedTimestamps);
            _messageRows.Clear();
            _changedMessages.Clear();
            _shownChannel = null;
            _firstShownMessage = null;
            _visibleStartIndex = 0;
            _shownMessageCount = 0;
            _lastShownTimestamp = null;
        }

        private Button CreateSimpleButton(string name, Transform parent, string text, float width, float height, Color bg, Color fg, Action onClick, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            if (width > 0f) le.preferredWidth = width;
            le.preferredHeight = height;
            le.minHeight = height;
            ApplySpriteOrColor(go.GetComponent<Image>(), sprite, bg);
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());
            var lbl = CreateTmp("Label", go.transform, text, 13.5f, fg, FontStyles.Normal, TextAlignmentOptions.Center);
            Stretch(lbl.rectTransform, 8f, 2f);
            return btn;
        }

        private TextMeshProUGUI CreateTmp(string name, Transform parent, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void ApplySpriteOrColor(Image img, Sprite sprite, Color fallbackColor)
        {
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = sprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                img.color = Color.white;
            }
            else
            {
                img.color = fallbackColor;
            }
        }

        private static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static void SetAnchors(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static void ClearList(List<GameObject> list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null)
                {
                    list[i].SetActive(false);
                    Destroy(list[i]);
                }
            list.Clear();
        }
    }
}
