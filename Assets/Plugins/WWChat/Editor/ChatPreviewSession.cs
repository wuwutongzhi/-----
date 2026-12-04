using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static WWChat.Editor.ChatEditorUiHelpers;

namespace WWChat.Editor
{
    internal sealed class ChatPreviewSession
    {
        private readonly Action _flushPendingSave;
        private readonly Action<bool> _onModeChanged;
        private readonly Action<GUIContent> _showNotification;
        private readonly List<string> _previewSignalLog = new();

        private VisualElement _previewContainer;
        private ChatService _previewService;
        private InMemoryChatContext _previewContext;
        private double _lastPreviewTime;
        private bool _previewRefreshPending;

        internal ChatPreviewSession(
            Action flushPendingSave,
            Action<bool> onModeChanged,
            Action<GUIContent> showNotification)
        {
            _flushPendingSave = flushPendingSave;
            _onModeChanged = onModeChanged;
            _showNotification = showNotification;
        }

        internal bool IsActive => _previewService != null;

        internal VisualElement Build()
        {
            _previewContainer = new VisualElement();
            _previewContainer.AddToClassList("chat-grow");
            _previewContainer.style.display = IsActive ? DisplayStyle.Flex : DisplayStyle.None;
            return _previewContainer;
        }

        internal void Start(ChatDatabase database)
        {
            if (!database || IsActive) return;
            _flushPendingSave();

            _previewContext = new InMemoryChatContext();
            _previewContext.SignalEmitted += OnSignalEmitted;
            _previewService = new ChatService(database, _previewContext) { AutoDeliverCheckInterval = 1f };
            _previewService.ChannelsChanged += QueuePreviewRefresh;
            _previewService.ChannelUpdated += OnChannelUpdated;
            _previewService.StampUnlocked += OnStampUnlocked;

            _previewService.CheckAutoDeliverThreads();
            _lastPreviewTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += TickLivePreview;

            if (_previewContainer != null)
                _previewContainer.style.display = DisplayStyle.Flex;
            _onModeChanged(true);
            Draw();
        }

        internal void Stop()
        {
            if (!IsActive) return;

            EditorApplication.update -= TickLivePreview;
            _previewService.ChannelsChanged -= QueuePreviewRefresh;
            _previewService.ChannelUpdated -= OnChannelUpdated;
            _previewService.StampUnlocked -= OnStampUnlocked;
            _previewContext.SignalEmitted -= OnSignalEmitted;

            _previewService = null;
            _previewContext = null;
            _previewRefreshPending = false;
            _previewSignalLog.Clear();

            if (_previewContainer != null)
            {
                _previewContainer.style.display = DisplayStyle.None;
                _previewContainer.Clear();
            }

            _onModeChanged(false);
        }

        private void Reset()
        {
            var database = _previewService.Database;
            Stop();
            Start(database);
        }

        private void OnChannelUpdated(ChatChannelState _) => QueuePreviewRefresh();

        private void OnStampUnlocked(ChatStamp _) => QueuePreviewRefresh();

        private void OnSignalEmitted(string key, string payload, ChatChannel channel) =>
            _previewSignalLog.Add($"[{DateTime.Now:HH:mm:ss}] {channel?.DisplayTitle} ⚡ {key}({payload})");

        private void TickLivePreview()
        {
            if (!IsActive) return;
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - _lastPreviewTime), 0f, 0.25f);
            _lastPreviewTime = now;
            _previewService.Tick(dt);
            if (_previewRefreshPending)
                Draw();
        }

        private void QueuePreviewRefresh() => _previewRefreshPending = true;

        internal void Draw()
        {
            _previewRefreshPending = false;
            if (_previewContainer == null || _previewService == null) return;
            _previewContainer.Clear();

            var bar = new VisualElement();
            bar.AddToClassList("chat-preview-bar");
            bar.Add(new Label($"总未读红点: {_previewService.TotalUnreadCount}  |  模拟推送："));

            foreach (var t in _previewService.Database.Threads)
            {
                if (!t || !t.Channel) continue;
                var captured = t;
                bar.Add(SmallButton($"推送「{captured.Title}」", () => _previewService.TryStartThread(captured, force: true)));
            }
            bar.Add(SmallButton("收起聊天(测红点)", () => _previewService.CloseOpenChannel()));
            bar.Add(SmallButton("重置试播", Reset));
            _previewContainer.Add(bar);

            var split = new VisualElement();
            split.AddToClassList("chat-preview-body");
            _previewContainer.Add(split);

            var left = new ScrollView();
            left.AddToClassList("chat-preview-sidebar");
            foreach (var st in _previewService.GetOrderedChannels())
            {
                var ch = st.Channel;
                var row = new Button(() => _previewService.OpenChannel(ch.Id));
                row.AddToClassList("chat-preview-ch-row");
                row.EnableInClassList("chat-selected", _previewService.OpenChannelId == ch.Id);

                var top = new VisualElement();
                top.AddToClassList("chat-horizontal");
                string prefix = ch.Kind == ChatChannelKind.Group ? "[群] " : "";
                var nameL = new Label(prefix + ch.DisplayTitle);
                nameL.AddToClassList("chat-grow");
                nameL.style.unityFontStyleAndWeight = FontStyle.Bold;
                top.Add(nameL);
                if (!string.IsNullOrEmpty(st.LastTimestampText))
                    top.Add(new Label(st.LastTimestampText) { style = { fontSize = 10, opacity = 0.7f } });
                row.Add(top);

                var bot = new VisualElement();
                bot.AddToClassList("chat-horizontal");
                string prev = st.LastMessage?.PreviewSummary ?? "暂无消息";
                var prevL = new Label(prev);
                prevL.AddToClassList("chat-grow");
                prevL.style.fontSize = 11;
                prevL.style.opacity = 0.8f;
                prevL.style.overflow = Overflow.Hidden;
                prevL.style.textOverflow = TextOverflow.Ellipsis;
                bot.Add(prevL);
                if (st.UnreadCount > 0)
                    bot.Add(MiniPill(st.UnreadCount.ToString(), "chat-pill-red"));
                row.Add(bot);
                left.Add(row);
            }
            split.Add(left);

            var right = new VisualElement();
            right.AddToClassList("chat-preview-room");
            split.Add(right);

            var open = _previewService.OpenChannelState;
            if (open == null)
            {
                right.Add(Hint("点击左侧任意联系人或群聊进入聊天；右键别人发的表情包可测试「添加到表情」！"));
                return;
            }

            var roomHeader = new VisualElement();
            roomHeader.AddToClassList("chat-header");
            roomHeader.Add(new Label(open.Channel.DisplayTitle + (open.Channel.Kind == ChatChannelKind.Group ? $" ({open.Channel.Members.Count}人)" : ""))
            { style = { unityFontStyleAndWeight = FontStyle.Bold } });
            if (open.Channel.Kind == ChatChannelKind.Direct && open.TypingContact != null)
                roomHeader.Add(new Label("对方正在输入…") { style = { opacity = 0.8f } });
            right.Add(roomHeader);

            var feed = new ScrollView();
            feed.AddToClassList("chat-grow");
            feed.AddToClassList("chat-stream-bg");
            foreach (var msg in open.Messages)
            {
                if (msg.IsRecalled || msg.Kind == ChatMessageKind.SystemNotice)
                {
                    var sys = new Label(msg.IsRecalled ? msg.RecallNotice : msg.Text);
                    sys.AddToClassList("chat-preview-sys");
                    feed.Add(sys);
                    continue;
                }

                var mRow = new VisualElement();
                mRow.AddToClassList(msg.IsFromPlayer ? "chat-bubble-row-right" : "chat-bubble-row-left");
                var b = new VisualElement();
                b.AddToClassList("chat-editor-bubble");
                b.AddToClassList(msg.IsFromPlayer ? "chat-editor-bubble-self" : "chat-editor-bubble-other");

                if (!msg.IsFromPlayer && open.Channel.Kind == ChatChannelKind.Group && msg.Sender)
                    b.Add(new Label(msg.Sender.DisplayName) { style = { fontSize = 10, color = msg.Sender.AccentColor, unityFontStyleAndWeight = FontStyle.Bold } });

                if (msg.Kind == ChatMessageKind.Stamp)
                {
                    if (msg.Stamp && msg.Stamp.Sprite)
                        b.Add(new Image { sprite = msg.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit, style = { width = 64, height = 64 } });
                    else
                        b.Add(new Label($"[表情: {msg.Stamp?.Label ?? "?"}]"));

                    // Right-click another contact's sticker to save it to player's collection!
                    var service = _previewService;
                    if (service.CanSaveStamp(msg))
                    {
                        var capturedStamp = msg.Stamp;
                        b.tooltip = "右键点击：添加到表情";
                        b.RegisterCallback<PointerDownEvent>(evt =>
                        {
                            if (evt.button != 1 || !ReferenceEquals(_previewService, service)) return;
                            evt.StopPropagation();
                            var menu = new GenericMenu();
                            if (service.IsStampUnlocked(capturedStamp))
                                menu.AddDisabledItem(new GUIContent($"「{capturedStamp.Label}」已在表情库中"));
                            else
                                menu.AddItem(new GUIContent($"添加到表情：{capturedStamp.Label}"), false, () =>
                                {
                                    if (ReferenceEquals(_previewService, service) && service.TrySaveStamp(capturedStamp))
                                        _showNotification(new GUIContent($"已添加到表情：{capturedStamp.Label}"));
                                });
                            menu.ShowAsContext();
                        });
                    }
                }
                else if (msg.Kind == ChatMessageKind.Image && msg.Image)
                {
                    b.Add(new Image { sprite = msg.Image, scaleMode = ScaleMode.ScaleToFit, style = { maxWidth = 180, maxHeight = 120 } });
                }
                else
                {
                    b.Add(new Label(msg.Text) { style = { whiteSpace = WhiteSpace.Normal } });
                }

                string meta = (msg.IsFromPlayer && msg.IsRead ? "已读 · " : "") + msg.TimestampText;
                b.Add(new Label(meta) { style = { fontSize = 9, opacity = 0.65f, alignSelf = Align.FlexEnd } });
                mRow.Add(b);
                feed.Add(mRow);
            }
            right.Add(feed);
            feed.schedule.Execute(() => feed.scrollOffset = new Vector2(0, float.MaxValue));

            if (open.WaitMode == ChatWaitMode.WaitingForChoice)
            {
                var cBar = new VisualElement();
                cBar.AddToClassList("chat-preview-choices");
                foreach (var opt in open.ActiveChoices)
                {
                    string optId = opt.Id;
                    cBar.Add(new Button(() => _previewService.SubmitChoice(open.Channel.Id, optId)) { text = opt.ButtonLabel });
                }
                right.Add(cBar);
            }

            bool canStamp = open.WaitMode == ChatWaitMode.WaitingForStamp ||
                            (!open.HasActiveThread && !open.IsBusySending && open.Channel.AllowFreeStamp);
            if (canStamp)
            {
                var sBar = new VisualElement();
                sBar.AddToClassList("chat-stamp-grid");
                sBar.style.marginTop = 4;
                var stamps = open.RestrictsReplyStamps
                    ? open.AllowedStamps
                    : _previewService.GetUnlockedStamps();
                foreach (var st in stamps)
                {
                    var captured = st;
                    var sBtn = new Button(() => _previewService.SubmitStamp(open.Channel.Id, captured))
                    {
                        text = captured.Label
                    };
                    sBtn.AddToClassList("chat-small-btn");
                    sBar.Add(sBtn);
                }
                right.Add(sBar);
            }

            right.Add(new Label("提示：右键点击聊天里别人发的表情，可「添加到表情」。") { style = { fontSize = 10, opacity = 0.65f, marginTop = 2 } });

            if (_previewSignalLog.Count > 0)
                right.Add(new Label("最近信号: " + _previewSignalLog[_previewSignalLog.Count - 1]) { style = { fontSize = 11, opacity = 0.75f, marginTop = 4 } });
        }
    }
}
