using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using static WWChat.Editor.ChatEditorUiHelpers;
using DetailTarget = WWChat.Editor.ChatEditorWindow.DetailTarget;
using Object = UnityEngine.Object;

namespace WWChat.Editor
{
    internal sealed class ChatThreadCanvas
    {
        private static readonly List<ChatBlockEndingKind> EndingKinds = new()
        {
            ChatBlockEndingKind.EndThread,
            ChatBlockEndingKind.WaitForChoice,
            ChatBlockEndingKind.WaitForStamp,
            ChatBlockEndingKind.JumpToBlock,
            ChatBlockEndingKind.JumpToThread
        };

        private readonly IChatEditorSelection _selection;
        private readonly ChatAssetEditSession _edits;
        private readonly Action _refreshWorkspace;
        private readonly Action _refreshInspector;
        private readonly Action _showInspector;
        private readonly Dictionary<string, VisualElement> _bubbleCards = new();
        private readonly Dictionary<string, VisualElement> _bubbleChipBars = new();
        private readonly Dictionary<string, TextField> _bubbleTextFields = new();
        private readonly Dictionary<string, Button> _blockTabButtons = new();

        private VisualElement _canvasHeader;
        private ScrollView _canvasStream;
        private VisualElement _canvasComposer;
        private Button _canvasTitleBtn;
        private TextField _composerInput;

        private ChatContact _composerSender;
        private bool _composerStampDrawerOpen;
        private string _pendingFocusMessageId;
        private bool _pendingScrollToBottom;
        private bool _pendingFocusComposer;

        internal ChatThreadCanvas(
            IChatEditorSelection selection,
            ChatAssetEditSession edits,
            Action refreshWorkspace,
            Action refreshInspector,
            Action showInspector)
        {
            _selection = selection;
            _edits = edits;
            _refreshWorkspace = refreshWorkspace;
            _refreshInspector = refreshInspector;
            _showInspector = showInspector;
        }

        internal void Draw() => DrawCanvas(preserveScroll: !_pendingScrollToBottom);

        internal void ResetComposerSender() => _composerSender = DefaultOtherSender();

        internal void SanitizeComposerSender()
        {
            if (!_selection.Database)
            {
                _composerSender = null;
                return;
            }

            if (_composerSender && !_selection.Database.Contacts.Contains(_composerSender))
                _composerSender = null;
            if (!_composerSender)
                ResetComposerSender();
        }

        internal void UpdateThreadTitle(string title)
        {
            if (_canvasTitleBtn != null)
                _canvasTitleBtn.text = ThreadTitle(title);
        }

        internal void UpdateReactionTitle(string title)
        {
            if (_canvasTitleBtn != null)
                _canvasTitleBtn.text = ReactionTitle(title);
        }

        private static string ThreadTitle(string title) => $"💬 {title}  (点击编辑剧情属性)";

        private static string ReactionTitle(string title) => $"😊 表情回复：{title}  (点击编辑规则属性)";

        internal VisualElement Build()
        {
            var pane = Panel(340);
            _canvasHeader = new VisualElement();
            _canvasHeader.AddToClassList("chat-canvas-header");
            pane.Add(_canvasHeader);

            _canvasStream = new ScrollView();
            _canvasStream.AddToClassList("chat-grow");
            _canvasStream.AddToClassList("chat-stream-bg");
            pane.Add(_canvasStream);

            _canvasComposer = new VisualElement();
            _canvasComposer.AddToClassList("chat-composer");
            pane.Add(_canvasComposer);
            return pane;
        }

        private ChatContact DefaultOtherSender()
        {
            if (_selection.Channel && _selection.Channel.PrimaryContact)
                return _selection.Channel.PrimaryContact;
            if (_selection.Channel && _selection.Channel.Kind == ChatChannelKind.Group)
            {
                var firstOther = _selection.Channel.Members.FirstOrDefault(m => m && !m.IsPlayer);
                if (firstOther) return firstOther;
            }
            return _selection.Database ? _selection.Database.Contacts.FirstOrDefault(c => c && !c.IsPlayer) : null;
        }

        private void DrawCanvas(bool preserveScroll)
        {
            Vector2 savedScroll = preserveScroll ? _canvasStream.scrollOffset : Vector2.zero;

            _canvasHeader.Clear();
            _canvasStream.Clear();
            _canvasComposer.Clear();
            _bubbleCards.Clear();
            _bubbleChipBars.Clear();
            _bubbleTextFields.Clear();
            _blockTabButtons.Clear();
            _canvasTitleBtn = null;
            _composerInput = null;

            if (!_selection.Database)
            {
                _canvasComposer.style.display = DisplayStyle.None;
                _canvasStream.Add(Hint("在顶部选择或新建一个聊天库以开始编排聊天流。"));
                return;
            }

            if (_selection.Reaction != null)
            {
                _canvasComposer.style.display = DisplayStyle.Flex;
                DrawReactionCanvas(_selection.Reaction);
                DrawComposer();
            }
            else if (_selection.Thread != null)
            {
                _canvasComposer.style.display = DisplayStyle.Flex;
                DrawThreadCanvas(_selection.Thread);
                DrawComposer();
            }
            else
            {
                _canvasComposer.style.display = DisplayStyle.None;
                _canvasStream.Add(Hint("在左侧「对话目录」选择一个剧情或表情回复，或点击频道旁的「+剧」「+表」开始编写。"));
                return;
            }

            // Restore scroll / handle deferred scroll-to-bottom or focus cleanly after layout
            bool scrollBottom = _pendingScrollToBottom;
            string focusMsgId = _pendingFocusMessageId;
            bool focusComposer = _pendingFocusComposer;
            _pendingScrollToBottom = false;
            _pendingFocusMessageId = null;
            _pendingFocusComposer = false;

            _canvasStream.schedule.Execute(() =>
            {
                if (scrollBottom)
                    _canvasStream.scrollOffset = new Vector2(0f, float.MaxValue);
                else if (preserveScroll)
                    _canvasStream.scrollOffset = savedScroll;

                if (!string.IsNullOrEmpty(focusMsgId) && _bubbleTextFields.TryGetValue(focusMsgId, out var tf))
                    tf.Focus();
                else if (focusComposer && _composerInput != null)
                    _composerInput.Focus();
            });
        }

        private void DrawThreadCanvas(ChatThread thread)
        {
            var block = thread.FindBlock(_selection.BlockId);
            if (block == null && thread.Blocks.Count > 0)
            {
                block = thread.Blocks[0];
                _selection.BlockId = block.Id;
            }

            // Top title row
            var topLine = new VisualElement();
            topLine.AddToClassList("chat-horizontal");
            _canvasTitleBtn = new Button(() =>
            {
                _selection.Target = DetailTarget.Thread;
                _refreshInspector();
            }) { text = ThreadTitle(thread.Title) };
            _canvasTitleBtn.AddToClassList("chat-canvas-title-btn");
            _canvasTitleBtn.AddToClassList("chat-grow");
            topLine.Add(_canvasTitleBtn);
            _canvasHeader.Add(topLine);

            // Branch Breadcrumb when inside a sub-block!
            if (block != null && FindBlockIndex(thread, block.Id) > 0)
            {
                var (parentBlk, viaLabel) = FindIncomingParentBlock(thread, block.Id);
                if (parentBlk != null)
                {
                    var crumb = new VisualElement();
                    crumb.AddToClassList("chat-breadcrumb-bar");
                    crumb.Add(SmallButton($"← 返回「{parentBlk.Title}」", () =>
                    {
                        _selection.BlockId = parentBlk.Id;
                        _selection.MessageId = null;
                        _selection.Target = DetailTarget.Thread;
                        DrawCanvas(preserveScroll: false);
                        _refreshInspector();
                    }));
                    crumb.Add(new Label($"来源：{viaLabel}") { style = { fontSize = 11, opacity = 0.85f, marginLeft = 4 } });
                    _canvasHeader.Add(crumb);
                }
            }

            // Block tabs
            var blockTabs = new VisualElement();
            blockTabs.AddToClassList("chat-block-tabs");
            foreach (var b in thread.Blocks)
            {
                if (b == null) continue;
                var bId = b.Id;
                var tab = new Button(() =>
                {
                    _selection.BlockId = bId;
                    _selection.MessageId = null;
                    _selection.Target = DetailTarget.Thread;
                    DrawCanvas(preserveScroll: false);
                    _refreshInspector();
                }) { text = $"{b.Title} ({b.Messages.Count})" };
                tab.AddToClassList("chat-block-tab");
                tab.EnableInClassList("chat-block-tab-active", bId == _selection.BlockId);
                _blockTabButtons[bId] = tab;
                blockTabs.Add(tab);
            }
            blockTabs.Add(SmallButton("+ 新建块", () =>
            {
                string newId = ChatAssetActions.AddBlock(thread, $"分支 {thread.Blocks.Count}");
                _selection.BlockId = newId;
                _refreshWorkspace();
            }));
            _canvasHeader.Add(blockTabs);

            if (block == null) return;

            // Block Title (edits in-place WITHOUT rebuilding canvas or dropping focus!)
            var blkBar = new VisualElement();
            blkBar.AddToClassList("chat-horizontal");
            blkBar.style.marginBottom = 6;
            int blockIndex = FindBlockIndex(thread, block.Id);
            string currentBlockId = block.Id;
            int currentMsgCount = block.Messages.Count;
            var blkTitleField = new TextField("当前块名称") { style = { flexGrow = 1 } };
            blkTitleField.SetValueWithoutNotify(block.Title);
            blkTitleField.RegisterValueChangedCallback(evt =>
            {
                _edits.Edit(thread, $"_blocks.Array.data[{blockIndex}]._title", p => p.stringValue = evt.newValue);
                if (_blockTabButtons.TryGetValue(currentBlockId, out var tabBtn))
                    tabBtn.text = $"{(string.IsNullOrWhiteSpace(evt.newValue) ? currentBlockId : evt.newValue)} ({currentMsgCount})";
            });
            blkBar.Add(blkTitleField);
            if (blockIndex > 0)
            {
                var rmBlkBtn = SmallButton("删除此块", () =>
                {
                    ChatAssetActions.RemoveBlock(thread, currentBlockId);
                    _selection.BlockId = thread.Blocks[0].Id;
                    _refreshWorkspace();
                });
                rmBlkBtn.AddToClassList("chat-danger-btn");
                blkBar.Add(rmBlkBtn);
            }
            _canvasStream.Add(blkBar);

            // WYSIWYG Chat Bubble Stream
            if (block.Messages.Count == 0)
                _canvasStream.Add(Hint("当前块还没有消息。直接在最底部输入栏打字按 Enter，或点「表情 / 图片 / 系统」快速添加！"));

            for (int i = 0; i < block.Messages.Count; i++)
            {
                int idx = i;
                var msg = block.Messages[idx];
                if (msg == null) continue;
                string capturedMsgId = msg.Id;

                DrawEditableBubble(
                    thread,
                    $"_blocks.Array.data[{blockIndex}]._messages.Array.data[{idx}]",
                    msg,
                    idx,
                    block.Messages.Count,
                    onMoveUp: () =>
                    {
                        ChatAssetActions.MoveBlockMessage(thread, currentBlockId, capturedMsgId, idx - 1);
                        _refreshWorkspace();
                    },
                    onMoveDown: () =>
                    {
                        ChatAssetActions.MoveBlockMessage(thread, currentBlockId, capturedMsgId, idx + 1);
                        _refreshWorkspace();
                    },
                    onDuplicate: () =>
                    {
                        string newId = ChatAssetActions.DuplicateBlockMessage(thread, currentBlockId, capturedMsgId);
                        if (!string.IsNullOrEmpty(newId))
                        {
                            _selection.MessageId = newId;
                            _selection.Target = DetailTarget.Message;
                            _pendingFocusMessageId = newId;
                        }
                        _refreshWorkspace();
                    },
                    onInsertAfter: () => AddThreadMsg(thread, block, ChatMessageKind.Text, idx + 1, focusNew: true),
                    onDelete: () =>
                    {
                        ChatAssetActions.RemoveBlockMessage(thread, currentBlockId, capturedMsgId);
                        if (_selection.MessageId == capturedMsgId)
                        {
                            _selection.MessageId = null;
                            _selection.Target = DetailTarget.Thread;
                        }
                        _refreshWorkspace();
                    });
            }

            // Inline Ending / WaitForReply Branch Card
            DrawBlockEndingCard(thread, block, blockIndex);
        }

        private (ChatBlock parent, string viaLabel) FindIncomingParentBlock(ChatThread thread, string targetBlockId)
        {
            foreach (var b in thread.Blocks)
            {
                if (b == null || b.Id == targetBlockId) continue;
                if (b.EndingKind == ChatBlockEndingKind.JumpToBlock && b.NextBlockId == targetBlockId)
                    return (b, "汇合跳转");
                if (b.EndingKind == ChatBlockEndingKind.WaitForChoice)
                {
                    foreach (var c in b.Choices)
                        if (c != null && c.TargetBlockId == targetBlockId)
                            return (b, $"选项「{c.ButtonLabel}」");
                }
                if (b.EndingKind == ChatBlockEndingKind.WaitForStamp)
                {
                    foreach (var r in b.StampRoutes)
                        if (r != null && r.TargetBlockId == targetBlockId)
                        {
                            string desc = r.MatchMode == ChatStampMatchMode.SpecificStamp && r.Stamp
                                ? $"表情「{r.Stamp.Label}」"
                                : "兜底表情";
                            return (b, desc);
                        }
                }
                if (b.TimeoutSeconds > 0f && b.TimeoutBlockId == targetBlockId)
                    return (b, "超时未回");
            }
            return (thread.Blocks.Count > 0 ? thread.Blocks[0] : null, "主线");
        }

        private void DrawReactionCanvas(ChatReaction reaction)
        {
            var topLine = new VisualElement();
            topLine.AddToClassList("chat-horizontal");
            _canvasTitleBtn = new Button(() =>
            {
                _selection.Target = DetailTarget.Reaction;
                _refreshInspector();
            }) { text = ReactionTitle(reaction.Title) };
            _canvasTitleBtn.AddToClassList("chat-canvas-title-btn");
            _canvasTitleBtn.AddToClassList("chat-grow");
            topLine.Add(_canvasTitleBtn);
            _canvasHeader.Add(topLine);

            // Direct Manual Stamp Trigger Bar right in header!
            var triggerBar = new VisualElement();
            triggerBar.AddToClassList("chat-reaction-trigger-bar");
            triggerBar.Add(new Label("当玩家发送：") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginRight = 4 } });

            bool isFallback = reaction.MatchMode == ChatStampMatchMode.AnyFallback;
            var currentMode = isFallback ? ChatStampMatchMode.AnyFallback : ChatStampMatchMode.SpecificStamp;
            var modePicker = new PopupField<ChatStampMatchMode>(null, SimpleStampModes, currentMode, SimpleStampModeLabel, SimpleStampModeLabel);
            modePicker.style.width = 112;
            modePicker.RegisterValueChangedCallback(evt =>
            {
                _edits.Edit(reaction, "_matchMode", p => p.intValue = (int)evt.newValue);
                if (evt.newValue == ChatStampMatchMode.SpecificStamp && !reaction.Stamp)
                {
                    var first = _selection.Database.Stamps.FirstOrDefault(s => s);
                    if (first) _edits.Edit(reaction, "_stamp", p => p.objectReferenceValue = first);
                }
                _refreshWorkspace();
            });
            triggerBar.Add(modePicker);

            if (!isFallback)
            {
                if (reaction.Stamp && reaction.Stamp.Sprite)
                {
                    var thumb = new Image { sprite = reaction.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    thumb.AddToClassList("chat-stamp-thumb-sm");
                    thumb.style.marginLeft = 6;
                    triggerBar.Add(thumb);
                }

                var picker = StampPicker(_selection.Database, null, reaction.Stamp, s =>
                {
                    _edits.Edit(reaction, "_matchMode", p => p.intValue = (int)ChatStampMatchMode.SpecificStamp);
                    _edits.Edit(reaction, "_stamp", p => p.objectReferenceValue = s);
                    _refreshWorkspace();
                });
                picker.AddToClassList("chat-grow");
                picker.style.marginLeft = 4;
                triggerBar.Add(picker);
            }
            else
            {
                triggerBar.Add(new Label("（没有专属回复的表情都会走这条）") { style = { fontSize = 11, opacity = 0.78f, marginLeft = 6 } });
            }

            if (reaction.MatchMode == ChatStampMatchMode.CategoryTag)
            {
                var warn = MiniPill($"旧版分类「{reaction.CategoryTag}」，选具体表情即可替换", "chat-pill-warn");
                triggerBar.Add(warn);
            }
            _canvasHeader.Add(triggerBar);

            if (reaction.Replies.Count == 0)
                _canvasStream.Add(Hint("在底部输入栏直接写对方收到此表情后的回复气泡（支持连发文字、回表情或发图片）。"));

            for (int i = 0; i < reaction.Replies.Count; i++)
            {
                int idx = i;
                var msg = reaction.Replies[idx];
                if (msg == null) continue;
                string capturedMsgId = msg.Id;

                DrawEditableBubble(
                    reaction,
                    $"_replies.Array.data[{idx}]",
                    msg,
                    idx,
                    reaction.Replies.Count,
                    onMoveUp: () =>
                    {
                        ChatAssetActions.MoveReactionReply(reaction, capturedMsgId, idx - 1);
                        _refreshWorkspace();
                    },
                    onMoveDown: () =>
                    {
                        ChatAssetActions.MoveReactionReply(reaction, capturedMsgId, idx + 1);
                        _refreshWorkspace();
                    },
                    onDuplicate: () =>
                    {
                        string newId = ChatAssetActions.DuplicateReactionReply(reaction, capturedMsgId);
                        if (!string.IsNullOrEmpty(newId))
                        {
                            _selection.MessageId = newId;
                            _selection.Target = DetailTarget.Message;
                            _pendingFocusMessageId = newId;
                        }
                        _refreshWorkspace();
                    },
                    onInsertAfter: () => AddReactionMsg(reaction, ChatMessageKind.Text, idx + 1, focusNew: true),
                    onDelete: () =>
                    {
                        ChatAssetActions.RemoveReactionReply(reaction, capturedMsgId);
                        if (_selection.MessageId == capturedMsgId)
                        {
                            _selection.MessageId = null;
                            _selection.Target = DetailTarget.Reaction;
                        }
                        _refreshWorkspace();
                    });
            }
        }

        private void DrawEditableBubble(
            Object asset,
            string propertyPath,
            ChatMessageNode msg,
            int index,
            int total,
            Action onMoveUp,
            Action onMoveDown,
            Action onDuplicate,
            Action onInsertAfter,
            Action onDelete)
        {
            if (msg == null) return;
            string msgId = msg.Id;
            bool isSys = msg.Kind == ChatMessageKind.SystemNotice;
            bool isPlayer = !isSys && msg.Sender != null && msg.Sender.IsPlayer;
            bool isDirect = _selection.Channel == null || _selection.Channel.Kind == ChatChannelKind.Direct;

            var outer = new VisualElement { userData = msgId };
            outer.AddToClassList(isSys ? "chat-bubble-row-center" : (isPlayer ? "chat-bubble-row-right" : "chat-bubble-row-left"));
            // CRITICAL: SelectMessage only toggles CSS + updates right pane, NEVER destroys DOM!
            outer.RegisterCallback<PointerDownEvent>(_ => SelectMessage(msgId), TrickleDown.TrickleDown);
            outer.RegisterCallback<FocusInEvent>(_ => SelectMessage(msgId));

            var card = new VisualElement();
            card.AddToClassList("chat-editor-bubble");
            card.AddToClassList(isSys ? "chat-editor-bubble-sys" : (isPlayer ? "chat-editor-bubble-self" : "chat-editor-bubble-other"));
            card.EnableInClassList("chat-editor-bubble-selected", _selection.Target == DetailTarget.Message && _selection.MessageId == msgId);
            _bubbleCards[msgId] = card;

            // Top mini controls bar
            var bar = new VisualElement();
            bar.AddToClassList("chat-horizontal");
            if (!isSys)
            {
                var sender = msg.Sender;
                var avatarSprite = sender ? sender.DefaultAvatar : null;
                var avBox = new VisualElement();
                avBox.AddToClassList("chat-mini-avatar");
                if (avatarSprite)
                {
                    var img = new Image { sprite = avatarSprite, scaleMode = ScaleMode.ScaleAndCrop };
                    img.style.width = Length.Percent(100);
                    img.style.height = Length.Percent(100);
                    avBox.Add(img);
                }
                else
                {
                    avBox.style.backgroundColor = sender ? sender.AccentColor : Color.gray;
                }
                bar.Add(avBox);

                if (isDirect)
                {
                    // 1-click sender flip in Direct chat (Other <-> Me)!
                    var other = DefaultOtherSender();
                    var me = _selection.Database.PlayerContact;
                    string label = sender ? (sender.IsPlayer ? "我 ↔" : $"{sender.DisplayName} ↔") : "默认对方 ↔";
                    var flipBtn = new Button(() =>
                    {
                        var next = isPlayer ? other : me;
                        if (next == null) return;
                        _edits.Edit(asset, $"{propertyPath}._sender", p => p.objectReferenceValue = next);
                        _refreshWorkspace();
                    })
                    {
                        text = label,
                        tooltip = "点击一键切换发送者（对方 ↔ 我）"
                    };
                    flipBtn.AddToClassList("chat-sender-flip-btn");
                    bar.Add(flipBtn);
                }
                else
                {
                    var senderPicker = ContactPicker(_selection.Database, null, "选择群成员", msg.Sender, c =>
                    {
                        _edits.Edit(asset, $"{propertyPath}._sender", p => p.objectReferenceValue = c);
                        _refreshWorkspace();
                    });
                    senderPicker.style.minWidth = 96;
                    bar.Add(senderPicker);
                }
            }
            else
            {
                bar.Add(MiniPill("系统提示", "chat-pill-muted"));
            }

            // Compact timing / feel chips (updated in-place when edited in right pane!)
            var chips = new VisualElement();
            chips.AddToClassList("chat-horizontal");
            chips.AddToClassList("chat-grow");
            PopulateBubbleChips(chips, msg, isSys, isPlayer, isDirect);
            _bubbleChipBars[msgId] = chips;
            bar.Add(chips);

            var up = MiniIconBtn("↑", "上移 (Alt+↑)", onMoveUp); up.SetEnabled(index > 0);
            var dn = MiniIconBtn("↓", "下移 (Alt+↓)", onMoveDown); dn.SetEnabled(index < total - 1);
            bar.Add(up);
            bar.Add(dn);
            bar.Add(MiniIconBtn("复", "复制此气泡 (Ctrl+D)", onDuplicate));
            bar.Add(MiniIconBtn("+", "在其后追加一条 (Ctrl+Enter)", onInsertAfter));
            var delBtn = MiniIconBtn("删", "删除此气泡", onDelete);
            delBtn.AddToClassList("chat-danger-btn");
            bar.Add(delBtn);
            card.Add(bar);

            // Body according to Kind
            if (msg.Kind == ChatMessageKind.Stamp)
            {
                var stampRow = new VisualElement();
                stampRow.AddToClassList("chat-horizontal");
                stampRow.style.marginTop = 4;
                if (msg.Stamp && msg.Stamp.Sprite)
                {
                    var img = new Image { sprite = msg.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("chat-stamp-thumb");
                    img.style.marginRight = 6;
                    stampRow.Add(img);
                }
                var picker = StampPicker(_selection.Database, "表情", msg.Stamp, s =>
                {
                    _edits.Edit(asset, $"{propertyPath}._stamp", p => p.objectReferenceValue = s);
                    _refreshWorkspace();
                });
                picker.AddToClassList("chat-grow");
                stampRow.Add(picker);
                card.Add(stampRow);
            }
            else if (msg.Kind == ChatMessageKind.Attachment)
            {
                var title = string.IsNullOrWhiteSpace(msg.Attachment?.Title) ? "(未命名附件)" : msg.Attachment.Title;
                var key = string.IsNullOrWhiteSpace(msg.Attachment?.Key) ? "未填 Key" : msg.Attachment.Key;
                var summary = new Label($"📎 {title}  [{key}]");
                summary.style.unityFontStyleAndWeight = FontStyle.Bold;
                summary.style.marginTop = 2;
                card.Add(summary);
                if (!string.IsNullOrWhiteSpace(msg.Attachment?.Subtitle))
                {
                    var sub = new Label(msg.Attachment.Subtitle);
                    sub.style.fontSize = 11;
                    sub.style.opacity = 0.75f;
                    card.Add(sub);
                }
            }
            else if (msg.Kind == ChatMessageKind.Image)
            {
                var imgField = new ObjectField("图片") { objectType = typeof(Sprite), allowSceneObjects = false };
                imgField.SetValueWithoutNotify(msg.Image);
                imgField.RegisterValueChangedCallback(evt =>
                {
                    _edits.Edit(asset, $"{propertyPath}._image", p => p.objectReferenceValue = evt.newValue);
                    _refreshWorkspace();
                });
                card.Add(imgField);
                if (msg.Image)
                {
                    var preview = new Image { sprite = msg.Image, scaleMode = ScaleMode.ScaleToFit };
                    preview.style.maxHeight = 96;
                    preview.style.marginTop = 4;
                    card.Add(preview);
                }
            }
            else
            {
                var tf = new TextField { multiline = true };
                tf.AddToClassList("chat-bubble-input");
                tf.SetValueWithoutNotify(msg.Text ?? string.Empty);
                tf.RegisterValueChangedCallback(evt =>
                    _edits.Edit(asset, $"{propertyPath}._text", p => p.stringValue = evt.newValue));
                tf.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if ((evt.ctrlKey || evt.commandKey) && (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
                    {
                        evt.StopPropagation();
                        onInsertAfter();
                    }
                    else if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.D)
                    {
                        evt.StopPropagation();
                        onDuplicate();
                    }
                    else if (evt.altKey && evt.keyCode == KeyCode.UpArrow && index > 0)
                    {
                        evt.StopPropagation();
                        onMoveUp();
                    }
                    else if (evt.altKey && evt.keyCode == KeyCode.DownArrow && index < total - 1)
                    {
                        evt.StopPropagation();
                        onMoveDown();
                    }
                }, TrickleDown.TrickleDown);
                _bubbleTextFields[msgId] = tf;
                card.Add(tf);
            }

            outer.Add(card);
            _canvasStream.Add(outer);
        }

        private void PopulateBubbleChips(VisualElement chips, ChatMessageNode msg, bool isSys, bool isPlayer, bool isDirect)
        {
            chips.Clear();
            chips.Add(MiniPill($"⏱{msg.DelaySeconds:0.#}s", "chat-pill-muted"));
            if (!isSys && !isPlayer && isDirect && msg.ShowTypingIndicator)
                chips.Add(MiniPill("输入中", "chat-pill-auto"));
            if (msg.RecallAfterSeconds > 0f)
                chips.Add(MiniPill($"↩{msg.RecallAfterSeconds:0.#}s撤回", "chat-pill-warn"));
            if (msg.Effects != null && msg.Effects.Count > 0)
                chips.Add(MiniPill($"✦×{msg.Effects.Count}", "chat-pill-branch"));
        }

        internal void RefreshBubbleChipsInPlace(ChatMessageNode msg)
        {
            if (msg == null || !_bubbleChipBars.TryGetValue(msg.Id, out var chips))
                return;
            bool isSys = msg.Kind == ChatMessageKind.SystemNotice;
            bool isPlayer = !isSys && msg.Sender != null && msg.Sender.IsPlayer;
            bool isDirect = _selection.Channel == null || _selection.Channel.Kind == ChatChannelKind.Direct;
            PopulateBubbleChips(chips, msg, isSys, isPlayer, isDirect);
        }

        internal void DrawComposer()
        {
            _canvasComposer.Clear();

            // 1. Sender pills + Quick insert buttons
            var topRow = new VisualElement();
            topRow.AddToClassList("chat-composer-sender-bar");

            var senders = GetComposerSenders();
            if (_composerSender == null || !senders.Contains(_composerSender))
                _composerSender = senders.Count > 0 ? senders[0] : DefaultOtherSender();

            foreach (var c in senders)
            {
                if (!c) continue;
                var captured = c;
                var pill = new Button(() =>
                {
                    _composerSender = captured;
                    DrawComposer();
                    _composerInput?.Focus();
                }) { text = captured.IsPlayer ? "我" : captured.DisplayName };
                pill.AddToClassList("chat-sender-pill");
                pill.EnableInClassList("chat-sender-pill-active", _composerSender == captured);
                topRow.Add(pill);
            }

            var spacer = new VisualElement();
            spacer.AddToClassList("chat-grow");
            topRow.Add(spacer);

            var stampToggle = SmallButton(_composerStampDrawerOpen ? "😊 收起表情" : "😊 表情", () =>
            {
                _composerStampDrawerOpen = !_composerStampDrawerOpen;
                DrawComposer();
            });
            topRow.Add(stampToggle);

            topRow.Add(SmallButton("🖼 图片", () => AppendQuickMessage(ChatMessageKind.Image)));
            topRow.Add(SmallButton("📎 附件", () => AppendQuickMessage(ChatMessageKind.Attachment)));
            if (_selection.Thread != null && _selection.Reaction == null)
                topRow.Add(SmallButton("⚙ 系统", () => AppendQuickMessage(ChatMessageKind.SystemNotice)));

            _canvasComposer.Add(topRow);

            // 2. Collapsible visual sticker picker drawer (1 click sends sticker bubble!)
            if (_composerStampDrawerOpen)
            {
                var drawer = new ScrollView();
                drawer.AddToClassList("chat-composer-stamp-drawer");
                var grid = new VisualElement();
                grid.AddToClassList("chat-stamp-grid");
                if (_selection.Database.Stamps.Count == 0)
                {
                    grid.Add(Hint("表情库为空，请在左栏「表情库」新建。"));
                }
                else
                {
                    foreach (var st in _selection.Database.Stamps)
                    {
                        if (!st) continue;
                        var captured = st;
                        var btn = new Button(() =>
                        {
                            AppendQuickMessage(ChatMessageKind.Stamp, initialStamp: captured);
                            _composerStampDrawerOpen = false;
                        }) { tooltip = $"作为「{_composerSender?.DisplayName ?? "对方"}」发送表情：{captured.Label}" };
                        btn.AddToClassList("chat-composer-stamp-btn");
                        if (captured.Sprite)
                        {
                            var img = new Image { sprite = captured.Sprite, scaleMode = ScaleMode.ScaleToFit };
                            img.style.width = 30;
                            img.style.height = 30;
                            btn.Add(img);
                        }
                        var lbl = new Label(captured.Label);
                        lbl.style.fontSize = 10;
                        lbl.style.overflow = Overflow.Hidden;
                        lbl.style.textOverflow = TextOverflow.Ellipsis;
                        btn.Add(lbl);
                        grid.Add(btn);
                    }
                }
                drawer.Add(grid);
                _canvasComposer.Add(drawer);
            }

            // 3. Input box + Send button (Enter sends immediately, Shift+Enter newline!)
            var inputRow = new VisualElement();
            inputRow.AddToClassList("chat-horizontal");

            _composerInput = new TextField { multiline = true };
            _composerInput.AddToClassList("chat-composer-input");
            _composerInput.tooltip = "输入台词，按 Enter 直接发成一条气泡（Shift+Enter 换行）";
            _composerInput.RegisterCallback<KeyDownEvent>(evt =>
            {
                if ((evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) && !evt.shiftKey)
                {
                    evt.StopPropagation();
                    evt.StopImmediatePropagation();
                    SubmitComposerText();
                }
            }, TrickleDown.TrickleDown);
            inputRow.Add(_composerInput);

            var sendBtn = new Button(SubmitComposerText) { text = "发送 ↵" };
            sendBtn.AddToClassList("chat-composer-send-btn");
            inputRow.Add(sendBtn);

            _canvasComposer.Add(inputRow);
        }

        private List<ChatContact> GetComposerSenders()
        {
            var list = new List<ChatContact>();
            if (_selection.Channel != null && _selection.Channel.Kind == ChatChannelKind.Group)
            {
                foreach (var m in _selection.Channel.Members)
                    if (m && !list.Contains(m)) list.Add(m);
            }
            else
            {
                var other = DefaultOtherSender();
                if (other) list.Add(other);
                if (_selection.Database.PlayerContact && !list.Contains(_selection.Database.PlayerContact))
                    list.Add(_selection.Database.PlayerContact);
            }

            if (list.Count == 0 && _selection.Database)
                list.AddRange(_selection.Database.Contacts.Where(c => c));

            return list;
        }

        private void SubmitComposerText()
        {
            if (_composerInput == null) return;
            string text = _composerInput.value?.TrimEnd('\r', '\n');
            if (string.IsNullOrWhiteSpace(text)) return;

            _composerInput.SetValueWithoutNotify(string.Empty);
            AppendQuickMessage(ChatMessageKind.Text, initialText: text, keepFocusInComposer: true);
        }

        private void AppendQuickMessage(ChatMessageKind kind, string initialText = null, ChatStamp initialStamp = null, bool keepFocusInComposer = false)
        {
            var sender = kind == ChatMessageKind.SystemNotice ? null : (_composerSender ?? DefaultOtherSender());
            string newId = null;

            if (_selection.Reaction != null)
            {
                newId = ChatAssetActions.InsertReactionReply(_selection.Reaction, _selection.Reaction.Replies.Count, sender, kind, initialText, initialStamp);
            }
            else if (_selection.Thread != null)
            {
                var block = _selection.Thread.FindBlock(_selection.BlockId);
                if (block != null)
                    newId = ChatAssetActions.InsertBlockMessage(_selection.Thread, block.Id, block.Messages.Count, sender, kind, initialText, initialStamp);
            }

            if (string.IsNullOrEmpty(newId)) return;

            _selection.MessageId = newId;
            _selection.Target = DetailTarget.Message;
            _pendingScrollToBottom = true;
            _pendingFocusComposer = keepFocusInComposer;
            _pendingFocusMessageId = !keepFocusInComposer && kind == ChatMessageKind.Text ? newId : null;
            _refreshWorkspace();
        }

        private void DrawBlockEndingCard(ChatThread thread, ChatBlock block, int blockIndex)
        {
            string blkPath = $"_blocks.Array.data[{blockIndex}]";
            var card = new VisualElement();
            card.AddToClassList("chat-ending-card");

            var header = new VisualElement();
            header.AddToClassList("chat-horizontal");
            var title = new Label("块结尾 / 玩家交互节点");
            title.AddToClassList("chat-detail-title");
            title.style.marginTop = 0;
            title.AddToClassList("chat-grow");
            header.Add(title);

            var endingPicker = new PopupField<ChatBlockEndingKind>(null, EndingKinds, block.EndingKind, EndingLabel, EndingLabel);
            endingPicker.style.minWidth = 155;
            endingPicker.RegisterValueChangedCallback(evt =>
            {
                _edits.Edit(thread, $"{blkPath}._endingKind", p => p.intValue = (int)evt.newValue);
                _refreshWorkspace();
            });
            header.Add(endingPicker);
            card.Add(header);

            switch (block.EndingKind)
            {
                case ChatBlockEndingKind.JumpToBlock:
                    card.Add(BlockTargetPicker(thread, "跳转到块 (汇合)", block.NextBlockId, v =>
                        _edits.Edit(thread, $"{blkPath}._nextBlockId", p => p.stringValue = v)));
                    break;

                case ChatBlockEndingKind.JumpToThread:
                    card.Add(ThreadTargetPicker(_selection.Database, "串联下一剧情", block.NextThreadId, v =>
                        _edits.Edit(thread, $"{blkPath}._nextThreadId", p => p.stringValue = v)));
                    break;

                case ChatBlockEndingKind.WaitForChoice:
                    for (int i = 0; i < block.Choices.Count; i++)
                    {
                        int cIdx = i;
                        var opt = block.Choices[cIdx];
                        string cPath = $"{blkPath}._choices.Array.data[{cIdx}]";
                        var row = new VisualElement();
                        row.AddToClassList("chat-branch-row");
                        row.EnableInClassList("chat-selected", _selection.Target == DetailTarget.Choice && _selection.ChoiceIndex == cIdx);

                        row.Add(new Label($"{cIdx + 1}.") { style = { width = 18, unityFontStyleAndWeight = FontStyle.Bold } });

                        // Inline editable option text!
                        var optField = new TextField();
                        optField.AddToClassList("chat-grow");
                        optField.SetValueWithoutNotify(opt.ButtonLabel ?? string.Empty);
                        optField.RegisterValueChangedCallback(evt =>
                            _edits.Edit(thread, $"{cPath}._buttonLabel", p => p.stringValue = evt.newValue));
                        optField.RegisterCallback<FocusInEvent>(_ =>
                        {
                            _selection.ChoiceIndex = cIdx;
                            _selection.Target = DetailTarget.Choice;
                            _refreshInspector();
                        });
                        row.Add(optField);

                        var targetBlk = thread.FindBlock(opt.TargetBlockId);
                        var jumpBtn = SmallButton(targetBlk != null ? $"进入「{targetBlk.Title}」→" : "结束", () =>
                        {
                            if (targetBlk != null)
                            {
                                _selection.BlockId = targetBlk.Id;
                                _selection.MessageId = null;
                                _selection.Target = DetailTarget.Thread;
                                DrawCanvas(preserveScroll: false);
                                _refreshInspector();
                            }
                        });
                        jumpBtn.SetEnabled(targetBlk != null);
                        row.Add(jumpBtn);

                        row.Add(MiniIconBtn("⚙", "编辑此选项的条件/效果器", () =>
                        {
                            _selection.ChoiceIndex = cIdx;
                            _selection.Target = DetailTarget.Choice;
                            _showInspector();
                            _refreshInspector();
                        }));

                        var rmBtn = MiniIconBtn("删", "移除选项", () =>
                        {
                            ChatAssetActions.RemoveChoice(thread, block.Id, cIdx);
                            _selection.ChoiceIndex = -1;
                            _refreshWorkspace();
                        });
                        rmBtn.AddToClassList("chat-danger-btn");
                        row.Add(rmBtn);
                        card.Add(row);
                    }

                    card.Add(SmallButton("+ 添加文字选项 (自动建分支块)", () =>
                    {
                        ChatAssetActions.AddChoice(thread, block.Id, $"选项 {block.Choices.Count + 1}", autoCreateTargetBlock: true);
                        var refreshedBlk = thread.FindBlock(block.Id);
                        _selection.ChoiceIndex = refreshedBlk != null ? refreshedBlk.Choices.Count - 1 : -1;
                        _selection.Target = DetailTarget.Choice;
                        _refreshWorkspace();
                    }));
                    DrawTimeoutRow(card, thread, block, blkPath);
                    break;

                case ChatBlockEndingKind.WaitForStamp:
                    for (int i = 0; i < block.StampRoutes.Count; i++)
                    {
                        int rIdx = i;
                        var route = block.StampRoutes[rIdx];
                        string rPath = $"{blkPath}._stampRoutes.Array.data[{rIdx}]";
                        var row = new VisualElement();
                        row.AddToClassList("chat-branch-row");
                        row.EnableInClassList("chat-selected", _selection.Target == DetailTarget.StampRoute && _selection.RouteIndex == rIdx);

                        bool isFallback = route.MatchMode == ChatStampMatchMode.AnyFallback;
                        if (!isFallback && route.Stamp && route.Stamp.Sprite)
                        {
                            var img = new Image { sprite = route.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                            img.AddToClassList("chat-stamp-thumb-sm");
                            row.Add(img);
                        }

                        if (!isFallback)
                        {
                            var picker = StampPicker(_selection.Database, null, route.Stamp, s =>
                            {
                                _edits.Edit(thread, $"{rPath}._matchMode", p => p.intValue = (int)ChatStampMatchMode.SpecificStamp);
                                _edits.Edit(thread, $"{rPath}._stamp", p => p.objectReferenceValue = s);
                                if (s) _edits.Edit(thread, $"{rPath}._label", p => p.stringValue = s.Label);
                                _refreshWorkspace();
                            });
                            picker.AddToClassList("chat-grow");
                            row.Add(picker);
                        }
                        else
                        {
                            var lbl = new Label("任意其他表情 (兜底)");
                            lbl.AddToClassList("chat-grow");
                            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
                            row.Add(lbl);
                        }

                        var targetBlk = thread.FindBlock(route.TargetBlockId);
                        var jumpBtn = SmallButton(targetBlk != null ? $"进入「{targetBlk.Title}」→" : "结束", () =>
                        {
                            if (targetBlk != null)
                            {
                                _selection.BlockId = targetBlk.Id;
                                _selection.MessageId = null;
                                _selection.Target = DetailTarget.Thread;
                                DrawCanvas(preserveScroll: false);
                                _refreshInspector();
                            }
                        });
                        jumpBtn.SetEnabled(targetBlk != null);
                        row.Add(jumpBtn);

                        row.Add(MiniIconBtn("⚙", "编辑此分支的效果器", () =>
                        {
                            _selection.RouteIndex = rIdx;
                            _selection.Target = DetailTarget.StampRoute;
                            _showInspector();
                            _refreshInspector();
                        }));

                        var rmBtn = MiniIconBtn("删", "移除分支", () =>
                        {
                            ChatAssetActions.RemoveStampRoute(thread, block.Id, rIdx);
                            _selection.RouteIndex = -1;
                            _refreshWorkspace();
                        });
                        rmBtn.AddToClassList("chat-danger-btn");
                        row.Add(rmBtn);
                        card.Add(row);
                    }

                    var addRouteRow = new VisualElement();
                    addRouteRow.AddToClassList("chat-horizontal");
                    addRouteRow.style.marginTop = 4;
                    addRouteRow.Add(SmallButton("+ 指定表情分支", () =>
                    {
                        var defaultSt = _selection.Database.Stamps.FirstOrDefault(s => s);
                        ChatAssetActions.AddStampRoute(thread, block.Id, defaultSt ? defaultSt.Label : "指定表情", ChatStampMatchMode.SpecificStamp, true, defaultSt);
                        var refreshedBlk = thread.FindBlock(block.Id);
                        _selection.RouteIndex = refreshedBlk != null ? refreshedBlk.StampRoutes.Count - 1 : -1;
                        _selection.Target = DetailTarget.StampRoute;
                        _refreshWorkspace();
                    }));
                    addRouteRow.Add(SmallButton("+ 任意兜底分支", () =>
                    {
                        ChatAssetActions.AddStampRoute(thread, block.Id, "默认回应", ChatStampMatchMode.AnyFallback, true);
                        var refreshedBlk = thread.FindBlock(block.Id);
                        _selection.RouteIndex = refreshedBlk != null ? refreshedBlk.StampRoutes.Count - 1 : -1;
                        _selection.Target = DetailTarget.StampRoute;
                        _refreshWorkspace();
                    }));
                    card.Add(addRouteRow);
                    DrawTimeoutRow(card, thread, block, blkPath);
                    break;
            }

            _canvasStream.Add(card);
        }

        private void DrawTimeoutRow(VisualElement parent, ChatThread thread, ChatBlock block, string blkPath)
        {
            var fold = new Foldout { text = "已读不回超时追问 (可选)", value = block.TimeoutSeconds > 0f };
            var targetPicker = BlockTargetPicker(thread, "超时跳转块", block.TimeoutBlockId, v =>
                _edits.Edit(thread, $"{blkPath}._timeoutBlockId", p => p.stringValue = v));
            targetPicker.style.display = block.TimeoutSeconds > 0f ? DisplayStyle.Flex : DisplayStyle.None;

            var sec = new FloatField("超时秒数 (0=关闭)");
            sec.SetValueWithoutNotify(block.TimeoutSeconds);
            sec.RegisterValueChangedCallback(evt =>
            {
                float val = Mathf.Max(0f, evt.newValue);
                _edits.Edit(thread, $"{blkPath}._timeoutSeconds", p => p.floatValue = val);
                targetPicker.style.display = val > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            });
            fold.Add(sec);
            fold.Add(targetPicker);
            parent.Add(fold);
        }

        private void AddThreadMsg(ChatThread thread, ChatBlock block, ChatMessageKind kind, int insertIndex = -1, bool focusNew = false)
        {
            if (!thread || block == null) return;
            var defaultSender = _composerSender ?? DefaultOtherSender();
            int idx = insertIndex >= 0 ? insertIndex : block.Messages.Count;
            string id = ChatAssetActions.InsertBlockMessage(thread, block.Id, idx, defaultSender, kind);
            _selection.MessageId = id;
            _selection.Target = DetailTarget.Message;
            if (focusNew) _pendingFocusMessageId = id;
            _refreshWorkspace();
        }

        private void AddReactionMsg(ChatReaction reaction, ChatMessageKind kind, int insertIndex = -1, bool focusNew = false)
        {
            if (!reaction) return;
            var defaultSender = _composerSender ?? DefaultOtherSender();
            int idx = insertIndex >= 0 ? insertIndex : reaction.Replies.Count;
            string id = ChatAssetActions.InsertReactionReply(reaction, idx, defaultSender, kind);
            _selection.MessageId = id;
            _selection.Target = DetailTarget.Message;
            if (focusNew) _pendingFocusMessageId = id;
            _refreshWorkspace();
        }

        private void SelectMessage(string msgId)
        {
            if (_selection.Target == DetailTarget.Message && _selection.MessageId == msgId)
                return;
            _selection.MessageId = msgId;
            _selection.Target = DetailTarget.Message;

            // Update visual highlight in-place — NEVER rebuild _canvasStream here!
            foreach (var kv in _bubbleCards)
                kv.Value.EnableInClassList("chat-editor-bubble-selected", kv.Key == msgId);

            _refreshInspector();
        }

        private static string EndingLabel(ChatBlockEndingKind k) => k switch
        {
            ChatBlockEndingKind.EndThread => "结束本次剧情",
            ChatBlockEndingKind.JumpToBlock => "跳转到指定块 (汇合)",
            ChatBlockEndingKind.JumpToThread => "串联下一段剧情",
            ChatBlockEndingKind.WaitForChoice => "等待 3选1 文字选项",
            ChatBlockEndingKind.WaitForStamp => "等待表情包回复",
            _ => k.ToString()
        };
    }
}
