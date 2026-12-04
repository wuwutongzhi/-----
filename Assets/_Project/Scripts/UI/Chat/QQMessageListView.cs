using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWChat;
using static DesktopGame.QQChatUiFactory;

namespace DesktopGame
{
    internal sealed class QQMessageListView
    {
        private readonly QQChatUiFactory _ui;
        private readonly QQChatImageLightbox _lightbox;
        private readonly Transform _viewRoot;
        private readonly RectTransform _overlayHost;
        private readonly GameObject _chatWindowRoot;
        private readonly GameObject _emptyStateHint;
        private readonly RectTransform _headerAvatarSlot;
        private readonly TMP_Text _chatTitleText;
        private readonly TMP_Text _chatStatusText;
        private readonly ScrollRect _messageScrollRect;
        private readonly RectTransform _messageListContent;
        private readonly int _initialVisibleMessages;
        private readonly int _loadMoreBatchSize;
        private readonly Sprite _chatBubbleSprite;
        private readonly Sprite _panelIndicatorSprite;
        private readonly Sprite _photoIconSprite;
        private readonly List<GameObject> _timestamps = new();
        private readonly Dictionary<ChatRuntimeMessage, GameObject> _messageRows = new();
        private readonly HashSet<ChatRuntimeMessage> _changedMessages = new();

        private ChatService _service;
        private Action<string> _openLinkHandler;
        private ChatChannelState _shownChannel;
        private int _visibleStartIndex;
        private int _shownMessageCount;
        private ChatRuntimeMessage _firstShownMessage;
        private string _lastShownTimestamp;
        private GameObject _loadMoreButtonGo;
        private GameObject _headerAvatarGo;
        private Image _headerPresenceDot;
        private int _scrollToBottomFrames;
        private bool _forceScrollNextRefresh;
        private GameObject _contextMenuBackdrop;

        internal QQMessageListView(QQChatUiFactory ui, QQChatImageLightbox lightbox, Transform viewRoot, RectTransform overlayHost,
            GameObject chatWindowRoot, GameObject emptyStateHint, RectTransform headerAvatarSlot, TMP_Text chatTitleText,
            TMP_Text chatStatusText, ScrollRect messageScrollRect, RectTransform messageListContent, int initialVisibleMessages,
            int loadMoreBatchSize, Sprite chatBubbleSprite, Sprite panelIndicatorSprite, Sprite photoIconSprite)
        {
            _ui = ui;
            _lightbox = lightbox;
            _viewRoot = viewRoot;
            _overlayHost = overlayHost;
            _chatWindowRoot = chatWindowRoot;
            _emptyStateHint = emptyStateHint;
            _headerAvatarSlot = headerAvatarSlot;
            _chatTitleText = chatTitleText;
            _chatStatusText = chatStatusText;
            _messageScrollRect = messageScrollRect;
            _messageListContent = messageListContent;
            _initialVisibleMessages = initialVisibleMessages;
            _loadMoreBatchSize = loadMoreBatchSize;
            _chatBubbleSprite = chatBubbleSprite;
            _panelIndicatorSprite = panelIndicatorSprite;
            _photoIconSprite = photoIconSprite;
        }

        internal void SetLinkHandler(Action<string> handler) => _openLinkHandler = handler;
        internal void Bind(ChatService service) => _service = service;

        internal void Unbind()
        {
            _service = null;
            _scrollToBottomFrames = 0;
            _forceScrollNextRefresh = false;
            ClearMessages();
            RefreshHeader(null, switched: false);
        }

        internal bool MarkMessageChanged(ChatChannelState state, ChatRuntimeMessage message)
        {
            if (!ReferenceEquals(_shownChannel, state))
                return false;

            _changedMessages.Add(message);
            return true;
        }

        internal void FollowOnNextRefresh() => _forceScrollNextRefresh = true;
        internal void RequestScrollToBottom() => _scrollToBottomFrames = 2;

        internal void ApplyPendingScroll()
        {
            if (_scrollToBottomFrames <= 0 || _messageScrollRect == null || _messageListContent == null)
                return;

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_messageListContent);
            _messageScrollRect.velocity = Vector2.zero;
            _messageScrollRect.verticalNormalizedPosition = 0f;
            _scrollToBottomFrames--;
        }

        internal (bool Switched, bool Follow, bool ContentChanged) Refresh(ChatChannelState state)
        {
            bool switched = !ReferenceEquals(_shownChannel, state);
            bool trimmedOrCleared = !switched && state != null &&
                (state.Messages.Count < _shownMessageCount ||
                 (_firstShownMessage != null && _visibleStartIndex < state.Messages.Count && !ReferenceEquals(state.Messages[_visibleStartIndex], _firstShownMessage)) ||
                 (_firstShownMessage != null && state.Messages.Count == 0));

            bool follow = switched || _forceScrollNextRefresh || _scrollToBottomFrames > 0 || IsNearBottom();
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

            RefreshHeader(state, switched);
            if (state == null)
                return (switched, follow, false);

            UpdateLoadMoreButton(state);
            RefreshChangedRows(state.Channel);
            bool appended = AppendMessages(state);
            return (switched, follow, switched || trimmedOrCleared || appended);
        }

        private void RefreshHeader(ChatChannelState state, bool switched)
        {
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
                var av = _ui.CreateAvatarWidget(_headerAvatarSlot, ch, 36f, Vector2.zero);
                av.anchorMin = new Vector2(0.5f, 0.5f);
                av.anchorMax = new Vector2(0.5f, 0.5f);
                av.pivot = new Vector2(0.5f, 0.5f);
                av.anchoredPosition = Vector2.zero;
                _headerAvatarGo = av.gameObject;
                if (ch.Kind == ChatChannelKind.Direct && ch.PrimaryContact != null)
                    _headerPresenceDot = _ui.CreatePresenceDot(av);
            }

            var service = _service;
            bool available = service.IsChannelAvailable(ch);
            if (_headerPresenceDot != null)
                _headerPresenceDot.color = available ? OnlineColor : OfflineColor;

            string title = service != null ? service.ResolveChannelTitle(ch) : ch.DisplayTitle;
            if (_chatTitleText != null)
                _chatTitleText.text = ch.Kind == ChatChannelKind.Group ? $"{title} ({ch.Members.Count})" : title;
            if (_chatStatusText != null)
                _chatStatusText.text = ch.Kind == ChatChannelKind.Group ? string.Empty
                    : !available ? "暂时离线" : state.TypingContact != null ? "正在输入..." : "在线";
        }

        private void RefreshChangedRows(ChatChannel channel)
        {
            foreach (var msg in _changedMessages)
            {
                if (!_messageRows.TryGetValue(msg, out var oldRow)) continue;
                var row = SpawnMessageRow(channel, msg);
                row.transform.SetSiblingIndex(oldRow.transform.GetSiblingIndex());
                _ui.DestroyGenerated(oldRow);
                _messageRows[msg] = row;
            }
            _changedMessages.Clear();
        }

        private bool AppendMessages(ChatChannelState state)
        {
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

                _messageRows.Add(msg, SpawnMessageRow(state.Channel, msg));
            }
            return appended;
        }

        internal bool IsNearBottom()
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
                _ui.DestroyGenerated(_loadMoreButtonGo);
                _loadMoreButtonGo = null;
                return;
            }

            if (_loadMoreButtonGo == null)
            {
                var go = new GameObject("LoadMoreHistory", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                go.transform.SetParent(_messageListContent, false);
                var le = go.GetComponent<LayoutElement>();
                le.preferredHeight = 28f;
                le.minHeight = 28f;
                ApplySliced(go.GetComponent<Image>(), _ui.RoundedSprite, ControlBackground, 10f);
                go.GetComponent<Button>().onClick.AddListener(() => LoadEarlierMessages(state));
                var lbl = _ui.CreateTmp("Label", go.transform, string.Empty, 12.5f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.Center);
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

            AppendMessages(state);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_messageListContent);
            float deltaH = _messageListContent.rect.height - prevHeight;
            _messageListContent.anchoredPosition = new Vector2(_messageListContent.anchoredPosition.x, prevY + Mathf.Max(0f, deltaH));
        }

        private void ClearMessages()
        {
            DismissContextMenu();
            _ui.DestroyGenerated(_loadMoreButtonGo);
            _loadMoreButtonGo = null;
            foreach (var row in _messageRows.Values)
                _ui.DestroyGenerated(row);
            _ui.ClearList(_timestamps);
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
            var tmp = _ui.CreateTmp("Text", go.transform, text, 12f, SecondaryText, FontStyles.Normal, TextAlignmentOptions.Center);
            Stretch(tmp.rectTransform);
            return go;
        }

        private GameObject SpawnMessageRow(ChatChannel channel, ChatRuntimeMessage msg)
        {
            if (msg.IsRecalled || msg.Kind == ChatMessageKind.SystemNotice)
                return SpawnCenteredNotice(msg.IsRecalled ? msg.RecallNotice : msg.Text);

            var service = _service;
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
                _ui.CreateSingleAvatar(row.transform, msg.Sender ? msg.Sender.DefaultAvatar : null, 34f);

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
                var nameTmp = _ui.CreateTmp("SenderName", col.transform, senderName, 12f, SecondaryText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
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
                    stampGo.AddComponent<QQChatAppView.RightClickTrigger>().Init(pos => ShowStampContextMenu(capturedStamp, pos));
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
                photoGo.AddComponent<QQChatAppView.RightClickTrigger>().Init(
                    onRightClick: pos => ShowImageContextMenu(capturedImg, imgTitle, pos),
                    onLeftClick: () => ShowImageLightbox(capturedImg, imgTitle));

                // Preview action.
                var viewBtnGo = new GameObject("ViewButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                viewBtnGo.transform.SetParent(cardGo.transform, false);
                var vLe = viewBtnGo.GetComponent<LayoutElement>();
                vLe.preferredHeight = 34f;
                vLe.minHeight = 34f;
                ApplySliced(viewBtnGo.GetComponent<Image>(), _ui.RoundedSprite, isSelf ? AeroTheme.WindowBody : ControlBackground, 10f);
                _ui.AttachSoftShadow(viewBtnGo.transform, 14f, 0.25f);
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
                var vLbl = _ui.CreateTmp("ViewLabel", viewBtnGo.transform, "查看", 14f, MainText, FontStyles.Normal, TextAlignmentOptions.Center);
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

                var txt = _ui.CreateTmp("Text", bubbleGo.transform, msg.Text, 15f, MainText, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                txt.textWrappingMode = TextWrappingModes.Normal;
                if (_openLinkHandler != null && WebLinkText.TryCreateChatMarkup(msg.Text, out string markup, out var destinations))
                {
                    txt.text = markup;
                    txt.raycastTarget = true;
                    txt.gameObject.AddComponent<QQChatAppView.MessageLinkClickHandler>().Bind(txt, destinations, OpenLink);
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

        private void SpawnInlineTimeLabel(Transform parent, ChatRuntimeMessage msg, bool alignRight)
        {
            string meta = msg.IsFromPlayer && msg.IsRead
                ? $"已读 {msg.TimestampText}"
                : (msg.TimestampText ?? string.Empty);
            if (string.IsNullOrEmpty(meta)) return;

            var tmp = _ui.CreateTmp("Time", parent, meta, 12f, SecondaryText, FontStyles.Normal,
                alignRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            tmp.rectTransform.sizeDelta = new Vector2(msg.IsFromPlayer && msg.IsRead ? 66f : 44f, 20f);
            var le = tmp.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = msg.IsFromPlayer && msg.IsRead ? 66f : 44f;
            le.preferredHeight = 20f;
        }

        private void ShowImageLightbox(Sprite sprite, string nameHint)
        {
            DismissContextMenu();
            _lightbox.Show(sprite, nameHint);
        }

        private void ShowStampContextMenu(ChatStamp stamp, Vector2 screenPos)
        {
            var service = _service;
            if (service == null || stamp == null) return;
            bool owned = service.IsStampUnlocked(stamp);
            ShowContextMenu(screenPos, new (string, bool, Action)[]
            {
                (owned ? "已在表情库中" : "添加到表情", !owned, () =>
                {
                    if (service.TrySaveStamp(stamp))
                        _lightbox.ShowToast($"已添加到表情：{service.ResolveStampLabel(stamp)}");
                })
            });
        }

        private void ShowImageContextMenu(Sprite sprite, string nameHint, Vector2 screenPos)
        {
            if (sprite == null) return;
            ShowContextMenu(screenPos, new (string, bool, Action)[]
            {
                ("查看大图", true, () => ShowImageLightbox(sprite, nameHint)),
                ("下载到「下载」目录", true, () => _lightbox.DownloadImage(sprite, nameHint))
            });
        }

        private void ShowContextMenu(Vector2 screenPos, (string label, bool enabled, Action onClick)[] items)
        {
            DismissContextMenu();
            var hostRect = _overlayHost;
            if (hostRect == null) return;

            _contextMenuBackdrop = new GameObject("ContextBackdrop", typeof(RectTransform), typeof(Image));
            _contextMenuBackdrop.transform.SetParent(hostRect, false);
            _contextMenuBackdrop.transform.SetAsLastSibling();
            Stretch(_contextMenuBackdrop.GetComponent<RectTransform>());
            var backdropImg = _contextMenuBackdrop.GetComponent<Image>();
            backdropImg.color = new Color(0f, 0f, 0f, 0f);
            backdropImg.raycastTarget = true;
            _contextMenuBackdrop.AddComponent<QQChatAppView.BackdropDismissTrigger>().Init(DismissContextMenu);

            var menuGo = new GameObject("ContextMenu", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            menuGo.transform.SetParent(_contextMenuBackdrop.transform, false);
            var menuRect = menuGo.GetComponent<RectTransform>();
            menuRect.anchorMin = new Vector2(0.5f, 0.5f);
            menuRect.anchorMax = new Vector2(0.5f, 0.5f);
            menuRect.pivot = new Vector2(0f, 1f);

            var canvas = _viewRoot.GetComponentInParent<Canvas>();
            Camera uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(hostRect, screenPos, uiCam, out var localPt))
            {
                Rect bounds = hostRect.rect;
                float clampedX = Mathf.Clamp(localPt.x + 4f, bounds.xMin + 8f, bounds.xMax - 160f);
                float clampedY = Mathf.Clamp(localPt.y - 4f, bounds.yMin + 84f, bounds.yMax - 8f);
                menuRect.anchoredPosition = new Vector2(clampedX, clampedY);
            }

            ApplySliced(menuGo.GetComponent<Image>(), _ui.RoundedSprite, PopupBackground, 10f);
            _ui.AttachSoftShadow(menuGo.transform, 16f, 0.45f);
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
                ApplySliced(itemGo.GetComponent<Image>(), _ui.RoundedSprite, ControlBackground, 10f);
                var btn = itemGo.GetComponent<Button>();
                ConfigureHoverTint(btn);
                btn.interactable = captured.enabled;
                btn.onClick.AddListener(() =>
                {
                    DismissContextMenu();
                    captured.onClick?.Invoke();
                });

                var lbl = _ui.CreateTmp("Label", itemGo.transform, captured.label, 13.5f,
                    captured.enabled ? MainText : SecondaryText, FontStyles.Normal, TextAlignmentOptions.Center);
                Stretch(lbl.rectTransform, 10f, 2f);
            }
        }

        private void DismissContextMenu()
        {
            _ui.DestroyGenerated(_contextMenuBackdrop);
            _contextMenuBackdrop = null;
        }

        private void ClearHeaderAvatar()
        {
            _ui.DestroyGenerated(_headerAvatarGo);
            if (_headerPresenceDot != null)
                _ui.DestroyGenerated(_headerPresenceDot.gameObject);
            _headerAvatarGo = null;
            _headerPresenceDot = null;
        }
    }
}
