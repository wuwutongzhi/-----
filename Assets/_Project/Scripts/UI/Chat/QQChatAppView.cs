using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WWChat;

namespace DesktopGame
{
    /// <summary>
    /// 1:1 DreamOS Messaging style pure-UGUI Desktop Chat App powered by WWChat.ChatService:
    /// - Far-left Navigation Panel (Messaging icon + Chats tab + Magnifying Glass Search/Add Friend tab + blue indicator)
    /// - Middle-left panel toggling between CHATS list (auto-float, unread badges, status dots) and SEARCH & ADD FRIEND
    /// - Right Chat Viewer (exact DreamOS frosted bubbles, rotated tails, 15px spacing, image cards with View + Lightbox
    ///   + local PNG download, right-click "添加到表情", emoji tray, and slim bottom input bar with /reply & /replay — no send arrow).
    /// </summary>
    public sealed class QQChatAppView : MonoBehaviour
    {
        private enum LeftMode { Chats, Search }

        [Header("WWChat Data")]
        [SerializeField] private ChatController _controller;

        [Header("Font")]
        [SerializeField] private TMP_FontAsset _font;

        [Header("Chat Sprites")]
        [SerializeField] private Sprite _roundedSprite;            // Rounded Filled 256px
        [SerializeField] private Sprite _chatBubbleSprite;         // Rounded Filled 256px (Chat Message)
        [SerializeField] private Sprite _panelIndicatorSprite;     // Panel Indicator (rotZ=90 left, 270 right)
        [SerializeField] private Sprite _roundedShadowSprite;      // Rounded Outline Shadow
        [SerializeField] private Sprite _circleMaskSprite;         // Radial Filled 1024px
        [SerializeField] private Sprite _statusOnlineSprite;       // Radial Filled 64px
        [SerializeField] private Sprite _badgeCircleSprite;        // Radial Filled 32px
        [SerializeField] private Sprite _photoIconSprite;          // Photo.png (32x)
        [SerializeField] private Sprite _downloadIconSprite;       // Modern_Icon_Download.png
        [SerializeField] private Sprite _closeIconSprite;          // Close.png (64x)

        [Header("Left Navigation Panel")]
        [SerializeField] private Button _navChatsButton;
        [SerializeField] private Image _navChatsIcon;
        [SerializeField] private Button _navSearchButton;
        [SerializeField] private Image _navSearchIcon;
        [SerializeField] private RectTransform _navIndicator;

        [Header("Middle-Left Panels (CHATS & SEARCH)")]
        [SerializeField] private GameObject _chatsPanelRoot;
        [SerializeField] private RectTransform _channelListContent;
        [SerializeField] private GameObject _searchPanelRoot;
        [SerializeField] private TMP_InputField _searchInputField;
        [SerializeField] private RectTransform _searchResultsContent;

        [Header("Right Chat Viewer")]
        [SerializeField] private RectTransform _windowRootRect;
        [SerializeField] private GameObject _chatWindowRoot;
        [SerializeField] private RectTransform _headerAvatarSlot;
        [SerializeField] private TMP_Text _chatTitleText;
        [SerializeField] private TMP_Text _chatStatusText;
        [SerializeField] private ScrollRect _messageScrollRect;
        [SerializeField] private RectTransform _messageListContent;
        [SerializeField] private GameObject _emptyStateHint;
        [SerializeField] private GameObject _replyPopupRoot;
        [SerializeField] private RectTransform _choicesContainer;
        [SerializeField] private Button _replyPopupCloseButton;
        [SerializeField] private Button _emojiToggleButton;
        [SerializeField] private GameObject _stampTrayRoot;
        [SerializeField] private RectTransform _stampTrayContent;
        [SerializeField] private TMP_InputField _messageInputField;
        [SerializeField] private TMP_Text _inputPlaceholderText;

        [Header("Scrolling & History Pagination")]
        [SerializeField, Min(10)] private int _initialVisibleMessages = 50;
        [SerializeField, Min(10)] private int _loadMoreBatchSize = 30;
        [SerializeField, Min(1f)] private float _scrollSensitivity = 40f;

        private readonly List<GameObject> _spawnedChannels = new();
        private readonly List<GameObject> _spawnedSearchItems = new();
        private readonly List<GameObject> _timestamps = new();
        private readonly Dictionary<ChatRuntimeMessage, GameObject> _messageRows = new();
        private readonly HashSet<ChatRuntimeMessage> _changedMessages = new();
        private readonly List<GameObject> _spawnedChoices = new();
        private readonly List<GameObject> _spawnedStamps = new();

        private ChatService _boundService;
        private LeftMode _leftMode = LeftMode.Chats;
        private bool _stampTrayOpen;
        private bool _replyPopupOpen;
        private ChatChannelState _shownChannel;
        private int _visibleStartIndex;
        private int _shownMessageCount;
        private ChatRuntimeMessage _firstShownMessage;
        private string _lastShownTimestamp;
        private GameObject _loadMoreButtonGo;
        private GameObject _headerAvatarGo;
        private Image _headerPresenceDot;
        private bool _refreshPending;
        private int _scrollToBottomFrames;
        private bool _forceScrollNextRefresh;
        private bool _lastFooterShowTray;
        private bool _lastFooterShowReply;
        private object _lastChoiceSignature;

        private GameObject _contextMenuBackdrop;
        private GameObject _lightboxBackdrop;
        private GameObject _toastGo;
        private TMP_Text _toastText;
        private float _toastTimer;
        private Action<Sprite, string, Action<string>> _downloadImageHandler;
        private Action _openDownloadsFolderHandler;
        private Action<string> _openLinkHandler;
        private Action<ChatChannel> _addFriendHandler;

        private ChatService ActiveService => _boundService ?? _controller?.Service;
        private RectTransform OverlayHost => _windowRootRect != null ? _windowRootRect : transform as RectTransform;

        private static Color ChatAccent => AeroTheme.Accent;
        private static Color OtherBubble => AeroTheme.PanelBg;
        private static Color OwnBubble => AeroTheme.BubbleSelf;
        private static Color RowBackground => AeroTheme.WindowBody;
        private static Color SelectedRow => AeroTheme.SelectionBg;
        private static Color ControlBackground => AeroTheme.ButtonBottom;
        private static Color PopupBackground => AeroTheme.WindowBody;
        private static Color MainText => AeroTheme.TextPrimary;
        private static Color SecondaryText => AeroTheme.TextSecondary;
        private static Color OnlineColor => AeroTheme.Hex(0x21864B);
        private static Color OfflineColor => AeroTheme.Hex(0x777777);
        private static Color UnreadColor => AeroTheme.Hex(0xC82B36);

        private sealed class RightClickTrigger : MonoBehaviour, IPointerClickHandler
        {
            private Action<Vector2> _onRightClick;
            private Action _onLeftClick;

            public void Init(Action<Vector2> onRightClick, Action onLeftClick = null)
            {
                _onRightClick = onRightClick;
                _onLeftClick = onLeftClick;
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Right)
                    _onRightClick?.Invoke(eventData.position);
                else if (eventData.button == PointerEventData.InputButton.Left)
                    _onLeftClick?.Invoke();
            }
        }

        private sealed class MessageLinkClickHandler : MonoBehaviour, IPointerClickHandler
        {
            private TMP_Text _text;
            private IReadOnlyList<string> _destinations;
            private Action<string> _onClick;

            public void Bind(TMP_Text text, IReadOnlyList<string> destinations, Action<string> onClick)
            {
                _text = text;
                _destinations = destinations;
                _onClick = onClick;
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left)
                    return;

                int link = TMP_TextUtilities.FindIntersectingLink(_text, eventData.position, eventData.pressEventCamera);
                if (link >= 0 && int.TryParse(_text.textInfo.linkInfo[link].GetLinkID(), out int destination) &&
                    destination >= 0 && destination < _destinations.Count)
                    _onClick(_destinations[destination]);
            }
        }

        private sealed class BackdropDismissTrigger : MonoBehaviour, IPointerDownHandler
        {
            private Action _onDismiss;
            public void Init(Action onDismiss) => _onDismiss = onDismiss;
            public void OnPointerDown(PointerEventData eventData) => _onDismiss?.Invoke();
        }

        private void OnEnable()
        {
            if (_messageScrollRect != null)
                _messageScrollRect.scrollSensitivity = _scrollSensitivity;
            if (_navChatsButton != null)
                _navChatsButton.onClick.AddListener(ShowChatsTab);
            if (_navSearchButton != null)
                _navSearchButton.onClick.AddListener(ShowSearchTab);
            if (_searchInputField != null)
                _searchInputField.onValueChanged.AddListener(OnSearchQueryChanged);
            if (_emojiToggleButton != null)
                _emojiToggleButton.onClick.AddListener(ToggleStampTray);
            if (_replyPopupCloseButton != null)
                _replyPopupCloseButton.onClick.AddListener(CloseReplyPopup);
            if (_messageInputField != null)
            {
                _messageInputField.onValueChanged.AddListener(OnInputValueChanged);
                _messageInputField.onSubmit.AddListener(OnInputSubmit);
                _messageInputField.onSelect.AddListener(OnInputSelected);
            }
        }

        private void OnInputSelected(string _)
        {
            var service = ActiveService;
            var open = service?.OpenChannelState;
            if (open == null || !service.IsChannelAvailable(open.Channel) || _replyPopupOpen) return;
            if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
            {
                _stampTrayOpen = false;
                _replyPopupOpen = true;
                bool wasNearBottom = IsNearBottom();
                if (RefreshFooter(open) && wasNearBottom)
                    _scrollToBottomFrames = 2;
            }
        }

        public void SetImageDownloadHandlers(Action<Sprite, string, Action<string>> onDownloadImage, Action onOpenDownloadsFolder)
        {
            _downloadImageHandler = onDownloadImage;
            _openDownloadsFolderHandler = onOpenDownloadsFolder;
        }

        public void SetLinkHandler(Action<string> onOpenLink) => _openLinkHandler = onOpenLink;

        public void SetAddFriendHandler(Action<ChatChannel> onAddFriend) => _addFriendHandler = onAddFriend;

        public void BindService(ChatService service)
        {
            if (ReferenceEquals(_boundService, service))
            {
                RefreshAll();
                return;
            }

            UnbindService();
            _boundService = service;
            if (_boundService != null)
            {
                _boundService.ChannelsChanged += QueueRefresh;
                _boundService.ChannelUpdated += OnChannelUpdated;
                _boundService.MessageUpdated += OnMessageUpdated;
                _boundService.StampUnlocked += OnStampUnlocked;
            }

            if (_stampTrayRoot != null) _stampTrayRoot.SetActive(false);
            if (_replyPopupRoot != null) _replyPopupRoot.SetActive(false);
            ApplyLeftMode(LeftMode.Chats);
            RefreshAll();
        }

        public void UnbindService()
        {
            if (_boundService != null)
            {
                _boundService.ChannelsChanged -= QueueRefresh;
                _boundService.ChannelUpdated -= OnChannelUpdated;
                _boundService.MessageUpdated -= OnMessageUpdated;
                _boundService.StampUnlocked -= OnStampUnlocked;
                _boundService = null;
            }
            DismissContextMenu();
            DismissLightbox();
            _replyPopupOpen = false;
            _stampTrayOpen = false;
            _refreshPending = false;
            _scrollToBottomFrames = 0;
            _forceScrollNextRefresh = false;
            ClearMessages();
        }

        private void Start()
        {
            if (_boundService == null)
            {
                if (_controller == null)
                    _controller = GetComponent<ChatController>() ?? FindAnyObjectByType<ChatController>();
                if (_controller != null && _controller.Service != null)
                    BindService(_controller.Service);
            }
            else
            {
                RefreshAll();
            }
        }

        private void OnDisable()
        {
            UnbindService();

            if (_navChatsButton != null)
                _navChatsButton.onClick.RemoveListener(ShowChatsTab);
            if (_navSearchButton != null)
                _navSearchButton.onClick.RemoveListener(ShowSearchTab);
            if (_searchInputField != null)
                _searchInputField.onValueChanged.RemoveListener(OnSearchQueryChanged);
            if (_emojiToggleButton != null)
                _emojiToggleButton.onClick.RemoveListener(ToggleStampTray);
            if (_replyPopupCloseButton != null)
                _replyPopupCloseButton.onClick.RemoveListener(CloseReplyPopup);
            if (_messageInputField != null)
            {
                _messageInputField.onValueChanged.RemoveListener(OnInputValueChanged);
                _messageInputField.onSubmit.RemoveListener(OnInputSubmit);
                _messageInputField.onSelect.RemoveListener(OnInputSelected);
            }
        }

        // ==================== LEFT NAV TABS (CHATS / SEARCH ADD FRIEND) ====================

        private void ShowChatsTab()
        {
            ApplyLeftMode(LeftMode.Chats);
            RefreshChannelList();
        }

        private void ShowSearchTab()
        {
            if (_leftMode != LeftMode.Search && _searchInputField != null)
                _searchInputField.SetTextWithoutNotify(string.Empty);
            ApplyLeftMode(LeftMode.Search);
            RefreshSearchList();
            if (_searchInputField != null)
                _searchInputField.ActivateInputField();
        }

        private void ApplyLeftMode(LeftMode mode)
        {
            _leftMode = mode;
            if (_chatsPanelRoot != null) _chatsPanelRoot.SetActive(mode == LeftMode.Chats);
            if (_searchPanelRoot != null) _searchPanelRoot.SetActive(mode == LeftMode.Search);

            if (_navChatsIcon != null)
                _navChatsIcon.color = mode == LeftMode.Chats ? ChatAccent : SecondaryText;
            if (_navSearchIcon != null)
                _navSearchIcon.color = mode == LeftMode.Search ? ChatAccent : SecondaryText;

            if (_navIndicator != null)
            {
                var targetBtn = mode == LeftMode.Chats ? _navChatsButton : _navSearchButton;
                if (targetBtn != null)
                {
                    var btnRt = targetBtn.GetComponent<RectTransform>();
                    _navIndicator.anchoredPosition = new Vector2(_navIndicator.anchoredPosition.x, btnRt.anchoredPosition.y);
                }
            }
        }

        private void OnSearchQueryChanged(string _) => RefreshSearchList();

        private void RefreshSearchList()
        {
            ClearList(_spawnedSearchItems);
            var service = ActiveService;
            if (service == null || _searchResultsContent == null) return;

            string query = _searchInputField != null ? _searchInputField.text : string.Empty;
            var channel = service.FindDirectChannelByAccountNumber(query);
            if (channel == null) return;

            bool added = service.IsChannelUnlocked(channel);
            var rowGo = new GameObject($"SearchItem_{channel.DisplayTitle}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(_searchResultsContent, false);
            var le = rowGo.GetComponent<LayoutElement>();
            le.preferredHeight = 72f;
            le.minHeight = 72f;
            ApplySliced(rowGo.GetComponent<Image>(), _roundedSprite, RowBackground, 5f);

            CreateAvatarWidget(rowGo.transform, channel, 46f, new Vector2(14f, 0f));

            var nameTmp = CreateTmp("Name", rowGo.transform, service.ResolveChannelTitle(channel), 15f, MainText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            SetAnchors(nameTmp.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(72f, 0f), new Vector2(-86f, -8f));
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.textWrappingMode = TextWrappingModes.NoWrap;

            var numberTmp = CreateTmp("Sub", rowGo.transform, channel.PrimaryContact.AccountNumber, 12.5f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            SetAnchors(numberTmp.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(72f, 8f), new Vector2(-86f, 0f));
            numberTmp.overflowMode = TextOverflowModes.Ellipsis;
            numberTmp.textWrappingMode = TextWrappingModes.NoWrap;

            var actionGo = new GameObject("ActionBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            actionGo.transform.SetParent(rowGo.transform, false);
            var aRt = actionGo.GetComponent<RectTransform>();
            aRt.anchorMin = new Vector2(1f, 0.5f);
            aRt.anchorMax = new Vector2(1f, 0.5f);
            aRt.pivot = new Vector2(1f, 0.5f);
            aRt.anchoredPosition = new Vector2(-12f, 0f);
            aRt.sizeDelta = new Vector2(68f, 30f);
            ApplySliced(actionGo.GetComponent<Image>(), _roundedSprite, added ? ControlBackground : ChatAccent, 10f);
            var btn = actionGo.GetComponent<Button>();
            ConfigureHoverTint(btn);
            btn.interactable = !added && _addFriendHandler != null;
            if (!added)
                btn.onClick.AddListener(() => _addFriendHandler?.Invoke(channel));

            var actionLabel = CreateTmp("Label", actionGo.transform, added ? "已添加" : "添加", 12.5f, added ? MainText : AeroTheme.TextOnAccent, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(actionLabel.rectTransform, 4f, 2f);

            _spawnedSearchItems.Add(rowGo);
        }

        // ==================== INPUT BAR (/reply & /replay, NO RIGHT ARROW) ====================

        private void ToggleStampTray()
        {
            bool wasNearBottom = IsNearBottom();
            _stampTrayOpen = !_stampTrayOpen;
            var openState = ActiveService?.OpenChannelState;
            if (_stampTrayOpen)
                _replyPopupOpen = false;
            else if (openState != null && openState.WaitMode == ChatWaitMode.WaitingForChoice && openState.ActiveChoices.Count > 0)
                _replyPopupOpen = true; // closing the tray brings the pending choices back
            bool footerChanged = RefreshFooter(openState);
            if (wasNearBottom && footerChanged)
                _scrollToBottomFrames = 2;
        }

        private void CloseReplyPopup()
        {
            _replyPopupOpen = false;
            RefreshFooter(ActiveService?.OpenChannelState);
        }

        private static bool IsReplySlashCommand(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            return string.Equals(s, "/reply", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(s, "/replay", StringComparison.OrdinalIgnoreCase);
        }

        private void OnInputValueChanged(string value)
        {
            var service = ActiveService;
            var open = service?.OpenChannelState;
            if (open == null || !service.IsChannelAvailable(open.Channel)) return;

            if (IsReplySlashCommand(value))
            {
                if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
                {
                    _stampTrayOpen = false;
                    _replyPopupOpen = true;
                    bool wasNearBottom = IsNearBottom();
                    if (RefreshFooter(open) && wasNearBottom)
                        _scrollToBottomFrames = 2;
                }
            }
        }

        private void OnInputSubmit(string _)
        {
            var service = ActiveService;
            var open = service?.OpenChannelState;
            if (open == null || !service.IsChannelAvailable(open.Channel)) return;

            string text = _messageInputField != null ? _messageInputField.text.Trim() : string.Empty;

            if (IsReplySlashCommand(text))
            {
                if (_messageInputField != null)
                    _messageInputField.SetTextWithoutNotify(string.Empty);

                if (open.WaitMode == ChatWaitMode.WaitingForChoice && open.ActiveChoices.Count > 0)
                {
                    _stampTrayOpen = false;
                    _replyPopupOpen = true;
                    bool wasNearBottom = IsNearBottom();
                    if (RefreshFooter(open) && wasNearBottom)
                        _scrollToBottomFrames = 2;
                }
                else
                {
                    _replyPopupOpen = false;
                    RefreshFooter(open);
                    ShowToast("当前没有可选回复");
                }
                return;
            }

            if (string.IsNullOrEmpty(text)) return;

            if (open.WaitMode == ChatWaitMode.WaitingForChoice)
            {
                for (int i = 0; i < open.ActiveChoices.Count; i++)
                {
                    var opt = open.ActiveChoices[i];
                    string label = service.ResolveChoiceLabel(open, opt);
                    if (string.Equals(text, label, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_messageInputField != null) _messageInputField.SetTextWithoutNotify(string.Empty);
                        _replyPopupOpen = false;
                        _forceScrollNextRefresh = true;
                        service.SubmitChoice(open.Channel.Id, opt.Id);
                        return;
                    }
                }
                _replyPopupOpen = true;
                RefreshFooter(open);
                ShowToast("请从弹出的回复中选择一条");
            }
            else
            {
                ShowToast("点击输入框左侧的表情按钮发送表情");
            }
        }

        private void OnChannelUpdated(ChatChannelState state)
        {
            if (ReferenceEquals(state, ActiveService?.OpenChannelState))
                QueueRefresh();
        }

        private void OnMessageUpdated(ChatChannelState state, ChatRuntimeMessage message)
        {
            if (ReferenceEquals(_shownChannel, state))
            {
                _changedMessages.Add(message);
                QueueRefresh();
            }
        }

        private void OnStampUnlocked(ChatStamp stamp) => QueueRefresh();
        private void QueueRefresh() => _refreshPending = true;

        private void LateUpdate()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && _toastGo != null)
                    _toastGo.SetActive(false);
            }

            if (_refreshPending)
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

        private void RefreshAll()
        {
            _refreshPending = false;
            if (_leftMode == LeftMode.Chats)
                RefreshChannelList();
            else
                RefreshSearchList();
            RefreshOpenChat(ActiveService?.OpenChannelState);
        }

        // ==================== CHATS LIST (EXACT DREAMOS CHAT ITEM) ====================

        private void RefreshChannelList()
        {
            ClearList(_spawnedChannels);
            var service = ActiveService;
            if (service == null || _channelListContent == null) return;

            var ordered = service.GetOrderedChannels();
            for (int i = 0; i < ordered.Count; i++)
            {
                var state = ordered[i];
                var ch = state.Channel;
                bool selected = service.OpenChannelId == ch.Id;

                var rowGo = new GameObject($"ChatItem_{ch.DisplayTitle}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                rowGo.transform.SetParent(_channelListContent, false);
                var le = rowGo.GetComponent<LayoutElement>();
                le.preferredHeight = 78f;
                le.minHeight = 78f;

                var bg = rowGo.GetComponent<Image>();
                ApplySliced(bg, _roundedSprite, selected ? SelectedRow : RowBackground, 5f);

                var btn = rowGo.GetComponent<Button>();
                ConfigureHoverTint(btn);

                string channelId = ch.Id;
                btn.onClick.AddListener(() =>
                {
                    _replyPopupOpen = false;
                    _stampTrayOpen = false;
                    if (_messageInputField != null) _messageInputField.SetTextWithoutNotify(string.Empty);
                    _forceScrollNextRefresh = true;
                    service.OpenChannel(channelId);
                });

                var avContainer = CreateAvatarWidget(rowGo.transform, ch, 52f, new Vector2(15f, 0f));
                if (ch.Kind == ChatChannelKind.Direct && ch.PrimaryContact != null)
                    CreatePresenceDot(avContainer).color = service.IsChannelAvailable(ch) ? OnlineColor : OfflineColor;

                if (state.UnreadCount > 0 && !selected)
                    CreateUnreadBadge(rowGo.transform, state.UnreadCount);

                var nameTmp = CreateTmp("From", rowGo.transform, service.ResolveChannelTitle(ch), 15.5f, MainText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
                SetAnchors(nameTmp.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(82f, 0f), new Vector2(-68f, -10f));
                nameTmp.overflowMode = TextOverflowModes.Ellipsis;
                nameTmp.textWrappingMode = TextWrappingModes.NoWrap;

                string timeText = !string.IsNullOrEmpty(state.LastTimestampText) ? state.LastTimestampText : string.Empty;
                var timeTmp = CreateTmp("Time", rowGo.transform, timeText, 13f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
                SetAnchors(timeTmp.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-66f, 0f), new Vector2(-14f, 0f));

                string preview = state.LastMessage != null ? state.LastMessage.PreviewSummary : "暂无消息";
                var prevTmp = CreateTmp("Message", rowGo.transform, preview, 13.5f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                SetAnchors(prevTmp.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(82f, 10f), new Vector2(-66f, 0f));
                prevTmp.overflowMode = TextOverflowModes.Ellipsis;
                prevTmp.textWrappingMode = TextWrappingModes.NoWrap;

                _spawnedChannels.Add(rowGo);
            }
        }

        private void CreateUnreadBadge(Transform row, int count)
        {
            var badge = new GameObject("UnreadBadge", typeof(RectTransform), typeof(Image));
            badge.transform.SetParent(row, false);
            var rect = badge.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-14f, -20f);
            rect.sizeDelta = new Vector2(count > 99 ? 30f : count > 9 ? 24f : 18f, 18f);
            var background = badge.GetComponent<Image>();
            ApplySliced(background, count > 9 ? _roundedSprite : _badgeCircleSprite, UnreadColor, 10f);
            background.raycastTarget = false;

            string text = count > 99 ? "99+" : count.ToString();
            var label = CreateTmp("Count", badge.transform, text, 11f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
        }

        // ==================== RIGHT CHAT VIEWER (EXACT DREAMOS SPACING & BUBBLES) ====================

        private void RefreshOpenChat(ChatChannelState state)
        {
            var service = ActiveService;
            bool switched = !ReferenceEquals(_shownChannel, state);
            bool trimmedOrCleared = !switched && state != null &&
                (state.Messages.Count < _shownMessageCount ||
                 (_firstShownMessage != null && _visibleStartIndex < state.Messages.Count && !ReferenceEquals(state.Messages[_visibleStartIndex], _firstShownMessage)) ||
                 (_firstShownMessage != null && state.Messages.Count == 0));

            bool follow = switched || _forceScrollNextRefresh || _scrollToBottomFrames > 0 || IsNearBottom();
            _forceScrollNextRefresh = false;
            if (switched) _lastChoiceSignature = null;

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

            bool hasOpen = state != null;
            if (_chatWindowRoot != null) _chatWindowRoot.SetActive(hasOpen);
            if (_emptyStateHint != null) _emptyStateHint.SetActive(!hasOpen);

            if (!hasOpen)
            {
                ClearHeaderAvatar();
                if (_chatTitleText != null) _chatTitleText.text = string.Empty;
                if (_chatStatusText != null) _chatStatusText.text = string.Empty;
                return;
            }

            var ch = state.Channel;
            if (switched && _headerAvatarSlot != null)
            {
                ClearHeaderAvatar();
                var av = CreateAvatarWidget(_headerAvatarSlot, ch, 36f, Vector2.zero);
                av.anchorMin = new Vector2(0.5f, 0.5f);
                av.anchorMax = new Vector2(0.5f, 0.5f);
                av.pivot = new Vector2(0.5f, 0.5f);
                av.anchoredPosition = Vector2.zero;
                _headerAvatarGo = av.gameObject;
                if (ch.Kind == ChatChannelKind.Direct && ch.PrimaryContact != null)
                    _headerPresenceDot = CreatePresenceDot(av);
            }

            bool available = service.IsChannelAvailable(ch);
            if (_headerPresenceDot != null)
                _headerPresenceDot.color = available ? OnlineColor : OfflineColor;

            string title = service != null ? service.ResolveChannelTitle(ch) : ch.DisplayTitle;
            if (_chatTitleText != null)
                _chatTitleText.text = ch.Kind == ChatChannelKind.Group ? $"{title} ({ch.Members.Count})" : title;
            if (_chatStatusText != null)
                _chatStatusText.text = ch.Kind == ChatChannelKind.Group ? string.Empty
                    : !available ? "暂时离线" : state.TypingContact != null ? "正在输入..." : "在线";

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
                    _timestamps.Add(SpawnCenteredNotice(msg.TimestampText));
                }

                _messageRows.Add(msg, SpawnMessageRow(ch, msg));
            }

            if (state.WaitMode != ChatWaitMode.WaitingForChoice)
                _replyPopupOpen = false;

            bool footerChanged = RefreshFooter(state);
            if (follow && (switched || trimmedOrCleared || appended || footerChanged))
                _scrollToBottomFrames = 2;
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

        private void UpdateLoadMoreButton(ChatChannelState state)
        {
            if (_visibleStartIndex <= 0)
            {
                if (_loadMoreButtonGo != null)
                {
                    _loadMoreButtonGo.SetActive(false);
                    Destroy(_loadMoreButtonGo);
                    _loadMoreButtonGo = null;
                }
                return;
            }

            if (_loadMoreButtonGo == null)
            {
                var go = new GameObject("LoadMoreHistory", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                go.transform.SetParent(_messageListContent, false);
                var le = go.GetComponent<LayoutElement>();
                le.preferredHeight = 28f;
                le.minHeight = 28f;
                ApplySliced(go.GetComponent<Image>(), _roundedSprite, ControlBackground, 10f);
                go.GetComponent<Button>().onClick.AddListener(() => LoadEarlierMessages(state));
                var lbl = CreateTmp("Label", go.transform, string.Empty, 12.5f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.Center);
                Stretch(lbl.rectTransform, 12f, 2f);
                _loadMoreButtonGo = go;
            }

            _loadMoreButtonGo.transform.SetAsFirstSibling();
            var tmp = _loadMoreButtonGo.GetComponentInChildren<TMP_Text>();
            if (tmp != null)
                tmp.text = $"▲ 查看更早消息 (还有 {_visibleStartIndex} 条)";
        }

        private void LoadEarlierMessages(ChatChannelState state)
        {
            if (state == null || _visibleStartIndex <= 0 || _messageListContent == null) return;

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
                    _timestamps.Add(SpawnCenteredNotice(msg.TimestampText));
                }
                _messageRows.Add(msg, SpawnMessageRow(state.Channel, msg));
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_messageListContent);
            float deltaH = _messageListContent.rect.height - prevHeight;
            _messageListContent.anchoredPosition = new Vector2(_messageListContent.anchoredPosition.x, prevY + Mathf.Max(0f, deltaH));
        }

        private void ClearMessages()
        {
            DismissContextMenu();
            if (_loadMoreButtonGo != null)
            {
                _loadMoreButtonGo.SetActive(false);
                Destroy(_loadMoreButtonGo);
                _loadMoreButtonGo = null;
            }
            foreach (var row in _messageRows.Values)
            {
                if (row == null) continue;
                row.SetActive(false);
                Destroy(row);
            }
            ClearList(_timestamps);
            _messageRows.Clear();
            _changedMessages.Clear();
            _shownChannel = null;
            _firstShownMessage = null;
            _visibleStartIndex = 0;
            _shownMessageCount = 0;
            _lastShownTimestamp = null;
        }

        private GameObject SpawnCenteredNotice(string text)
        {
            var go = new GameObject("DateNotice", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_messageListContent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 22f;
            le.minHeight = 22f;
            var tmp = CreateTmp("Text", go.transform, text, 12f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.Center);
            Stretch(tmp.rectTransform);
            return go;
        }

        private GameObject SpawnMessageRow(ChatChannel channel, ChatRuntimeMessage msg)
        {
            if (msg.IsRecalled || msg.Kind == ChatMessageKind.SystemNotice)
                return SpawnCenteredNotice(msg.IsRecalled ? msg.RecallNotice : msg.Text);

            var service = ActiveService;
            bool isSelf = msg.IsFromPlayer;
            Color bubbleColor = isSelf ? OwnBubble : OtherBubble;

            var row = new GameObject(isSelf ? "MsgSent" : "MsgReceived", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            row.transform.SetParent(_messageListContent, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = isSelf ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            hlg.spacing = 12f;
            hlg.padding = new RectOffset(isSelf ? 64 : 10, isSelf ? 10 : 64, 0, 0);
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            row.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (isSelf)
                SpawnInlineTimeLabel(row.transform, msg, alignRight: true);

            if (!isSelf && channel.Kind == ChatChannelKind.Group)
                CreateSingleAvatar(row.transform, msg.Sender ? msg.Sender.DefaultAvatar : null, 34f);

            var col = new GameObject("ContentCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            col.transform.SetParent(row.transform, false);
            var vlg = col.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = isSelf ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            var colFitter = col.GetComponent<ContentSizeFitter>();
            colFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            colFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (!isSelf && channel.Kind == ChatChannelKind.Group && msg.Sender != null)
            {
                string senderName = service != null ? service.ResolveContactName(msg.Sender) : msg.Sender.DisplayName;
                var nameTmp = CreateTmp("SenderName", col.transform, senderName, 12f, SecondaryText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
                nameTmp.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            }

            if (msg.Kind == ChatMessageKind.Stamp)
            {
                var stampGo = new GameObject("Stamp", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                stampGo.transform.SetParent(col.transform, false);
                var sLe = stampGo.GetComponent<LayoutElement>();
                sLe.preferredWidth = 96f;
                sLe.preferredHeight = 96f;
                var sImg = stampGo.GetComponent<Image>();
                sImg.sprite = msg.Stamp ? msg.Stamp.Sprite : null;
                sImg.preserveAspect = true;
                sImg.color = Color.white;

                if (!isSelf && msg.Stamp != null)
                {
                    sImg.raycastTarget = true;
                    var capturedStamp = msg.Stamp;
                    stampGo.AddComponent<RightClickTrigger>().Init(pos => ShowStampContextMenu(capturedStamp, pos));
                }
            }
            else if (msg.Kind == ChatMessageKind.Image && msg.Image != null)
            {
                // Image message card and preview action.
                var cardGo = new GameObject("ImageBubble", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                cardGo.transform.SetParent(col.transform, false);
                ApplySliced(cardGo.GetComponent<Image>(), _chatBubbleSprite, bubbleColor, 1.5f);
                AttachBubbleTail(cardGo.transform, isSelf, bubbleColor);

                var cardVlg = cardGo.GetComponent<VerticalLayoutGroup>();
                cardVlg.padding = new RectOffset(14, 14, 14, 14);
                cardVlg.spacing = 10f;
                cardVlg.childControlWidth = true;
                cardVlg.childControlHeight = true;
                cardVlg.childForceExpandWidth = true;
                cardVlg.childForceExpandHeight = false;
                var cardFit = cardGo.GetComponent<ContentSizeFitter>();
                cardFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                cardFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var capturedImg = msg.Image;
                string imgTitle = msg.Sender != null ? $"{msg.Sender.DisplayName}_{capturedImg.name}" : capturedImg.name;

                var photoGo = new GameObject("PhotoThumb", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                photoGo.transform.SetParent(cardGo.transform, false);
                var pLe = photoGo.GetComponent<LayoutElement>();
                pLe.preferredWidth = 228f;
                pLe.preferredHeight = 144f;
                var pImg = photoGo.GetComponent<Image>();
                pImg.sprite = capturedImg;
                pImg.preserveAspect = true;
                pImg.raycastTarget = true;
                photoGo.AddComponent<RightClickTrigger>().Init(
                    onRightClick: pos => ShowImageContextMenu(capturedImg, imgTitle, pos),
                    onLeftClick: () => ShowImageLightbox(capturedImg, imgTitle));

                // Preview action.
                var viewBtnGo = new GameObject("ViewButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                viewBtnGo.transform.SetParent(cardGo.transform, false);
                var vLe = viewBtnGo.GetComponent<LayoutElement>();
                vLe.preferredHeight = 34f;
                vLe.minHeight = 34f;
                ApplySliced(viewBtnGo.GetComponent<Image>(), _roundedSprite, isSelf ? AeroTheme.WindowBody : ControlBackground, 10f);
                AttachSoftShadow(viewBtnGo.transform, 14f, 0.25f);
                var vBtn = viewBtnGo.GetComponent<Button>();
                ConfigureHoverTint(vBtn);
                vBtn.onClick.AddListener(() => ShowImageLightbox(capturedImg, imgTitle));

                var vHlg = viewBtnGo.GetComponent<HorizontalLayoutGroup>();
                vHlg.childAlignment = TextAnchor.MiddleCenter;
                vHlg.spacing = 7f;
                vHlg.childControlWidth = false;
                vHlg.childControlHeight = false;

                if (_photoIconSprite != null)
                {
                    var ic = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    ic.transform.SetParent(viewBtnGo.transform, false);
                    ic.GetComponent<RectTransform>().sizeDelta = new Vector2(16f, 14f);
                    var icImg = ic.GetComponent<Image>();
                    icImg.sprite = _photoIconSprite;
                    icImg.preserveAspect = true;
                    icImg.color = MainText;
                    icImg.raycastTarget = false;
                }
                var vLbl = CreateTmp("ViewLabel", viewBtnGo.transform, "查看", 14f, MainText, FontStyles.Normal, TextAlignmentOptions.Center);
                vLbl.rectTransform.sizeDelta = new Vector2(36f, 22f);
            }
            else
            {
                // Text message bubble.
                var bubbleGo = new GameObject("Content", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
                bubbleGo.transform.SetParent(col.transform, false);
                ApplySliced(bubbleGo.GetComponent<Image>(), _chatBubbleSprite, bubbleColor, 1.5f);
                AttachBubbleTail(bubbleGo.transform, isSelf, bubbleColor);

                var bPad = bubbleGo.GetComponent<HorizontalLayoutGroup>();
                bPad.padding = new RectOffset(15, 15, 9, 9);
                bPad.childControlWidth = true;
                bPad.childControlHeight = true;
                bPad.childForceExpandWidth = false;
                bPad.childForceExpandHeight = false;
                var bFit = bubbleGo.GetComponent<ContentSizeFitter>();
                bFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                bFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var txt = CreateTmp("Text", bubbleGo.transform, msg.Text, 15f, MainText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                txt.textWrappingMode = TextWrappingModes.Normal;
                if (_openLinkHandler != null && WebLinkText.TryCreateChatMarkup(msg.Text, out string markup, out var destinations))
                {
                    txt.text = markup;
                    txt.raycastTarget = true;
                    txt.gameObject.AddComponent<MessageLinkClickHandler>().Bind(txt, destinations, OpenLink);
                }

                var preferred = txt.GetPreferredValues(txt.text, 360f, 0f);
                txt.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Min(360f, Mathf.Max(24f, preferred.x + 6f));
            }

            if (!isSelf)
                SpawnInlineTimeLabel(row.transform, msg, alignRight: false);

            return row;
        }

        private void OpenLink(string target) => _openLinkHandler?.Invoke(target);

        private void AttachBubbleTail(Transform bubbleTransform, bool isSelf, Color color)
        {
            if (_panelIndicatorSprite == null) return;
            var tailGo = new GameObject("Indicator", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            tailGo.transform.SetParent(bubbleTransform, false);
            tailGo.GetComponent<LayoutElement>().ignoreLayout = true;

            var rt = tailGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(isSelf ? 1f : 0f, 0.5f);
            rt.anchorMax = new Vector2(isSelf ? 1f : 0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(13f, 13f);
            rt.anchoredPosition = new Vector2(isSelf ? 5.5f : -5.5f, 0f);
            // Rotate the shared bubble-tail sprite toward the sender.
            rt.localEulerAngles = new Vector3(0f, 0f, isSelf ? 270f : 90f);

            var img = tailGo.GetComponent<Image>();
            img.sprite = _panelIndicatorSprite;
            img.color = color;
            img.raycastTarget = false;
        }

        private void AttachSoftShadow(Transform parent, float expand, float alpha)
        {
            if (_roundedShadowSprite == null) return;
            var sh = new GameObject("Shadow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            sh.transform.SetParent(parent, false);
            sh.transform.SetAsFirstSibling();
            sh.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = sh.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-expand, -expand);
            rt.offsetMax = new Vector2(expand, expand);
            var img = sh.GetComponent<Image>();
            ApplySliced(img, _roundedShadowSprite, new Color(0f, 0f, 0f, alpha), 0.85f);
            img.raycastTarget = false;
        }

        private void SpawnInlineTimeLabel(Transform parent, ChatRuntimeMessage msg, bool alignRight)
        {
            string meta = msg.IsFromPlayer && msg.IsRead
                ? $"已读 {msg.TimestampText}"
                : (msg.TimestampText ?? string.Empty);
            if (string.IsNullOrEmpty(meta)) return;

            var tmp = CreateTmp("Time", parent, meta, 12f, SecondaryText, FontStyles.Normal,
                alignRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            tmp.rectTransform.sizeDelta = new Vector2(msg.IsFromPlayer && msg.IsRead ? 66f : 44f, 20f);
            var le = tmp.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = msg.IsFromPlayer && msg.IsRead ? 66f : 44f;
            le.preferredHeight = 20f;
        }

        // ==================== FOOTER (/reply POPUP + EMOJI TRAY) ====================

        private bool RefreshFooter(ChatChannelState state)
        {
            ClearList(_spawnedChoices);
            ClearList(_spawnedStamps);

            var service = ActiveService;
            if (service == null || state == null)
            {
                if (_replyPopupRoot != null) _replyPopupRoot.SetActive(false);
                if (_stampTrayRoot != null) _stampTrayRoot.SetActive(false);
                bool changed = _lastFooterShowReply || _lastFooterShowTray;
                _lastFooterShowReply = false;
                _lastFooterShowTray = false;
                return changed;
            }

            bool available = service.IsChannelAvailable(state.Channel);
            if (_messageInputField != null)
                _messageInputField.interactable = available;
            if (!available)
            {
                _replyPopupOpen = false;
                _stampTrayOpen = false;
            }

            bool hasChoices = available && state.WaitMode == ChatWaitMode.WaitingForChoice && state.ActiveChoices.Count > 0;

            // No more "/reply" gate: when a new set of choices arrives, pop them up automatically.
            object choiceSignature = hasChoices ? state.ActiveChoices[0] : null;
            if (!ReferenceEquals(choiceSignature, _lastChoiceSignature))
            {
                _lastChoiceSignature = choiceSignature;
                if (hasChoices && !_stampTrayOpen)
                    _replyPopupOpen = true;
            }

            bool showReplyPopup = hasChoices && _replyPopupOpen;
            if (_replyPopupRoot != null) _replyPopupRoot.SetActive(showReplyPopup);

            if (showReplyPopup && _choicesContainer != null)
            {
                for (int i = 0; i < state.ActiveChoices.Count; i++)
                {
                    var opt = state.ActiveChoices[i];
                    string optId = opt.Id;

                    var btnGo = new GameObject($"StoryTellerChoice_{i}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                    btnGo.transform.SetParent(_choicesContainer, false);
                    var le = btnGo.GetComponent<LayoutElement>();
                    le.preferredHeight = 36f;
                    le.minHeight = 36f;

                    ApplySliced(btnGo.GetComponent<Image>(), _roundedSprite, ControlBackground, 10f);
                    var btn = btnGo.GetComponent<Button>();
                    ConfigureHoverTint(btn);
                    btn.onClick.AddListener(() =>
                    {
                        _replyPopupOpen = false;
                        if (_messageInputField != null) _messageInputField.SetTextWithoutNotify(string.Empty);
                        _forceScrollNextRefresh = true;
                        service.SubmitChoice(state.Channel.Id, optId);
                    });

                    var lbl = CreateTmp("Text", btnGo.transform, service.ResolveChoiceLabel(state, opt), 14f, MainText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                    Stretch(lbl.rectTransform, 14f, 4f);
                    _spawnedChoices.Add(btnGo);
                }
            }

            bool waitingStamp = state.WaitMode == ChatWaitMode.WaitingForStamp;
            bool allowStamp = service.CanSubmitStamp(state);
            bool showTray = allowStamp && (waitingStamp || _stampTrayOpen);

            if (_stampTrayRoot != null) _stampTrayRoot.SetActive(showTray);
            if (_emojiToggleButton != null) _emojiToggleButton.interactable = allowStamp;

            if (_inputPlaceholderText != null)
            {
                _inputPlaceholderText.text = !available ? "对方暂时离线" : hasChoices
                    ? (showReplyPopup ? "从上方选择一个回复，或点击表情发送…" : "点击这里选择回复…")
                    : waitingStamp ? "对方在等你回个表情…" : "发个表情吧…";
            }

            if (showTray && _stampTrayContent != null)
            {
                var stamps = state.RestrictsReplyStamps ? state.AllowedStamps : service.GetUnlockedStamps();
                for (int i = 0; i < stamps.Count; i++)
                {
                    var stamp = stamps[i];
                    var sGo = new GameObject($"Stamp_{stamp.Label}", typeof(RectTransform), typeof(Image), typeof(Button));
                    sGo.transform.SetParent(_stampTrayContent, false);
                    ApplySliced(sGo.GetComponent<Image>(), _roundedSprite, RowBackground, 6f);
                    var btn = sGo.GetComponent<Button>();
                    ConfigureHoverTint(btn);

                    var captured = stamp;
                    btn.onClick.AddListener(() =>
                    {
                        _stampTrayOpen = false;
                        _forceScrollNextRefresh = true;
                        if (!service.SubmitStamp(state.Channel.Id, captured))
                        {
                            ShowToast("现在还不能发送这个表情");
                            RefreshFooter(state);
                        }
                    });

                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    iconGo.transform.SetParent(sGo.transform, false);
                    SetAnchors(iconGo.GetComponent<RectTransform>(), new Vector2(0.12f, 0.28f), new Vector2(0.88f, 0.94f), Vector2.zero, Vector2.zero);
                    var iImg = iconGo.GetComponent<Image>();
                    iImg.sprite = stamp.Sprite;
                    iImg.preserveAspect = true;

                    var sLbl = CreateTmp("Label", sGo.transform, service.ResolveStampLabel(stamp), 12f, MainText, FontStyles.Normal, TextAlignmentOptions.Center);
                    SetAnchors(sLbl.rectTransform, Vector2.zero, new Vector2(1f, 0.28f), Vector2.zero, Vector2.zero);
                    _spawnedStamps.Add(sGo);
                }
            }

            bool layoutChanged = showReplyPopup != _lastFooterShowReply || showTray != _lastFooterShowTray;
            _lastFooterShowReply = showReplyPopup;
            _lastFooterShowTray = showTray;
            return layoutChanged;
        }

        // ==================== FULLSCREEN IMAGE LIGHTBOX + LOCAL DOWNLOAD ====================

        private void ShowImageLightbox(Sprite sprite, string nameHint)
        {
            DismissContextMenu();
            DismissLightbox();
            if (sprite == null || OverlayHost == null) return;

            _lightboxBackdrop = new GameObject("ImageLightbox", typeof(RectTransform), typeof(Image));
            _lightboxBackdrop.transform.SetParent(OverlayHost, false);
            _lightboxBackdrop.transform.SetAsLastSibling();
            Stretch(_lightboxBackdrop.GetComponent<RectTransform>());
            var bg = _lightboxBackdrop.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.64f);
            bg.raycastTarget = true;
            _lightboxBackdrop.AddComponent<BackdropDismissTrigger>().Init(DismissLightbox);

            var frameGo = new GameObject("LightboxFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(_lightboxBackdrop.transform, false);
            SetAnchors(frameGo.GetComponent<RectTransform>(), new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), Vector2.zero, Vector2.zero);
            ApplySliced(frameGo.GetComponent<Image>(), _roundedSprite, PopupBackground, 6f);
            AttachSoftShadow(frameGo.transform, 24f, 0.55f);

            var imgGo = new GameObject("LargeImage", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(frameGo.transform, false);
            SetAnchors(imgGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(24f, 68f), new Vector2(-24f, -46f));
            var bigImg = imgGo.GetComponent<Image>();
            bigImg.sprite = sprite;
            bigImg.preserveAspect = true;
            bigImg.raycastTarget = false;

            var closeGo = new GameObject("CloseLightbox", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(frameGo.transform, false);
            var cRt = closeGo.GetComponent<RectTransform>();
            cRt.anchorMin = Vector2.one;
            cRt.anchorMax = Vector2.one;
            cRt.pivot = Vector2.one;
            cRt.anchoredPosition = new Vector2(-12f, -12f);
            cRt.sizeDelta = new Vector2(32f, 32f);
            ApplySliced(closeGo.GetComponent<Image>(), _roundedSprite, ControlBackground, 10f);
            var cBtn = closeGo.GetComponent<Button>();
            ConfigureHoverTint(cBtn);
            cBtn.onClick.AddListener(DismissLightbox);
            if (_closeIconSprite != null)
            {
                var ic = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(closeGo.transform, false);
                ic.GetComponent<RectTransform>().sizeDelta = new Vector2(14f, 14f);
                var icImg = ic.GetComponent<Image>();
                icImg.sprite = _closeIconSprite;
                icImg.preserveAspect = true;
                icImg.color = MainText;
                icImg.raycastTarget = false;
            }

            var barGo = new GameObject("ActionBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            barGo.transform.SetParent(frameGo.transform, false);
            var bRt = barGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f);
            bRt.anchorMax = new Vector2(1f, 0f);
            bRt.pivot = new Vector2(0.5f, 0f);
            bRt.anchoredPosition = new Vector2(0f, 16f);
            bRt.sizeDelta = new Vector2(0f, 36f);
            var bHlg = barGo.GetComponent<HorizontalLayoutGroup>();
            bHlg.childAlignment = TextAnchor.MiddleCenter;
            bHlg.spacing = 12f;
            bHlg.childControlWidth = false;
            bHlg.childControlHeight = false;

            GameObject openFolderBtnGo = null;

            CreateActionButton(barGo.transform, "DownloadBtn", "下载到「下载」", _downloadIconSprite, ChatAccent, 156f, () =>
            {
                DownloadImageToInGameDownloads(sprite, nameHint, savedFileName =>
                {
                    if (!string.IsNullOrEmpty(savedFileName) && openFolderBtnGo != null)
                        openFolderBtnGo.SetActive(true);
                });
            });

            openFolderBtnGo = CreateActionButton(barGo.transform, "OpenFolderBtn", "打开下载目录", null, ControlBackground, 126f, () =>
            {
                DismissLightbox();
                _openDownloadsFolderHandler?.Invoke();
            });
            openFolderBtnGo.SetActive(false);
        }

        private void DownloadImageToInGameDownloads(Sprite sprite, string nameHint, Action<string> onCompleted = null)
        {
            if (sprite == null)
            {
                onCompleted?.Invoke(null);
                return;
            }

            if (_downloadImageHandler != null)
            {
                _downloadImageHandler.Invoke(sprite, nameHint, savedFileName =>
                {
                    if (!string.IsNullOrEmpty(savedFileName))
                        ShowToast($"已下载到「我的电脑 / 下载」：{savedFileName}");
                    else
                        ShowToast("下载失败：无法写入虚拟文件系统");
                    onCompleted?.Invoke(savedFileName);
                });
                return;
            }

            ShowToast("未连接到桌面「我的电脑」文件系统");
            onCompleted?.Invoke(null);
        }

        private GameObject CreateActionButton(Transform parent, string name, string text, Sprite icon, Color bgColor, float width, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(width, 36f);
            ApplySliced(go.GetComponent<Image>(), _roundedSprite, bgColor, 10f);
            var btn = go.GetComponent<Button>();
            ConfigureHoverTint(btn);
            btn.onClick.AddListener(() => onClick?.Invoke());
            var foreground = bgColor == ChatAccent ? AeroTheme.TextOnAccent : MainText;

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 6f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            if (icon != null)
            {
                var ic = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(go.transform, false);
                ic.GetComponent<RectTransform>().sizeDelta = new Vector2(16f, 16f);
                var icImg = ic.GetComponent<Image>();
                icImg.sprite = icon;
                icImg.preserveAspect = true;
                icImg.color = foreground;
                icImg.raycastTarget = false;
            }

            var lbl = CreateTmp("Label", go.transform, text, 14f, foreground, FontStyles.Bold, TextAlignmentOptions.Center);
            lbl.rectTransform.sizeDelta = new Vector2(width - (icon != null ? 36f : 16f), 24f);
            return go;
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

        // ==================== RIGHT-CLICK CONTEXT MENUS ====================

        private void ShowStampContextMenu(ChatStamp stamp, Vector2 screenPos)
        {
            var service = ActiveService;
            if (service == null || stamp == null) return;
            bool owned = service.IsStampUnlocked(stamp);
            ShowContextMenu(screenPos, new (string, bool, Action)[]
            {
                (owned ? "已在表情库中" : "添加到表情", !owned, () =>
                {
                    if (service.TrySaveStamp(stamp))
                        ShowToast($"已添加到表情：{service.ResolveStampLabel(stamp)}");
                })
            });
        }

        private void ShowImageContextMenu(Sprite sprite, string nameHint, Vector2 screenPos)
        {
            if (sprite == null) return;
            ShowContextMenu(screenPos, new (string, bool, Action)[]
            {
                ("查看大图", true, () => ShowImageLightbox(sprite, nameHint)),
                ("下载到「下载」目录", true, () => DownloadImageToInGameDownloads(sprite, nameHint))
            });
        }

        private void ShowContextMenu(Vector2 screenPos, (string label, bool enabled, Action onClick)[] items)
        {
            DismissContextMenu();
            var hostRect = OverlayHost;
            if (hostRect == null) return;

            _contextMenuBackdrop = new GameObject("ContextBackdrop", typeof(RectTransform), typeof(Image));
            _contextMenuBackdrop.transform.SetParent(hostRect, false);
            _contextMenuBackdrop.transform.SetAsLastSibling();
            Stretch(_contextMenuBackdrop.GetComponent<RectTransform>());
            var backdropImg = _contextMenuBackdrop.GetComponent<Image>();
            backdropImg.color = new Color(0f, 0f, 0f, 0f);
            backdropImg.raycastTarget = true;
            _contextMenuBackdrop.AddComponent<BackdropDismissTrigger>().Init(DismissContextMenu);

            var menuGo = new GameObject("ContextMenu", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            menuGo.transform.SetParent(_contextMenuBackdrop.transform, false);
            var menuRect = menuGo.GetComponent<RectTransform>();
            menuRect.anchorMin = new Vector2(0.5f, 0.5f);
            menuRect.anchorMax = new Vector2(0.5f, 0.5f);
            menuRect.pivot = new Vector2(0f, 1f);

            var canvas = GetComponentInParent<Canvas>();
            Camera uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(hostRect, screenPos, uiCam, out var localPt))
            {
                Rect bounds = hostRect.rect;
                float clampedX = Mathf.Clamp(localPt.x + 4f, bounds.xMin + 8f, bounds.xMax - 160f);
                float clampedY = Mathf.Clamp(localPt.y - 4f, bounds.yMin + 84f, bounds.yMax - 8f);
                menuRect.anchoredPosition = new Vector2(clampedX, clampedY);
            }

            ApplySliced(menuGo.GetComponent<Image>(), _roundedSprite, PopupBackground, 10f);
            AttachSoftShadow(menuGo.transform, 16f, 0.45f);
            var vlg = menuGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            var fitter = menuGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            foreach (var item in items)
            {
                var captured = item;
                var itemGo = new GameObject("MenuItem", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                itemGo.transform.SetParent(menuGo.transform, false);
                var le = itemGo.GetComponent<LayoutElement>();
                le.minWidth = 142f;
                le.preferredHeight = 32f;
                ApplySliced(itemGo.GetComponent<Image>(), _roundedSprite, ControlBackground, 10f);
                var btn = itemGo.GetComponent<Button>();
                ConfigureHoverTint(btn);
                btn.interactable = captured.enabled;
                btn.onClick.AddListener(() =>
                {
                    DismissContextMenu();
                    captured.onClick?.Invoke();
                });

                var lbl = CreateTmp("Label", itemGo.transform, captured.label, 13.5f,
                    captured.enabled ? MainText : SecondaryText, FontStyles.Normal, TextAlignmentOptions.Center);
                Stretch(lbl.rectTransform, 10f, 2f);
            }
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
            var hostRect = OverlayHost;
            if (hostRect == null) return;

            if (_toastGo == null)
            {
                _toastGo = new GameObject("ChatToast", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
                _toastGo.transform.SetParent(hostRect, false);
                var rt = _toastGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.14f);
                rt.anchorMax = new Vector2(0.5f, 0.14f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;

                var bg = _toastGo.GetComponent<Image>();
                ApplySliced(bg, _roundedSprite, PopupBackground, 10f);
                bg.raycastTarget = false;
                AttachSoftShadow(_toastGo.transform, 14f, 0.4f);

                var hlg = _toastGo.GetComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(16, 16, 8, 8);
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                var csf = _toastGo.GetComponent<ContentSizeFitter>();
                csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                _toastText = CreateTmp("ToastText", _toastGo.transform, message, 13.5f, MainText, FontStyles.Bold, TextAlignmentOptions.Center);
            }

            _toastText.text = message;
            _toastGo.transform.SetAsLastSibling();
            _toastGo.SetActive(true);
            _toastTimer = 2.0f;
        }

        // ==================== AVATAR & UI HELPERS ====================

        private RectTransform CreateAvatarWidget(Transform parent, ChatChannel ch, float size, Vector2 pos)
        {
            if (ch.Kind == ChatChannelKind.Group && ch.Members.Count >= 2)
            {
                var maskGo = new GameObject("GroupAvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
                maskGo.transform.SetParent(parent, false);
                var rect = maskGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(size, size);
                rect.anchoredPosition = pos;

                var mImg = maskGo.GetComponent<Image>();
                mImg.sprite = _circleMaskSprite;
                mImg.color = AeroTheme.PanelAlt;
                maskGo.GetComponent<Mask>().showMaskGraphic = true;

                int count = Mathf.Min(4, ch.Members.Count);
                for (int i = 0; i < count; i++)
                {
                    var cell = new GameObject($"Member_{i}", typeof(RectTransform), typeof(Image));
                    cell.transform.SetParent(maskGo.transform, false);
                    var cRect = cell.GetComponent<RectTransform>();
                    float x0 = (i % 2) * 0.5f;
                    float y0 = i < 2 ? 0.5f : 0f;
                    cRect.anchorMin = new Vector2(x0, y0);
                    cRect.anchorMax = new Vector2(x0 + 0.5f, y0 + 0.5f);
                    cRect.offsetMin = new Vector2(0.5f, 0.5f);
                    cRect.offsetMax = new Vector2(-0.5f, -0.5f);
                    var cImg = cell.GetComponent<Image>();
                    cImg.sprite = ch.Members[i] ? ch.Members[i].DefaultAvatar : null;
                    cImg.color = cImg.sprite != null ? Color.white : (ch.Members[i] ? ch.Members[i].AccentColor : Color.gray);
                }

                return rect;
            }

            var av = CreateSingleAvatar(parent, ch.DisplayIcon, size);
            av.anchorMin = new Vector2(0f, 0.5f);
            av.anchorMax = new Vector2(0f, 0.5f);
            av.pivot = new Vector2(0f, 0.5f);
            av.anchoredPosition = pos;
            return av;
        }

        private Image CreatePresenceDot(RectTransform avatar)
        {
            var dot = new GameObject("PresenceDot", typeof(RectTransform), typeof(Image), typeof(Outline));
            dot.transform.SetParent(avatar.parent, false);
            var rect = dot.GetComponent<RectTransform>();
            rect.anchorMin = avatar.anchorMin;
            rect.anchorMax = avatar.anchorMax;
            rect.anchoredPosition = avatar.anchoredPosition +
                Vector2.Scale(avatar.sizeDelta, new Vector2(0.84f, 0.16f) - avatar.pivot);
            rect.sizeDelta = new Vector2(10f, 10f);

            var image = dot.GetComponent<Image>();
            image.sprite = _statusOnlineSprite;
            image.raycastTarget = false;
            var outline = dot.GetComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = new Vector2(1.25f, -1.25f);
            return image;
        }

        private void ClearHeaderAvatar()
        {
            if (_headerAvatarGo != null)
                Destroy(_headerAvatarGo);
            if (_headerPresenceDot != null)
                Destroy(_headerPresenceDot.gameObject);
            _headerAvatarGo = null;
            _headerPresenceDot = null;
        }

        private RectTransform CreateSingleAvatar(Transform parent, Sprite sprite, float size)
        {
            var maskGo = new GameObject("Profile", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(LayoutElement));
            maskGo.transform.SetParent(parent, false);
            var rect = maskGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(size, size);
            var le = maskGo.GetComponent<LayoutElement>();
            le.preferredWidth = size;
            le.preferredHeight = size;
            le.minWidth = size;
            le.minHeight = size;

            var mImg = maskGo.GetComponent<Image>();
            mImg.sprite = _circleMaskSprite;
            mImg.color = Color.white;
            maskGo.GetComponent<Mask>().showMaskGraphic = false;

            var imgGo = new GameObject("Image", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(maskGo.transform, false);
            Stretch(imgGo.GetComponent<RectTransform>());
            var img = imgGo.GetComponent<Image>();
            img.sprite = sprite;
            img.color = sprite != null ? Color.white : ChatAccent;
            return rect;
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

        private static void ApplySliced(Image img, Sprite sprite, Color color, float ppuMultiplier)
        {
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = sprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = ppuMultiplier;
            }
            img.color = color;
        }

        private static void ConfigureHoverTint(Button btn)
        {
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = AeroTheme.Hex(0xF1F1F1);
            cb.pressedColor = AeroTheme.Hex(0xDFDFDF);
            cb.selectedColor = Color.white;
            cb.fadeDuration = 0.05f;
            btn.colors = cb;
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
