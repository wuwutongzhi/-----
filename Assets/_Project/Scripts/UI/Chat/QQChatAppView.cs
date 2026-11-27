using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWChat;

namespace DesktopGame
{
    /// <summary>
    /// PC QQ-style UGUI Chat App powered by WWChat.ChatService.
    /// Uses real PNG Sprite assets (9-sliced window panel, blue header, left/right tailed speech bubbles,
    /// circular avatar masks, red dot pills, choice/send buttons, anime avatars, and chibi stickers) — zero procedural textures.
    /// </summary>
    public sealed class QQChatAppView : MonoBehaviour
    {
        [Header("WWChat Data")]
        [SerializeField] private ChatController _controller;

        [Header("Font")]
        [SerializeField] private TMP_FontAsset _font;

        [Header("Real PNG UI Sprites (9-sliced)")]
        [SerializeField] private Sprite _windowPanelSprite;
        [SerializeField] private Sprite _headerBarSprite;
        [SerializeField] private Sprite _bubbleLeftSprite;
        [SerializeField] private Sprite _bubbleRightSprite;
        [SerializeField] private Sprite _choiceButtonSprite;
        [SerializeField] private Sprite _sendButtonSprite;
        [SerializeField] private Sprite _redDotSprite;
        [SerializeField] private Sprite _circleMaskSprite;
        [SerializeField] private Sprite _emojiIconSprite;

        [Header("Scene UI Containers")]
        [SerializeField] private RectTransform _channelListContent;
        [SerializeField] private TMP_Text _totalUnreadText;
        [SerializeField] private GameObject _totalUnreadBadge;
        [SerializeField] private GameObject _chatWindowRoot;
        [SerializeField] private TMP_Text _chatTitleText;
        [SerializeField] private TMP_Text _chatStatusText;
        [SerializeField] private Button _chatCloseButton;
        [SerializeField] private ScrollRect _messageScrollRect;
        [SerializeField] private RectTransform _messageListContent;
        [SerializeField] private GameObject _emptyStateHint;
        [SerializeField] private RectTransform _choicesContainer;
        [SerializeField] private Button _emojiToggleButton;
        [SerializeField] private GameObject _stampTrayRoot;
        [SerializeField] private RectTransform _stampTrayContent;
        [SerializeField] private Button _bottomCloseButton;
        [SerializeField] private Button _bottomSendButton;
        [SerializeField] private TMP_Text _inputHintText;

        [Header("Demo Quick Test Buttons (Optional)")]
        [SerializeField] private Button _simulatePushButton;

        private readonly List<GameObject> _spawnedChannels = new();
        private readonly List<GameObject> _spawnedMessages = new();
        private readonly List<GameObject> _spawnedChoices = new();
        private readonly List<GameObject> _spawnedStamps = new();

        private ChatService _boundService;
        private bool _stampTrayOpen;
        private string _selectedChoiceId;
        private int _simulateIndex;

        private ChatService ActiveService => _boundService ?? _controller?.Service;

        private static readonly Color TextDark = new(0.11f, 0.13f, 0.17f, 1f);
        private static readonly Color TextMuted = new(0.49f, 0.53f, 0.59f, 1f);
        private static readonly Color RowNormal = new(1f, 1f, 1f, 0f);
        private static readonly Color RowSelected = new(0.89f, 0.95f, 1f, 1f);
        private static readonly Color DividerColor = new(0.91f, 0.93f, 0.96f, 1f);

        private void OnEnable()
        {
            if (_chatCloseButton != null)
                _chatCloseButton.onClick.AddListener(CloseChatWindow);
            if (_bottomCloseButton != null)
                _bottomCloseButton.onClick.AddListener(CloseChatWindow);
            if (_emojiToggleButton != null)
                _emojiToggleButton.onClick.AddListener(ToggleStampTray);
            if (_bottomSendButton != null)
                _bottomSendButton.onClick.AddListener(SendSelectedChoice);
            if (_simulatePushButton != null)
                _simulatePushButton.onClick.AddListener(SimulateIncomingThread);
        }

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
                _boundService.ChannelsChanged += RefreshAll;
                _boundService.ChannelUpdated += OnChannelUpdated;
            }

            if (_stampTrayRoot != null)
                _stampTrayRoot.SetActive(false);

            RefreshAll();
        }

        public void UnbindService()
        {
            if (_boundService != null)
            {
                _boundService.ChannelsChanged -= RefreshAll;
                _boundService.ChannelUpdated -= OnChannelUpdated;
                _boundService = null;
            }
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

            if (_chatCloseButton != null)
                _chatCloseButton.onClick.RemoveListener(CloseChatWindow);
            if (_bottomCloseButton != null)
                _bottomCloseButton.onClick.RemoveListener(CloseChatWindow);
            if (_emojiToggleButton != null)
                _emojiToggleButton.onClick.RemoveListener(ToggleStampTray);
            if (_bottomSendButton != null)
                _bottomSendButton.onClick.RemoveListener(SendSelectedChoice);
            if (_simulatePushButton != null)
                _simulatePushButton.onClick.RemoveListener(SimulateIncomingThread);
        }

        private void CloseChatWindow()
        {
            _selectedChoiceId = null;
            _stampTrayOpen = false;
            if (_stampTrayRoot != null)
                _stampTrayRoot.SetActive(false);
            ActiveService?.CloseOpenChannel();
            RefreshAll();
        }

        private void ToggleStampTray()
        {
            _stampTrayOpen = !_stampTrayOpen;
            RefreshFooter(ActiveService?.OpenChannelState);
        }

        private void SendSelectedChoice()
        {
            var service = ActiveService;
            var open = service?.OpenChannelState;
            if (open == null || open.WaitMode != ChatWaitMode.WaitingForChoice)
                return;

            string targetId = _selectedChoiceId;
            if (string.IsNullOrEmpty(targetId) && open.ActiveChoices.Count > 0)
                targetId = open.ActiveChoices[0].Id;

            if (!string.IsNullOrEmpty(targetId))
            {
                _selectedChoiceId = null;
                service.SubmitChoice(open.Channel.Id, targetId);
            }
        }

        private void SimulateIncomingThread()
        {
            var service = ActiveService;
            if (service == null || service.Database == null || service.Database.Threads.Count == 0)
                return;

            var threads = service.Database.Threads;
            var thread = threads[_simulateIndex % threads.Count];
            _simulateIndex++;
            if (thread != null)
                service.TryStartThread(thread, force: true);
        }

        private void OnChannelUpdated(ChatChannelState state)
        {
            RefreshChannelList();
            var service = ActiveService;
            if (service != null && state != null && service.OpenChannelId == state.Channel.Id)
                RefreshOpenChat(state);
        }

        private void RefreshAll()
        {
            RefreshChannelList();
            RefreshOpenChat(ActiveService?.OpenChannelState);
        }

        private void RefreshChannelList()
        {
            ClearList(_spawnedChannels);
            var service = ActiveService;
            if (service == null || _channelListContent == null)
                return;

            int totalUnread = service.TotalUnreadCount;
            if (_totalUnreadBadge != null)
                _totalUnreadBadge.SetActive(totalUnread > 0);
            if (_totalUnreadText != null)
                _totalUnreadText.text = totalUnread > 99 ? "99+" : totalUnread.ToString();

            var ordered = service.GetOrderedChannels();
            for (int i = 0; i < ordered.Count; i++)
            {
                var state = ordered[i];
                var ch = state.Channel;
                bool selected = service.OpenChannelId == ch.Id;

                var rowGo = new GameObject($"Channel_{ch.DisplayTitle}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                rowGo.transform.SetParent(_channelListContent, false);
                var le = rowGo.GetComponent<LayoutElement>();
                le.preferredHeight = 68f;
                le.minHeight = 68f;

                var bg = rowGo.GetComponent<Image>();
                bg.color = selected ? RowSelected : RowNormal;

                string channelId = ch.Id;
                rowGo.GetComponent<Button>().onClick.AddListener(() =>
                {
                    _selectedChoiceId = null;
                    service.OpenChannel(channelId);
                });

                // Circular Avatar (Direct: 1 avatar; Group: 2x2 QQ-style composite if members exist)
                var avContainer = CreateAvatarWidget(rowGo.transform, ch, 46f, new Vector2(14f, 0f), anchorLeft: true);
                avContainer.anchoredPosition = new Vector2(14f, 0f);

                // Name + Time row
                var nameTmp = CreateTmp("Name", rowGo.transform, ch.DisplayTitle, 17f, TextDark, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
                SetAnchors(nameTmp.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(72f, 2f), new Vector2(-70f, -8f));
                nameTmp.overflowMode = TextOverflowModes.Ellipsis;
                nameTmp.textWrappingMode = TextWrappingModes.NoWrap;

                string timeText = !string.IsNullOrEmpty(state.LastTimestampText) ? state.LastTimestampText : string.Empty;
                var timeTmp = CreateTmp("Time", rowGo.transform, timeText, 13f, TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
                SetAnchors(timeTmp.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 1f), new Vector2(-68f, 2f), new Vector2(-12f, -8f));

                // Preview + Red Dot row (left contact list never shows "typing...", only real last message)
                string preview = state.LastMessage != null
                    ? state.LastMessage.PreviewSummary
                    : "暂无消息";
                var prevTmp = CreateTmp("Preview", rowGo.transform, preview, 13.5f, TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                SetAnchors(prevTmp.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(72f, 8f), new Vector2(-46f, -2f));
                prevTmp.overflowMode = TextOverflowModes.Ellipsis;
                prevTmp.textWrappingMode = TextWrappingModes.NoWrap;

                if (state.UnreadCount > 0)
                {
                    var badgeGo = new GameObject("RedDot", typeof(RectTransform), typeof(Image));
                    badgeGo.transform.SetParent(rowGo.transform, false);
                    var bRect = badgeGo.GetComponent<RectTransform>();
                    bRect.anchorMin = new Vector2(1f, 0f);
                    bRect.anchorMax = new Vector2(1f, 0f);
                    bRect.pivot = new Vector2(1f, 0f);
                    bRect.anchoredPosition = new Vector2(-12f, 11f);
                    bRect.sizeDelta = new Vector2(state.UnreadCount > 9 ? 28f : 21f, 21f);
                    var bImg = badgeGo.GetComponent<Image>();
                    bImg.sprite = _redDotSprite;
                    bImg.type = _redDotSprite != null && _redDotSprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                    bImg.color = _redDotSprite != null ? Color.white : new Color(0.95f, 0.24f, 0.28f, 1f);

                    var cntTmp = CreateTmp("Count", badgeGo.transform, state.UnreadCount > 99 ? "99+" : state.UnreadCount.ToString(),
                        12f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
                    Stretch(cntTmp.rectTransform);
                }

                // Bottom hairline divider
                var div = new GameObject("Divider", typeof(RectTransform), typeof(Image));
                div.transform.SetParent(rowGo.transform, false);
                var dRect = div.GetComponent<RectTransform>();
                dRect.anchorMin = new Vector2(0f, 0f);
                dRect.anchorMax = new Vector2(1f, 0f);
                dRect.pivot = new Vector2(0.5f, 0f);
                dRect.offsetMin = new Vector2(72f, 0f);
                dRect.offsetMax = new Vector2(-12f, 1f);
                div.GetComponent<Image>().color = DividerColor;

                _spawnedChannels.Add(rowGo);
            }
        }

        private void RefreshOpenChat(ChatChannelState state)
        {
            ClearList(_spawnedMessages);

            bool hasOpen = state != null;
            if (_chatWindowRoot != null)
                _chatWindowRoot.SetActive(hasOpen);
            if (_emptyStateHint != null)
                _emptyStateHint.SetActive(!hasOpen);

            if (!hasOpen)
                return;

            var ch = state.Channel;
            if (_chatTitleText != null)
                _chatTitleText.text = ch.Kind == ChatChannelKind.Group ? $"{ch.DisplayTitle} ({ch.Members.Count})" : ch.DisplayTitle;
            if (_chatStatusText != null)
                _chatStatusText.text = ch.Kind == ChatChannelKind.Direct && state.TypingContact != null ? "对方正在输入..." : string.Empty;

            string lastShownTimestamp = null;
            for (int i = 0; i < state.Messages.Count; i++)
            {
                var msg = state.Messages[i];

                // QQ-style centered timestamp divider (shown on first message or when timestamp string changes)
                if (!string.IsNullOrEmpty(msg.TimestampText) && msg.TimestampText != lastShownTimestamp && msg.Kind != ChatMessageKind.SystemNotice)
                {
                    lastShownTimestamp = msg.TimestampText;
                    SpawnCenteredNotice(msg.TimestampText, isTimestamp: true);
                }

                SpawnMessageRow(ch, msg);
            }

            RefreshFooter(state);

            if (_messageScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                _messageScrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void SpawnCenteredNotice(string text, bool isTimestamp)
        {
            var go = new GameObject(isTimestamp ? "Timestamp" : "SystemNotice", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_messageListContent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 24f;
            le.minHeight = 24f;

            var tmp = CreateTmp("Text", go.transform, text, 12.5f, TextMuted, FontStyles.Normal, TextAlignmentOptions.Center);
            Stretch(tmp.rectTransform);
            _spawnedMessages.Add(go);
        }

        private void SpawnMessageRow(ChatChannel channel, ChatRuntimeMessage msg)
        {
            if (msg.IsRecalled || msg.Kind == ChatMessageKind.SystemNotice)
            {
                SpawnCenteredNotice(msg.IsRecalled ? msg.RecallNotice : msg.Text, isTimestamp: false);
                return;
            }

            bool isSelf = msg.IsFromPlayer;

            var row = new GameObject(isSelf ? "MsgRight" : "MsgLeft", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            row.transform.SetParent(_messageListContent, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = isSelf ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            hlg.spacing = 10f;
            hlg.padding = new RectOffset(isSelf ? 90 : 14, isSelf ? 14 : 90, 4, 6);
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var rowFitter = row.GetComponent<ContentSizeFitter>();
            rowFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Left side avatar (other)
            if (!isSelf)
                CreateSingleAvatar(row.transform, msg.Sender ? msg.Sender.DefaultAvatar : null, msg.Sender ? msg.Sender.DisplayName : "?", 40f);

            // Message Column (Sender name in group chat + bubble/stamp + read tag)
            var col = new GameObject("ContentCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            col.transform.SetParent(row.transform, false);
            var vlg = col.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = isSelf ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            vlg.spacing = 3f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            var colFitter = col.GetComponent<ContentSizeFitter>();
            colFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            colFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (!isSelf && channel.Kind == ChatChannelKind.Group && msg.Sender != null)
            {
                var nameTmp = CreateTmp("SenderName", col.transform, msg.Sender.DisplayName, 12.5f, TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                var nLe = nameTmp.gameObject.AddComponent<LayoutElement>();
                nLe.preferredHeight = 18f;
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
            }
            else if (msg.Kind == ChatMessageKind.Image && msg.Image != null)
            {
                var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                photoGo.transform.SetParent(col.transform, false);
                var pLe = photoGo.GetComponent<LayoutElement>();
                pLe.preferredWidth = 200f;
                pLe.preferredHeight = 140f;
                var pImg = photoGo.GetComponent<Image>();
                pImg.sprite = msg.Image;
                pImg.preserveAspect = true;
            }
            else
            {
                // Real 9-sliced QQ Speech Bubble Sprite (Left Gray / Right Sky-Blue with pointer tail!)
                var bubbleGo = new GameObject("Bubble", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
                bubbleGo.transform.SetParent(col.transform, false);
                var bImg = bubbleGo.GetComponent<Image>();
                var bubbleSprite = isSelf ? _bubbleRightSprite : _bubbleLeftSprite;
                bImg.sprite = bubbleSprite;
                bImg.type = bubbleSprite != null && bubbleSprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                bImg.color = bubbleSprite != null ? Color.white : (isSelf ? new Color(0.12f, 0.70f, 1f, 1f) : new Color(0.93f, 0.94f, 0.95f, 1f));

                var bPad = bubbleGo.GetComponent<HorizontalLayoutGroup>();
                bPad.padding = new RectOffset(isSelf ? 16 : 22, isSelf ? 22 : 16, 10, 10);
                bPad.childControlWidth = true;
                bPad.childControlHeight = true;
                bPad.childForceExpandWidth = false;
                bPad.childForceExpandHeight = false;

                var bFit = bubbleGo.GetComponent<ContentSizeFitter>();
                bFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                bFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var txt = CreateTmp("Text", bubbleGo.transform, msg.Text, 16f, isSelf ? Color.white : TextDark, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                txt.textWrappingMode = TextWrappingModes.Normal;
                var preferred = txt.GetPreferredValues(msg.Text, 310f, 0f);
                var tLe = txt.gameObject.AddComponent<LayoutElement>();
                tLe.preferredWidth = Mathf.Min(310f, Mathf.Max(28f, preferred.x + 6f));
            }

            if (isSelf && msg.IsRead)
            {
                var readTmp = CreateTmp("ReadTag", col.transform, "已读", 11f, TextMuted, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
                var rLe = readTmp.gameObject.AddComponent<LayoutElement>();
                rLe.preferredHeight = 15f;
            }

            // Right side avatar (player)
            if (isSelf)
                CreateSingleAvatar(row.transform, msg.Sender ? msg.Sender.DefaultAvatar : null, "我", 40f);

            _spawnedMessages.Add(row);
        }

        private void RefreshFooter(ChatChannelState state)
        {
            ClearList(_spawnedChoices);
            ClearList(_spawnedStamps);

            var service = ActiveService;
            if (service == null || state == null)
                return;

            // 1. 3-Choice Reply Buttons
            bool hasChoices = state.WaitMode == ChatWaitMode.WaitingForChoice && state.ActiveChoices.Count > 0;
            if (_choicesContainer != null)
                _choicesContainer.gameObject.SetActive(hasChoices);

            if (hasChoices && _choicesContainer != null)
            {
                if (string.IsNullOrEmpty(_selectedChoiceId))
                    _selectedChoiceId = state.ActiveChoices[0].Id;

                for (int i = 0; i < state.ActiveChoices.Count; i++)
                {
                    var opt = state.ActiveChoices[i];
                    string optId = opt.Id;

                    var btnGo = new GameObject($"Choice_{i}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                    btnGo.transform.SetParent(_choicesContainer, false);
                    var le = btnGo.GetComponent<LayoutElement>();
                    le.preferredHeight = 36f;
                    le.minHeight = 36f;

                    var img = btnGo.GetComponent<Image>();
                    img.sprite = _choiceButtonSprite;
                    img.type = _choiceButtonSprite != null && _choiceButtonSprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                    img.color = Color.white;

                    btnGo.GetComponent<Button>().onClick.AddListener(() =>
                    {
                        _selectedChoiceId = null;
                        service.SubmitChoice(state.Channel.Id, optId);
                    });

                    var lbl = CreateTmp("Label", btnGo.transform, opt.ButtonLabel, 15f, new Color(0.11f, 0.36f, 0.68f, 1f), FontStyles.Normal, TextAlignmentOptions.Center);
                    Stretch(lbl.rectTransform, 12f, 4f);
                    _spawnedChoices.Add(btnGo);
                }
            }

            // 2. Stamp Tray
            bool waitingStamp = state.WaitMode == ChatWaitMode.WaitingForStamp;
            bool canFreeStamp = !state.HasActiveThread && !state.IsBusySending && state.Channel.AllowFreeStamp;
            bool allowStamp = waitingStamp || canFreeStamp;
            bool showTray = allowStamp && (waitingStamp || _stampTrayOpen);

            if (_stampTrayRoot != null)
                _stampTrayRoot.SetActive(showTray);

            if (_inputHintText != null)
            {
                _inputHintText.text = hasChoices
                    ? "请选择一条快捷回复，或点击右下角发送"
                    : waitingStamp
                        ? "对方正在等你发表情包回复…"
                        : canFreeStamp
                            ? "点击左上角笑脸图标，可随时发送表情包互动"
                            : "等待对方回复中…";
            }

            if (showTray && _stampTrayContent != null)
            {
                var stamps = waitingStamp && state.AllowedStamps.Count > 0
                    ? state.AllowedStamps
                    : service.GetUnlockedStamps();

                for (int i = 0; i < stamps.Count; i++)
                {
                    var stamp = stamps[i];
                    var sGo = new GameObject($"Stamp_{stamp.Label}", typeof(RectTransform), typeof(Image), typeof(Button));
                    sGo.transform.SetParent(_stampTrayContent, false);
                    var sBg = sGo.GetComponent<Image>();
                    sBg.color = new Color(0.96f, 0.98f, 1f, 1f);

                    var captured = stamp;
                    sGo.GetComponent<Button>().onClick.AddListener(() =>
                    {
                        _stampTrayOpen = false;
                        service.SubmitStamp(state.Channel.Id, captured);
                    });

                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    iconGo.transform.SetParent(sGo.transform, false);
                    var iRect = iconGo.GetComponent<RectTransform>();
                    iRect.anchorMin = new Vector2(0.12f, 0.28f);
                    iRect.anchorMax = new Vector2(0.88f, 0.94f);
                    iRect.offsetMin = Vector2.zero;
                    iRect.offsetMax = Vector2.zero;
                    var iImg = iconGo.GetComponent<Image>();
                    iImg.sprite = stamp.Sprite;
                    iImg.preserveAspect = true;

                    var sLbl = CreateTmp("Label", sGo.transform, stamp.Label, 12f, TextDark, FontStyles.Normal, TextAlignmentOptions.Center);
                    SetAnchors(sLbl.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.28f), Vector2.zero, Vector2.zero);

                    _spawnedStamps.Add(sGo);
                }
            }
        }

        private RectTransform CreateAvatarWidget(Transform parent, ChatChannel ch, float size, Vector2 pos, bool anchorLeft)
        {
            // For Group Chats with multiple contacts, render QQ-style circular 2x2 mosaic avatar!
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
                mImg.color = new Color(0.92f, 0.94f, 0.97f, 1f);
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
                    cImg.preserveAspect = false;
                    cImg.color = cImg.sprite != null ? Color.white : (ch.Members[i] ? ch.Members[i].AccentColor : Color.gray);
                }

                return rect;
            }

            var av = CreateSingleAvatar(parent, ch.DisplayIcon, ch.DisplayTitle, size);
            av.anchorMin = new Vector2(0f, 0.5f);
            av.anchorMax = new Vector2(0f, 0.5f);
            av.pivot = new Vector2(0f, 0.5f);
            av.anchoredPosition = pos;
            return av;
        }

        private RectTransform CreateSingleAvatar(Transform parent, Sprite sprite, string fallback, float size)
        {
            var maskGo = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(LayoutElement));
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

            var imgGo = new GameObject("Photo", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(maskGo.transform, false);
            Stretch(imgGo.GetComponent<RectTransform>());
            var img = imgGo.GetComponent<Image>();
            img.sprite = sprite;
            img.color = sprite != null ? Color.white : new Color(0.55f, 0.72f, 0.94f, 1f);
            img.preserveAspect = false;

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
                    Destroy(list[i]);
            list.Clear();
        }
    }
}
