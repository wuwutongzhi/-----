using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WWChat;

namespace DesktopGame
{
    public sealed class QQChatAppView : MonoBehaviour
    {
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

        private QQConversationListView _conversations;
        private QQMessageListView _messages;
        private QQMessageComposer _composer;
        private QQChatImageLightbox _lightbox;
        private ChatService _boundService;
        private bool _serviceAttached;
        private bool _serviceConfigured;
        private bool _refreshPending;

        public void SetImageDownloadHandlers(Action<Sprite, string, Action<string>> onDownloadImage, Action onOpenDownloadsFolder)
        {
            EnsureViews();
            _lightbox.SetDownloadHandlers(onDownloadImage, onOpenDownloadsFolder);
        }

        public void SetLinkHandler(Action<string> onOpenLink)
        {
            EnsureViews();
            _messages.SetLinkHandler(onOpenLink);
        }

        public void SetAddFriendHandler(Action<ChatChannel> onAddFriend)
        {
            EnsureViews();
            _conversations.SetAddFriendHandler(onAddFriend);
        }

        public void BindService(ChatService service)
        {
            _serviceConfigured = true;
            if (!ReferenceEquals(_boundService, service))
            {
                DetachService();
                _boundService = service;
            }

            if (_boundService == null || !isActiveAndEnabled)
                return;

            AttachService();
            RefreshAll();
        }

        public void UnbindService()
        {
            _serviceConfigured = true;
            DetachService();
            _boundService = null;
        }

        private void OnEnable()
        {
            if (_messageScrollRect != null)
                _messageScrollRect.scrollSensitivity = _scrollSensitivity;

            if (_boundService != null)
            {
                AttachService();
                RefreshAll();
            }
        }

        private void Start()
        {
            if (_serviceConfigured)
                return;

            if (_controller == null)
                _controller = GetComponent<ChatController>() ?? FindAnyObjectByType<ChatController>();
            if (_controller != null && _controller.Service != null)
                BindService(_controller.Service);
        }

        private void OnDisable() => DetachService();

        private void OnDestroy()
        {
            UnbindService();
            _conversations?.SetAddFriendHandler(null);
            _messages?.SetLinkHandler(null);
            _lightbox?.SetDownloadHandlers(null, null);
        }

        private void EnsureViews()
        {
            if (_conversations != null)
                return;

            var ui = new QQChatUiFactory(_font, _roundedSprite, _roundedShadowSprite, _circleMaskSprite, _statusOnlineSprite);
            var overlayHost = _windowRootRect != null ? _windowRootRect : transform as RectTransform;
            _lightbox = new QQChatImageLightbox(ui, overlayHost, _downloadIconSprite, _closeIconSprite);
            _messages = new QQMessageListView(ui, _lightbox, transform, overlayHost,
                _chatWindowRoot, _emptyStateHint, _headerAvatarSlot, _chatTitleText, _chatStatusText,
                _messageScrollRect, _messageListContent, _initialVisibleMessages, _loadMoreBatchSize,
                _chatBubbleSprite, _panelIndicatorSprite, _photoIconSprite);
            _composer = new QQMessageComposer(ui, _messages, _lightbox.ShowToast,
                _replyPopupRoot, _choicesContainer, _replyPopupCloseButton, _emojiToggleButton,
                _stampTrayRoot, _stampTrayContent, _messageInputField, _inputPlaceholderText);
            _conversations = new QQConversationListView(ui, PrepareChannelSelection, _badgeCircleSprite,
                _navChatsButton, _navChatsIcon, _navSearchButton, _navSearchIcon, _navIndicator,
                _chatsPanelRoot, _channelListContent, _searchPanelRoot, _searchInputField, _searchResultsContent);
        }

        private void AttachService()
        {
            if (_serviceAttached)
                return;

            EnsureViews();
            _conversations.Bind(_boundService);
            _messages.Bind(_boundService);
            _composer.Bind(_boundService);

            _serviceAttached = true;
            _boundService.ChannelsChanged += QueueRefresh;
            _boundService.ChannelUpdated += OnChannelUpdated;
            _boundService.MessageUpdated += OnMessageUpdated;
            _boundService.StampUnlocked += OnStampUnlocked;
        }

        private void DetachService()
        {
            if (!_serviceAttached)
                return;

            _serviceAttached = false;
            _boundService.ChannelsChanged -= QueueRefresh;
            _boundService.ChannelUpdated -= OnChannelUpdated;
            _boundService.MessageUpdated -= OnMessageUpdated;
            _boundService.StampUnlocked -= OnStampUnlocked;
            _refreshPending = false;

            _conversations.Unbind();
            _composer.Unbind();
            _messages.Unbind();
            _lightbox.Clear();
        }

        private void PrepareChannelSelection()
        {
            _composer.PrepareChannelSelection();
            _messages.FollowOnNextRefresh();
        }

        private void OnChannelUpdated(ChatChannelState state)
        {
            if (_serviceAttached && ReferenceEquals(state, _boundService.OpenChannelState))
                QueueRefresh();
        }

        private void OnMessageUpdated(ChatChannelState state, ChatRuntimeMessage message)
        {
            if (_serviceAttached && _messages.MarkMessageChanged(state, message))
                QueueRefresh();
        }

        private void OnStampUnlocked(ChatStamp stamp) => QueueRefresh();
        private void QueueRefresh() => _refreshPending = true;

        private void LateUpdate()
        {
            if (!_serviceAttached)
                return;

            _lightbox.Tick(Time.unscaledDeltaTime);
            if (_refreshPending)
                RefreshAll();
            _messages.ApplyPendingScroll();
        }

        private void RefreshAll()
        {
            _refreshPending = false;
            _conversations.Refresh();
            var state = _boundService.OpenChannelState;
            var (switched, follow, contentChanged) = _messages.Refresh(state);
            if (state == null)
                return;

            bool footerChanged = _composer.RefreshForChannel(state, switched);
            if (follow && (contentChanged || footerChanged))
                _messages.RequestScrollToBottom();
        }

        internal sealed class RightClickTrigger : MonoBehaviour, IPointerClickHandler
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

        internal sealed class MessageLinkClickHandler : MonoBehaviour, IPointerClickHandler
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

        internal sealed class BackdropDismissTrigger : MonoBehaviour, IPointerDownHandler
        {
            private Action _onDismiss;
            public void Init(Action onDismiss) => _onDismiss = onDismiss;
            public void OnPointerDown(PointerEventData eventData) => _onDismiss?.Invoke();
        }
    }
}
