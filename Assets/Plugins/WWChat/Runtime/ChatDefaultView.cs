using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace WWChat
{
    /// <summary>
    /// Ready-to-use UI Toolkit Desktop Chat App View:
    /// Left sidebar (Direct & Group channels, unread red dots, auto-float by latest message, timestamps)
    /// + Right conversation pane (left/right bubbles, group sender names, timestamps, read receipts, typing indicator,
    /// 3-choice reply buttons, and JINE/Minamisan-style stamp tray).
    /// </summary>
    [AddComponentMenu("WWChat/Default Chat View")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class ChatDefaultView : MonoBehaviour
    {
        private const string ResourcePath = "WWChat/";
        private static readonly string[] CjkFonts =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "PingFang SC",
            "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Zen Hei"
        };

        [SerializeField] private ChatController _controller;
        [SerializeField] private PanelSettings _panelSettings;
        [SerializeField] private Font _font;
        [SerializeField] private string _windowTitle = "WWChat";
        [SerializeField] private bool _startVisible = true;

        private UIDocument _document;
        private PanelSettings _runtimeSettings;
        private FontAsset _runtimeFont;
        private VisualElement _root;
        private VisualElement _window;
        private Label _totalBadge;
        private ScrollView _channelList;
        private Label _chatHeaderTitle;
        private Label _chatHeaderStatus;
        private ScrollView _messageFeed;
        private VisualElement _choicesBar;
        private VisualElement _stampTray;
        private Button _toggleStampsBtn;
        private bool _stampTrayExpanded = true;
        private bool _isVisible;

        public bool IsVisible => _isVisible;

        private void Reset() => _controller = GetComponent<ChatController>();

        private void OnEnable()
        {
            if (!_controller)
                _controller = GetComponent<ChatController>();
            if (!_controller)
                _controller = FindAnyObjectByType<ChatController>();

            _document = GetComponent<UIDocument>();
            if (_document == null || _document.rootVisualElement == null)
                return;

            ConfigurePanel();
            BuildUI();

            if (_controller != null && _controller.Service != null)
            {
                _controller.Service.ChannelsChanged += RefreshAll;
                _controller.Service.ChannelUpdated += OnChannelUpdated;
            }

            SetVisible(_startVisible);
            RefreshAll();
        }

        private void OnDisable()
        {
            if (_controller != null && _controller.Service != null)
            {
                _controller.Service.ChannelsChanged -= RefreshAll;
                _controller.Service.ChannelUpdated -= OnChannelUpdated;
            }

            _root?.RemoveFromHierarchy();
            _root = null;
            if (_runtimeSettings) Destroy(_runtimeSettings);
            if (_runtimeFont) Destroy(_runtimeFont);
            _runtimeSettings = null;
            _runtimeFont = null;
        }

        public void SetVisible(bool visible)
        {
            _isVisible = visible;
            if (_root != null)
                _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

            if (!visible && _controller?.Service != null)
                _controller.Service.CloseOpenChannel();
            else if (visible)
                RefreshAll();
        }

        public void ToggleVisible() => SetVisible(!_isVisible);

        private void ConfigurePanel()
        {
            if (_document.parentUI)
                return;

            var settings = _panelSettings ? _panelSettings : _document.panelSettings;
            if (!settings)
            {
                _runtimeSettings = ScriptableObject.CreateInstance<PanelSettings>();
                _runtimeSettings.name = "WWChat Panel";
                _runtimeSettings.hideFlags = HideFlags.DontSave;
                _runtimeSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ResourcePath + "ChatDefaultTheme");
                _runtimeSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _runtimeSettings.referenceResolution = new Vector2Int(1280, 720);
                _runtimeSettings.screenMatchMode = PanelScreenMatchMode.Expand;
                _runtimeSettings.sortingOrder = 55;
                settings = _runtimeSettings;
            }

            _document.panelSettings = settings;
        }

        private void BuildUI()
        {
            _root = new VisualElement { name = "ww-chat-root", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("wwchat-overlay");

            var style = Resources.Load<StyleSheet>(ResourcePath + "ChatDefaultView");
            if (style)
                _root.styleSheets.Add(style);

            _runtimeFont = CreateFont();
            if (_runtimeFont)
            {
                _runtimeFont.hideFlags = HideFlags.DontSave;
                _root.style.unityFontDefinition = FontDefinition.FromSDFFont(_runtimeFont);
            }

            _window = new VisualElement { name = "ww-chat-window" };
            _window.AddToClassList("wwchat-window");
            _root.Add(_window);

            // Title Bar
            var titleBar = new VisualElement();
            titleBar.AddToClassList("wwchat-titlebar");
            var titleLeft = new VisualElement();
            titleLeft.style.flexDirection = FlexDirection.Row;
            titleLeft.style.alignItems = Align.Center;
            var titleLbl = new Label(_windowTitle);
            titleLbl.AddToClassList("wwchat-title");
            titleLeft.Add(titleLbl);
            _totalBadge = new Label("0");
            _totalBadge.AddToClassList("wwchat-red-dot");
            _totalBadge.style.display = DisplayStyle.None;
            titleLeft.Add(_totalBadge);
            titleBar.Add(titleLeft);

            var closeBtn = new Button(() => SetVisible(false)) { text = "×" };
            closeBtn.AddToClassList("wwchat-close-btn");
            titleBar.Add(closeBtn);
            _window.Add(titleBar);

            // Body Split (Left channel list + Right chat pane)
            var body = new VisualElement();
            body.AddToClassList("wwchat-body");
            _window.Add(body);

            var sidebar = new VisualElement();
            sidebar.AddToClassList("wwchat-sidebar");
            var sidebarHeader = new Label("消息列表");
            sidebarHeader.AddToClassList("wwchat-sidebar-header");
            sidebar.Add(sidebarHeader);
            _channelList = new ScrollView(ScrollViewMode.Vertical);
            _channelList.AddToClassList("wwchat-channel-list");
            sidebar.Add(_channelList);
            body.Add(sidebar);

            var chatPane = new VisualElement();
            chatPane.AddToClassList("wwchat-pane");
            body.Add(chatPane);

            var chatHeader = new VisualElement();
            chatHeader.AddToClassList("wwchat-pane-header");
            _chatHeaderTitle = new Label("选择一个聊天");
            _chatHeaderTitle.AddToClassList("wwchat-pane-title");
            _chatHeaderStatus = new Label(string.Empty);
            _chatHeaderStatus.AddToClassList("wwchat-pane-status");
            chatHeader.Add(_chatHeaderTitle);
            chatHeader.Add(_chatHeaderStatus);
            chatPane.Add(chatHeader);

            _messageFeed = new ScrollView(ScrollViewMode.Vertical);
            _messageFeed.AddToClassList("wwchat-feed");
            chatPane.Add(_messageFeed);

            _choicesBar = new VisualElement();
            _choicesBar.AddToClassList("wwchat-choices");
            chatPane.Add(_choicesBar);

            var stampBarHeader = new VisualElement();
            stampBarHeader.AddToClassList("wwchat-stamp-bar-header");
            _toggleStampsBtn = new Button(() =>
            {
                _stampTrayExpanded = !_stampTrayExpanded;
                RefreshFooter();
            }) { text = "表情包 ▾" };
            _toggleStampsBtn.AddToClassList("wwchat-stamp-toggle");
            stampBarHeader.Add(_toggleStampsBtn);
            chatPane.Add(stampBarHeader);

            _stampTray = new VisualElement();
            _stampTray.AddToClassList("wwchat-stamp-tray");
            chatPane.Add(_stampTray);

            _document.rootVisualElement.Add(_root);
        }

        private void OnChannelUpdated(ChatChannelState state)
        {
            if (!_isVisible || _controller?.Service == null)
                return;

            RefreshChannelList();
            if (state != null && string.Equals(state.Channel.Id, _controller.Service.OpenChannelId, StringComparison.Ordinal))
            {
                RefreshOpenChat(state);
            }
        }

        private void RefreshAll()
        {
            if (_root == null || _controller?.Service == null)
                return;

            var service = _controller.Service;
            int totalUnread = service.TotalUnreadCount;
            _totalBadge.text = totalUnread > 99 ? "99+" : totalUnread.ToString();
            _totalBadge.style.display = totalUnread > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            RefreshChannelList();
            RefreshOpenChat(service.OpenChannelState);
        }

        private void RefreshChannelList()
        {
            var service = _controller?.Service;
            if (_channelList == null || service == null)
                return;

            _channelList.Clear();
            var ordered = service.GetOrderedChannels();
            foreach (var state in ordered)
            {
                var ch = state.Channel;
                var item = new Button(() => service.OpenChannel(ch.Id));
                item.AddToClassList("wwchat-channel-item");
                item.EnableInClassList("wwchat-channel-selected", string.Equals(service.OpenChannelId, ch.Id, StringComparison.Ordinal));

                var avatar = BuildAvatarElement(ch.DisplayIcon, ch.DisplayTitle, ch.PrimaryContact ? ch.PrimaryContact.AccentColor : new Color(0.48f, 0.68f, 0.92f));
                item.Add(avatar);

                var info = new VisualElement();
                info.AddToClassList("wwchat-channel-info");

                var topRow = new VisualElement();
                topRow.AddToClassList("wwchat-row-between");
                string prefix = ch.Kind == ChatChannelKind.Group ? "[群] " : string.Empty;
                var nameLbl = new Label(prefix + ch.DisplayTitle);
                nameLbl.AddToClassList("wwchat-channel-name");
                topRow.Add(nameLbl);

                if (!string.IsNullOrEmpty(state.LastTimestampText))
                {
                    var timeLbl = new Label(state.LastTimestampText);
                    timeLbl.AddToClassList("wwchat-channel-time");
                    topRow.Add(timeLbl);
                }
                info.Add(topRow);

                var bottomRow = new VisualElement();
                bottomRow.AddToClassList("wwchat-row-between");
                string preview = state.LastMessage != null
                    ? state.LastMessage.PreviewSummary
                    : "暂无消息";
                var previewLbl = new Label(preview);
                previewLbl.AddToClassList("wwchat-channel-preview");
                bottomRow.Add(previewLbl);

                if (state.UnreadCount > 0)
                {
                    var badge = new Label(state.UnreadCount > 99 ? "99+" : state.UnreadCount.ToString());
                    badge.AddToClassList("wwchat-red-dot");
                    bottomRow.Add(badge);
                }
                info.Add(bottomRow);

                item.Add(info);
                _channelList.Add(item);
            }
        }

        private void RefreshOpenChat(ChatChannelState state)
        {
            if (_messageFeed == null)
                return;

            _messageFeed.Clear();
            if (state == null)
            {
                _chatHeaderTitle.text = "选择一个联系人或群聊";
                _chatHeaderStatus.text = string.Empty;
                _choicesBar.Clear();
                _choicesBar.style.display = DisplayStyle.None;
                _stampTray.Clear();
                _stampTray.style.display = DisplayStyle.None;
                return;
            }

            var ch = state.Channel;
            _chatHeaderTitle.text = ch.Kind == ChatChannelKind.Group
                ? $"{ch.DisplayTitle} ({ch.Members.Count})"
                : ch.DisplayTitle;
            _chatHeaderStatus.text = ch.Kind == ChatChannelKind.Direct && state.TypingContact != null
                ? "对方正在输入…"
                : string.Empty;

            foreach (var msg in state.Messages)
            {
                _messageFeed.Add(BuildMessageElement(ch, msg));
            }

            _messageFeed.schedule.Execute(() =>
            {
                if (_messageFeed.verticalScroller != null)
                    _messageFeed.scrollOffset = new Vector2(0f, float.MaxValue);
            });

            RefreshFooter();
        }

        private void RefreshFooter()
        {
            var service = _controller?.Service;
            var state = service?.OpenChannelState;
            _choicesBar.Clear();
            _stampTray.Clear();

            if (state == null)
            {
                _choicesBar.style.display = DisplayStyle.None;
                _stampTray.style.display = DisplayStyle.None;
                return;
            }

            // 1. 3-choice (or N-choice) reply buttons
            bool hasChoices = state.WaitMode == ChatWaitMode.WaitingForChoice && state.ActiveChoices.Count > 0;
            _choicesBar.style.display = hasChoices ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasChoices)
            {
                foreach (var choice in state.ActiveChoices)
                {
                    string optId = choice.Id;
                    var btn = new Button(() => service.SubmitChoice(state.Channel.Id, optId))
                    {
                        text = choice.ButtonLabel
                    };
                    btn.AddToClassList("wwchat-choice-btn");
                    _choicesBar.Add(btn);
                }
            }

            // 2. Stamp Tray (when WaitingForStamp OR free-stamp idle mode)
            bool waitingStamp = state.WaitMode == ChatWaitMode.WaitingForStamp;
            bool canFreeStamp = !state.HasActiveThread && !state.IsBusySending && state.Channel.AllowFreeStamp;
            bool allowStamps = waitingStamp || canFreeStamp;
            bool showTray = allowStamps && (waitingStamp || _stampTrayExpanded);

            _toggleStampsBtn.text = showTray ? "表情包 ▾" : "表情包 ▸";
            _toggleStampsBtn.SetEnabled(allowStamps);
            _stampTray.style.display = showTray ? DisplayStyle.Flex : DisplayStyle.None;

            if (showTray)
            {
                var stamps = waitingStamp && state.AllowedStamps.Count > 0
                    ? state.AllowedStamps
                    : service.GetUnlockedStamps();

                foreach (var stamp in stamps)
                {
                    var captured = stamp;
                    var btn = new Button(() => service.SubmitStamp(state.Channel.Id, captured));
                    btn.AddToClassList("wwchat-stamp-btn");
                    if (captured.Sprite != null)
                    {
                        var img = new Image { sprite = captured.Sprite, scaleMode = ScaleMode.ScaleToFit };
                        img.AddToClassList("wwchat-stamp-icon");
                        btn.Add(img);
                    }
                    var lbl = new Label(captured.Label);
                    lbl.AddToClassList("wwchat-stamp-label");
                    btn.Add(lbl);
                    _stampTray.Add(btn);
                }
            }
        }

        private VisualElement BuildMessageElement(ChatChannel channel, ChatRuntimeMessage msg)
        {
            if (msg.IsRecalled || msg.Kind == ChatMessageKind.SystemNotice)
            {
                var sys = new Label(msg.IsRecalled ? msg.RecallNotice : msg.Text);
                sys.AddToClassList("wwchat-system-pill");
                return sys;
            }

            var row = new VisualElement();
            row.AddToClassList("wwchat-msg-row");
            row.AddToClassList(msg.IsFromPlayer ? "wwchat-msg-right" : "wwchat-msg-left");

            if (!msg.IsFromPlayer)
            {
                var sprite = msg.Sender ? msg.Sender.ResolveAvatar(msg.AvatarVariantKey) : null;
                var color = msg.Sender ? msg.Sender.AccentColor : new Color(0.6f, 0.7f, 0.9f);
                row.Add(BuildAvatarElement(sprite, msg.Sender ? msg.Sender.DisplayName : "?", color));
            }

            var col = new VisualElement();
            col.AddToClassList("wwchat-msg-col");
            if (msg.IsFromPlayer)
                col.style.alignItems = Align.FlexEnd;

            // Show sender name in Group chats for non-player messages
            if (!msg.IsFromPlayer && channel.Kind == ChatChannelKind.Group && msg.Sender != null)
            {
                var senderLbl = new Label(msg.Sender.DisplayName);
                senderLbl.AddToClassList("wwchat-group-sender");
                senderLbl.style.color = msg.Sender.AccentColor;
                col.Add(senderLbl);
            }

            var bubbleLine = new VisualElement();
            bubbleLine.AddToClassList("wwchat-bubble-line");

            var metaCol = new VisualElement();
            metaCol.AddToClassList("wwchat-msg-meta");
            if (msg.IsFromPlayer && msg.IsRead)
            {
                var readLbl = new Label("已读");
                readLbl.AddToClassList("wwchat-read-label");
                metaCol.Add(readLbl);
            }
            if (!string.IsNullOrEmpty(msg.TimestampText))
            {
                var tsLbl = new Label(msg.TimestampText);
                tsLbl.AddToClassList("wwchat-msg-time");
                metaCol.Add(tsLbl);
            }

            VisualElement contentEl;
            if (msg.Kind == ChatMessageKind.Stamp)
            {
                var stampBox = new VisualElement();
                stampBox.AddToClassList("wwchat-msg-stamp-box");
                if (msg.Stamp != null && msg.Stamp.Sprite != null)
                {
                    var img = new Image { sprite = msg.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("wwchat-msg-stamp-img");
                    stampBox.Add(img);
                }
                else
                {
                    var fallback = new Label(msg.Stamp != null ? $"[{msg.Stamp.Label}]" : "[表情]");
                    fallback.AddToClassList("wwchat-bubble-text");
                    stampBox.Add(fallback);
                }
                contentEl = stampBox;
            }
            else if (msg.Kind == ChatMessageKind.Image && msg.Image != null)
            {
                var img = new Image { sprite = msg.Image, scaleMode = ScaleMode.ScaleToFit };
                img.AddToClassList("wwchat-msg-photo");
                contentEl = img;
            }
            else
            {
                var bubble = new VisualElement();
                bubble.AddToClassList("wwchat-bubble");
                bubble.AddToClassList(msg.IsFromPlayer ? "wwchat-bubble-self" : "wwchat-bubble-other");
                var textLbl = new Label(msg.Text) { enableRichText = true };
                textLbl.AddToClassList("wwchat-bubble-text");
                bubble.Add(textLbl);
                contentEl = bubble;
            }

            if (msg.IsFromPlayer)
            {
                bubbleLine.Add(metaCol);
                bubbleLine.Add(contentEl);
            }
            else
            {
                bubbleLine.Add(contentEl);
                bubbleLine.Add(metaCol);
            }

            col.Add(bubbleLine);
            row.Add(col);
            return row;
        }

        private static VisualElement BuildAvatarElement(Sprite sprite, string fallbackName, Color accent)
        {
            var box = new VisualElement();
            box.AddToClassList("wwchat-avatar");
            if (sprite != null)
            {
                var img = new Image { sprite = sprite, scaleMode = ScaleMode.ScaleAndCrop };
                img.style.width = Length.Percent(100);
                img.style.height = Length.Percent(100);
                box.Add(img);
            }
            else
            {
                box.style.backgroundColor = accent;
                string initial = !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName.Substring(0, 1) : "?";
                var lbl = new Label(initial);
                lbl.AddToClassList("wwchat-avatar-initial");
                box.Add(lbl);
            }
            return box;
        }

        private FontAsset CreateFont()
        {
            if (_font)
            {
                var f = FontAsset.CreateFontAsset(_font);
                if (f) return f;
            }

#if !UNITY_WEBGL || UNITY_EDITOR
            var installed = Font.GetOSInstalledFontNames();
            foreach (var family in CjkFonts)
            {
                if (!Array.Exists(installed, name => string.Equals(name, family, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var f = FontAsset.CreateFontAsset(family, null, 42);
                if (f) return f;
            }
#endif
            return null;
        }
    }
}
