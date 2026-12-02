using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace WWChat.Editor
{
    public sealed partial class ChatEditorWindow
    {
        private static readonly List<ChatConditionKind> ConditionKinds = new()
        {
            ChatConditionKind.StatAtLeast,
            ChatConditionKind.StatAtMost,
            ChatConditionKind.FlagEquals,
            ChatConditionKind.FlagNotSet,
            ChatConditionKind.ThreadCompleted,
            ChatConditionKind.ThreadNotCompleted
        };

        private static readonly List<ChatEffectKind> EffectKinds = new()
        {
            ChatEffectKind.AddStat,
            ChatEffectKind.SetStat,
            ChatEffectKind.SetFlag,
            ChatEffectKind.UnlockStamp,
            ChatEffectKind.EmitSignal,
            ChatEffectKind.SetContactOnline,
            ChatEffectKind.SetContactOffline
        };

        // Live In-Editor Preview state
        private bool _isLivePreviewing;
        private bool _previewRefreshPending;
        private ChatService _previewService;
        private InMemoryChatContext _previewContext;
        private readonly List<string> _previewSignalLog = new();
        private double _lastPreviewTime;

        private void DrawDetails()
        {
            _detailsScroll.Clear();
            if (!_database)
                return;

            switch (_detailTarget)
            {
                case DetailTarget.Channel when _channel:
                    DrawChannelDetails(_channel);
                    break;
                case DetailTarget.Contact when _contact:
                    DrawContactDetails(_contact);
                    break;
                case DetailTarget.Stamp when _stamp:
                    DrawStampDetails(_stamp);
                    break;
                case DetailTarget.Thread when _thread:
                    DrawThreadDetails(_thread);
                    break;
                case DetailTarget.Reaction when _reaction:
                    DrawReactionDetails(_reaction);
                    break;
                case DetailTarget.Message:
                    DrawSelectedMessageDetails();
                    break;
                case DetailTarget.Choice when _thread:
                    DrawSelectedChoiceDetails(_thread);
                    break;
                case DetailTarget.StampRoute when _thread:
                    DrawSelectedStampRouteDetails(_thread);
                    break;
                default:
                    _detailsScroll.Add(Hint("点击左侧频道、联系人、表情、剧情，或点击画布中的任意气泡与选项，在这里调整详细属性。"));
                    break;
            }
        }

        private void DrawChannelDetails(ChatChannel ch)
        {
            _detailsScroll.Add(DetailTitle("频道属性"));
            _detailsScroll.Add(ReadOnlyId(ch.Id));

            var kindField = new PopupField<ChatChannelKind>("频道类型",
                new List<ChatChannelKind> { ChatChannelKind.Direct, ChatChannelKind.Group },
                ch.Kind,
                k => k == ChatChannelKind.Group ? "群聊 (Group)" : "私聊 (Direct)",
                k => k == ChatChannelKind.Group ? "群聊 (Group)" : "私聊 (Direct)");
            kindField.RegisterValueChangedCallback(evt =>
            {
                Edit(ch, "_kind", p => p.intValue = (int)evt.newValue);
                Refresh();
            });
            _detailsScroll.Add(kindField);

            _detailsScroll.Add(TextEditor("频道名称", ch.DisplayTitle, v =>
            {
                Edit(ch, "_title", p => p.stringValue = v);
                ChatAssetActions.SyncSubAssetName(ch, "Channel", v);
                DrawLeftAssets();
            }));

            if (ch.Kind == ChatChannelKind.Direct)
            {
                _detailsScroll.Add(ContactPicker("对方联系人", "请选择", ch.PrimaryContact, c =>
                {
                    Edit(ch, "_primaryContact", p => p.objectReferenceValue = c);
                    Refresh();
                }));
            }
            else
            {
                var iconField = new ObjectField("群头像") { objectType = typeof(Sprite), allowSceneObjects = false };
                iconField.SetValueWithoutNotify(ch.GroupIcon);
                iconField.RegisterValueChangedCallback(evt =>
                {
                    Edit(ch, "_groupIcon", p => p.objectReferenceValue = evt.newValue);
                    DrawDetails();
                });
                _detailsScroll.Add(iconField);

                _detailsScroll.Add(DetailTitle("群成员勾选"));
                foreach (var contact in _database.Contacts)
                {
                    if (!contact) continue;
                    var captured = contact;
                    bool isMember = ch.Members.Contains(captured);
                    var toggle = new Toggle(captured.DisplayName + (captured.IsPlayer ? " (我)" : ""));
                    toggle.SetValueWithoutNotify(isMember);
                    toggle.RegisterValueChangedCallback(evt =>
                    {
                        using var so = new SerializedObject(ch);
                        var arr = so.FindProperty("_members");
                        if (evt.newValue)
                        {
                            int idx = arr.arraySize;
                            arr.InsertArrayElementAtIndex(idx);
                            arr.GetArrayElementAtIndex(idx).objectReferenceValue = captured;
                        }
                        else
                        {
                            for (int i = arr.arraySize - 1; i >= 0; i--)
                            {
                                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == captured)
                                {
                                    arr.GetArrayElementAtIndex(i).objectReferenceValue = null;
                                    arr.DeleteArrayElementAtIndex(i);
                                }
                            }
                        }
                        Undo.SetCurrentGroupName("修改群成员");
                        so.ApplyModifiedProperties();
                        QueueSave(ch);
                        DrawComposer();
                    });
                    _detailsScroll.Add(toggle);
                }
            }

            var freeStamp = new Toggle("空闲时允许主动发表情包")
            {
                tooltip = "开启后，在无剧情等待时，玩家可随时发表情触发该频道的表情回复"
            };
            freeStamp.SetValueWithoutNotify(ch.AllowFreeStamp);
            freeStamp.RegisterValueChangedCallback(evt => Edit(ch, "_allowFreeStamp", p => p.boolValue = evt.newValue));
            _detailsScroll.Add(freeStamp);

            var unlockedCh = new Toggle("初始已在好友列表")
            {
                tooltip = "取消勾选后，该好友/群聊初始隐藏，玩家可在聊天软件左栏点放大镜搜索添加"
            };
            unlockedCh.SetValueWithoutNotify(ch.UnlockedByDefault);
            unlockedCh.RegisterValueChangedCallback(evt => Edit(ch, "_unlockedByDefault", p => p.boolValue = evt.newValue));
            _detailsScroll.Add(unlockedCh);

            var rm = SmallButton("删除此频道", () =>
            {
                if (EditorUtility.DisplayDialog("删除频道", $"确定删除频道「{ch.DisplayTitle}」？", "删除", "取消"))
                {
                    ChatAssetActions.RemoveChannel(_database, ch);
                    _channel = _database.Channels.FirstOrDefault(x => x);
                    Refresh();
                }
            });
            rm.AddToClassList("chat-danger-btn");
            rm.style.marginTop = 10;
            _detailsScroll.Add(rm);
        }

        private void DrawContactDetails(ChatContact contact)
        {
            _detailsScroll.Add(DetailTitle("联系人资料"));
            _detailsScroll.Add(ReadOnlyId(contact.Id));

            _detailsScroll.Add(TextEditor("显示名称", contact.DisplayName, v =>
            {
                Edit(contact, "_displayName", p => p.stringValue = v);
                ChatAssetActions.SyncSubAssetName(contact, "Contact", v);
                DrawLeftAssets();
            }));

            _detailsScroll.Add(TextEditor("账号号码", contact.AccountNumber, v => Edit(contact, "_accountNumber", p => p.stringValue = v.Trim())));
            _detailsScroll.Add(TextEditor("个性签名", contact.Bio, v => Edit(contact, "_bio", p => p.stringValue = v)));

            var isPlayer = new Toggle("这是玩家本人 (右侧气泡)");
            isPlayer.SetValueWithoutNotify(contact.IsPlayer);
            isPlayer.RegisterValueChangedCallback(evt =>
            {
                Edit(contact, "_isPlayer", p => p.boolValue = evt.newValue);
                Refresh();
            });
            _detailsScroll.Add(isPlayer);

            var color = new ColorField("标识色") { value = contact.AccentColor };
            color.RegisterValueChangedCallback(evt =>
            {
                Edit(contact, "_accentColor", p => p.colorValue = evt.newValue);
                DrawLeftAssets();
            });
            _detailsScroll.Add(color);

            var avatarField = new ObjectField("联系人头像") { objectType = typeof(Sprite), allowSceneObjects = false };
            avatarField.SetValueWithoutNotify(contact.DefaultAvatar);
            avatarField.RegisterValueChangedCallback(evt =>
            {
                Edit(contact, "_defaultAvatar", p => p.objectReferenceValue = evt.newValue);
                Refresh();
            });
            _detailsScroll.Add(avatarField);

            if (contact.DefaultAvatar)
            {
                var img = new Image { sprite = contact.DefaultAvatar, scaleMode = ScaleMode.ScaleToFit };
                img.AddToClassList("chat-detail-preview");
                _detailsScroll.Add(img);
            }

            var rm = SmallButton("移除联系人", () =>
            {
                if (EditorUtility.DisplayDialog("移除联系人", $"确定移除「{contact.DisplayName}」？", "移除", "取消"))
                {
                    ChatAssetActions.RemoveContact(_database, contact);
                    _contact = null;
                    _detailTarget = DetailTarget.None;
                    Refresh();
                }
            });
            rm.AddToClassList("chat-danger-btn");
            rm.style.marginTop = 10;
            _detailsScroll.Add(rm);
        }

        private void DrawStampDetails(ChatStamp stamp)
        {
            _detailsScroll.Add(DetailTitle("表情属性"));
            _detailsScroll.Add(ReadOnlyId(stamp.Id));

            _detailsScroll.Add(TextEditor("表情名称", stamp.Label, v =>
            {
                Edit(stamp, "_label", p => p.stringValue = v);
                ChatAssetActions.SyncSubAssetName(stamp, "Stamp", v);
                DrawLeftAssets();
            }));

            var spField = new ObjectField("表情图片") { objectType = typeof(Sprite), allowSceneObjects = false };
            spField.SetValueWithoutNotify(stamp.Sprite);
            spField.RegisterValueChangedCallback(evt =>
            {
                Edit(stamp, "_sprite", p => p.objectReferenceValue = evt.newValue);
                Refresh();
            });
            _detailsScroll.Add(spField);

            if (stamp.Sprite)
            {
                var img = new Image { sprite = stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                img.AddToClassList("chat-detail-preview");
                _detailsScroll.Add(img);
            }

            var unlocked = new Toggle("玩家初始已拥有")
            {
                tooltip = "勾选 = 玩家一开始就能在表情栏发这张表情；取消勾选 = 需等别人在聊天里发过后，玩家右键「添加到表情」才能收藏使用"
            };
            unlocked.SetValueWithoutNotify(stamp.UnlockedByDefault);
            unlocked.RegisterValueChangedCallback(evt =>
            {
                Edit(stamp, "_unlockedByDefault", p => p.boolValue = evt.newValue);
                DrawLeftAssets();
            });
            _detailsScroll.Add(unlocked);

            _detailsScroll.Add(Hint("提示：取消勾选「玩家初始已拥有」即可做成别人专属表情，玩家在聊天界面右键点击后可「添加到表情」。"));

            var rm = SmallButton("移除表情", () =>
            {
                if (EditorUtility.DisplayDialog("移除表情", $"确定移除表情「{stamp.Label}」？", "移除", "取消"))
                {
                    ChatAssetActions.RemoveStamp(_database, stamp);
                    _stamp = null;
                    _detailTarget = DetailTarget.None;
                    Refresh();
                }
            });
            rm.AddToClassList("chat-danger-btn");
            rm.style.marginTop = 10;
            _detailsScroll.Add(rm);
        }

        private void DrawThreadDetails(ChatThread thread)
        {
            _detailsScroll.Add(DetailTitle("主动剧情属性"));
            _detailsScroll.Add(ReadOnlyId(thread.Id));

            _detailsScroll.Add(TextEditor("剧情标题", thread.Title, v =>
            {
                Edit(thread, "_title", p => p.stringValue = v);
                ChatAssetActions.SyncSubAssetName(thread, "Thread", v);
                DrawLeftAssets();
                if (_canvasTitleBtn != null)
                    _canvasTitleBtn.text = $"💬 {(string.IsNullOrWhiteSpace(v) ? thread.name : v)}  (点击编辑剧情属性)";
            }));

            _detailsScroll.Add(TextEditor("分组标签", thread.GroupTag, v => Edit(thread, "_groupTag", p => p.stringValue = v)));

            var autoToggle = new Toggle("满足条件时自动推送")
            {
                tooltip = "频道空闲且条件满足时自动推送。试播和默认控制器会定期检查。"
            };
            autoToggle.SetValueWithoutNotify(thread.AutoDeliverWhenEligible);
            autoToggle.RegisterValueChangedCallback(evt =>
            {
                Edit(thread, "_autoDeliverWhenEligible", p => p.boolValue = evt.newValue);
                DrawLeftAssets();
            });
            _detailsScroll.Add(autoToggle);

            AddExternalKeyPicker(_detailsScroll, "触发事件键 (可选)", ChatExternalKeyRegistry.EventKeys, thread.TriggerEventKey,
                v => Edit(thread, "_triggerEventKey", p => p.stringValue = v),
                "收到匹配事件后通过 ChatService.TryTriggerEvent(eventKey) 主动触发此剧情");

            _detailsScroll.Add(IntEditor("优先级", thread.Priority, v =>
            {
                Edit(thread, "_priority", p => p.intValue = v);
                DrawLeftAssets();
            }));

            _detailsScroll.Add(IntEditor("可播次数 (0=不限)", thread.PlayLimit, v =>
                Edit(thread, "_playLimit", p => p.intValue = Mathf.Max(0, v))));

            DrawConditionsSection(thread, "_conditions", thread.Conditions);
        }

        private void DrawReactionDetails(ChatReaction reaction)
        {
            _detailsScroll.Add(DetailTitle("表情回复规则"));
            _detailsScroll.Add(ReadOnlyId(reaction.Id));

            _detailsScroll.Add(TextEditor("规则名称", reaction.Title, v =>
            {
                Edit(reaction, "_title", p => p.stringValue = v);
                ChatAssetActions.SyncSubAssetName(reaction, "Reaction", v);
                DrawLeftAssets();
                if (_canvasTitleBtn != null)
                    _canvasTitleBtn.text = $"😊 表情回复：{(string.IsNullOrWhiteSpace(v) ? reaction.name : v)}  (点击编辑规则属性)";
            }));

            bool isFallback = reaction.MatchMode == ChatStampMatchMode.AnyFallback;
            var currentMode = isFallback ? ChatStampMatchMode.AnyFallback : ChatStampMatchMode.SpecificStamp;
            var modePicker = new PopupField<ChatStampMatchMode>("触发方式", SimpleStampModes, currentMode, SimpleStampModeLabel, SimpleStampModeLabel);
            modePicker.RegisterValueChangedCallback(evt =>
            {
                Edit(reaction, "_matchMode", p => p.intValue = (int)evt.newValue);
                if (evt.newValue == ChatStampMatchMode.SpecificStamp && !reaction.Stamp)
                {
                    var first = _database.Stamps.FirstOrDefault(s => s);
                    if (first) Edit(reaction, "_stamp", p => p.objectReferenceValue = first);
                }
                Refresh();
            });
            _detailsScroll.Add(modePicker);

            if (!isFallback)
            {
                _detailsScroll.Add(StampPicker("指定表情", reaction.Stamp, s =>
                {
                    Edit(reaction, "_matchMode", p => p.intValue = (int)ChatStampMatchMode.SpecificStamp);
                    Edit(reaction, "_stamp", p => p.objectReferenceValue = s);
                    Refresh();
                }));

                if (reaction.Stamp && reaction.Stamp.Sprite)
                {
                    var img = new Image { sprite = reaction.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("chat-detail-preview");
                    _detailsScroll.Add(img);
                }
            }

            _detailsScroll.Add(IntEditor("优先级", reaction.Priority, v =>
            {
                Edit(reaction, "_priority", p => p.intValue = v);
                DrawLeftAssets();
            }));

            _detailsScroll.Add(ThreadTargetPicker("回复后串联剧情 (可选)", reaction.TriggerThreadId, v =>
                Edit(reaction, "_triggerThreadId", p => p.stringValue = v)));

            DrawConditionsSection(reaction, "_conditions", reaction.Conditions);
            DrawEffectsSection(reaction, "_effects", reaction.Effects);
        }

        private void DrawSelectedMessageDetails()
        {
            Object ownerAsset = _reaction != null ? (Object)_reaction : _thread;
            string propPath = null;
            ChatMessageNode msg = null;

            if (_reaction != null)
            {
                for (int i = 0; i < _reaction.Replies.Count; i++)
                {
                    if (_reaction.Replies[i]?.Id == _messageId)
                    {
                        msg = _reaction.Replies[i];
                        propPath = $"_replies.Array.data[{i}]";
                        break;
                    }
                }
            }
            else if (_thread != null)
            {
                int bIdx = FindBlockIndex(_thread, _blockId);
                if (bIdx >= 0)
                {
                    var blk = _thread.Blocks[bIdx];
                    for (int i = 0; i < blk.Messages.Count; i++)
                    {
                        if (blk.Messages[i]?.Id == _messageId)
                        {
                            msg = blk.Messages[i];
                            propPath = $"_blocks.Array.data[{bIdx}]._messages.Array.data[{i}]";
                            break;
                        }
                    }
                }
            }

            if (msg == null || ownerAsset == null)
            {
                _detailsScroll.Add(Hint("未选中消息气泡。"));
                return;
            }

            _detailsScroll.Add(DetailTitle("气泡消息属性"));

            var kindField = new PopupField<ChatMessageKind>("消息类型", MessageKinds, msg.Kind, MsgKindLabel, MsgKindLabel);
            kindField.RegisterValueChangedCallback(evt =>
            {
                Edit(ownerAsset, $"{propPath}._kind", p => p.intValue = (int)evt.newValue);
                Refresh();
            });
            _detailsScroll.Add(kindField);

            if (msg.Kind != ChatMessageKind.SystemNotice)
            {
                _detailsScroll.Add(ContactPicker("发送者", "默认联系人", msg.Sender, c =>
                {
                    Edit(ownerAsset, $"{propPath}._sender", p => p.objectReferenceValue = c);
                    Refresh();
                }));
            }

            if (msg.Kind == ChatMessageKind.Attachment)
            {
                _detailsScroll.Add(DetailTitle("通用附件卡片"));
                AddExternalKeyPicker(_detailsScroll, "附件键 (AttachmentKey)", ChatExternalKeyRegistry.AttachmentKeys, msg.Attachment?.Key, v =>
                {
                    Edit(ownerAsset, $"{propPath}._attachment._key", p => p.stringValue = v);
                    Refresh();
                }, "外部业务可识别的透明 Key（如物品 ID / URL / 资源标识），不耦合具体插件");
                _detailsScroll.Add(TextEditor("卡片标题", msg.Attachment?.Title, v =>
                {
                    Edit(ownerAsset, $"{propPath}._attachment._title", p => p.stringValue = v);
                    Refresh();
                }));
                _detailsScroll.Add(TextEditor("副标题 / 说明", msg.Attachment?.Subtitle, v =>
                {
                    Edit(ownerAsset, $"{propPath}._attachment._subtitle", p => p.stringValue = v);
                    Refresh();
                }));
                _detailsScroll.Add(TextEditor("附件类型标签", msg.Attachment?.Category, v =>
                    Edit(ownerAsset, $"{propPath}._attachment._category", p => p.stringValue = v)));
                var iconField = new ObjectField("卡片图标 (可选)") { objectType = typeof(Sprite), allowSceneObjects = false };
                iconField.SetValueWithoutNotify(msg.Attachment?.Icon);
                iconField.RegisterValueChangedCallback(evt =>
                    Edit(ownerAsset, $"{propPath}._attachment._icon", p => p.objectReferenceValue = evt.newValue));
                _detailsScroll.Add(iconField);
            }

            _detailsScroll.Add(DetailTitle("节奏与拟真效果"));
            var delay = new FloatField("发送前延迟 (秒)");
            delay.SetValueWithoutNotify(msg.DelaySeconds);
            delay.RegisterValueChangedCallback(evt =>
            {
                Edit(ownerAsset, $"{propPath}._delaySeconds", p => p.floatValue = Mathf.Max(0f, evt.newValue));
                RefreshBubbleChipsInPlace(msg);
            });
            _detailsScroll.Add(delay);

            // Group chats never show typing indicators — only expose for Direct chat non-player messages!
            bool isDirectChannel = _channel == null || _channel.Kind == ChatChannelKind.Direct;
            if (isDirectChannel && msg.Kind != ChatMessageKind.SystemNotice && (msg.Sender == null || !msg.Sender.IsPlayer))
            {
                var typing = new Toggle("延迟期间显示「正在输入…」");
                typing.SetValueWithoutNotify(msg.ShowTypingIndicator);
                typing.RegisterValueChangedCallback(evt =>
                {
                    Edit(ownerAsset, $"{propPath}._showTypingIndicator", p => p.boolValue = evt.newValue);
                    RefreshBubbleChipsInPlace(msg);
                });
                _detailsScroll.Add(typing);
            }

            var recallNoticeField = TextEditor("撤回提示文案", msg.RecallNotice, v =>
                Edit(ownerAsset, $"{propPath}._recallNotice", p => p.stringValue = v));
            recallNoticeField.style.display = msg.RecallAfterSeconds > 0f ? DisplayStyle.Flex : DisplayStyle.None;

            var recall = new FloatField("发送后撤回秒数 (0=不撤回)");
            recall.SetValueWithoutNotify(msg.RecallAfterSeconds);
            recall.RegisterValueChangedCallback(evt =>
            {
                float val = Mathf.Max(0f, evt.newValue);
                Edit(ownerAsset, $"{propPath}._recallAfterSeconds", p => p.floatValue = val);
                recallNoticeField.style.display = val > 0f ? DisplayStyle.Flex : DisplayStyle.None;
                RefreshBubbleChipsInPlace(msg);
            });
            _detailsScroll.Add(recall);
            _detailsScroll.Add(recallNoticeField);

            var sfx = new ObjectField("专属提示音 (可选)") { objectType = typeof(AudioClip), allowSceneObjects = false };
            sfx.SetValueWithoutNotify(msg.SoundEffect);
            sfx.RegisterValueChangedCallback(evt => Edit(ownerAsset, $"{propPath}._soundEffect", p => p.objectReferenceValue = evt.newValue));
            _detailsScroll.Add(sfx);

            AddExternalKeyPicker(_detailsScroll, "提示音 CueId (可选)", ChatExternalKeyRegistry.AudioCueKeys, msg.SoundCueId,
                v => Edit(ownerAsset, $"{propPath}._soundCueId", p => p.stringValue = v),
                "优先通过外部音频服务（如 WWAudio）按 CueId 播放；未填或未命中时回退上方 AudioClip");

            DrawEffectsSection(ownerAsset, $"{propPath}._effects", msg.Effects);
        }

        private void DrawSelectedChoiceDetails(ChatThread thread)
        {
            int bIdx = FindBlockIndex(thread, _blockId);
            if (bIdx < 0) return;
            var block = thread.Blocks[bIdx];
            if (_selectedChoiceIndex < 0 || _selectedChoiceIndex >= block.Choices.Count) return;

            var opt = block.Choices[_selectedChoiceIndex];
            string path = $"_blocks.Array.data[{bIdx}]._choices.Array.data[{_selectedChoiceIndex}]";

            _detailsScroll.Add(DetailTitle($"文字回复选项 #{_selectedChoiceIndex + 1}"));
            _detailsScroll.Add(TextEditor("实际发出文案 (留空同按钮)", opt.EffectiveSendText == opt.ButtonLabel ? "" : opt.EffectiveSendText, v =>
                Edit(thread, $"{path}._sendText", p => p.stringValue = v)));

            _detailsScroll.Add(StampPicker("附带表情 (可选)", opt.SendStamp, s =>
                Edit(thread, $"{path}._sendStamp", p => p.objectReferenceValue = s)));

            _detailsScroll.Add(BlockTargetPicker(thread, "跳转分支块", opt.TargetBlockId, v =>
            {
                Edit(thread, $"{path}._targetBlockId", p => p.stringValue = v);
                Refresh();
            }));

            DrawConditionsSection(thread, $"{path}._conditions", opt.Conditions);
            DrawEffectsSection(thread, $"{path}._effects", opt.Effects);
        }

        private void DrawSelectedStampRouteDetails(ChatThread thread)
        {
            int bIdx = FindBlockIndex(thread, _blockId);
            if (bIdx < 0) return;
            var block = thread.Blocks[bIdx];
            if (_selectedRouteIndex < 0 || _selectedRouteIndex >= block.StampRoutes.Count) return;

            var route = block.StampRoutes[_selectedRouteIndex];
            string path = $"_blocks.Array.data[{bIdx}]._stampRoutes.Array.data[{_selectedRouteIndex}]";

            _detailsScroll.Add(DetailTitle($"表情回复分支 #{_selectedRouteIndex + 1}"));
            _detailsScroll.Add(TextEditor("分支备注名", route.Label, v =>
                Edit(thread, $"{path}._label", p => p.stringValue = v)));

            bool isFallback = route.MatchMode == ChatStampMatchMode.AnyFallback;
            var currentMode = isFallback ? ChatStampMatchMode.AnyFallback : ChatStampMatchMode.SpecificStamp;
            var modePicker = new PopupField<ChatStampMatchMode>("触发方式", SimpleStampModes, currentMode, SimpleStampModeLabel, SimpleStampModeLabel);
            modePicker.RegisterValueChangedCallback(evt =>
            {
                Edit(thread, $"{path}._matchMode", p => p.intValue = (int)evt.newValue);
                Refresh();
            });
            _detailsScroll.Add(modePicker);

            if (!isFallback)
            {
                _detailsScroll.Add(StampPicker("指定表情", route.Stamp, s =>
                {
                    Edit(thread, $"{path}._matchMode", p => p.intValue = (int)ChatStampMatchMode.SpecificStamp);
                    Edit(thread, $"{path}._stamp", p => p.objectReferenceValue = s);
                    Refresh();
                }));
            }

            _detailsScroll.Add(BlockTargetPicker(thread, "跳转分支块", route.TargetBlockId, v =>
            {
                Edit(thread, $"{path}._targetBlockId", p => p.stringValue = v);
                Refresh();
            }));

            DrawEffectsSection(thread, $"{path}._effects", route.Effects);
        }

        private void DrawConditionsSection(Object asset, string arrayPath, IReadOnlyList<ChatCondition> list)
        {
            _detailsScroll.Add(DetailTitle($"触发条件 ({list?.Count ?? 0})"));
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = i;
                    var c = list[idx];
                    string p = $"{arrayPath}.Array.data[{idx}]";
                    var card = new VisualElement();
                    card.AddToClassList("chat-sub-card");

                    var top = new VisualElement();
                    top.AddToClassList("chat-horizontal");
                    var kindPicker = new PopupField<ChatConditionKind>(null, ConditionKinds, c.Kind, CondLabel, CondLabel);
                    kindPicker.AddToClassList("chat-grow");
                    kindPicker.RegisterValueChangedCallback(evt =>
                    {
                        Edit(asset, $"{p}._kind", prop => prop.intValue = (int)evt.newValue);
                        DrawDetails();
                    });
                    top.Add(kindPicker);
                    top.Add(MiniIconBtn("×", "删除条件", () =>
                    {
                        using var so = new SerializedObject(asset);
                        so.FindProperty(arrayPath).DeleteArrayElementAtIndex(idx);
                        so.ApplyModifiedProperties();
                        QueueSave(asset);
                        DrawDetails();
                    }));
                    card.Add(top);

                    switch (c.Kind)
                    {
                        case ChatConditionKind.StatAtLeast:
                        case ChatConditionKind.StatAtMost:
                            AddExternalKeyPicker(card, "数值键 (如 like)", ChatExternalKeyRegistry.StatKeys, c.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v));
                            card.Add(IntEditor("阈值", c.IntValue, v => Edit(asset, $"{p}._intValue", prop => prop.intValue = v)));
                            break;
                        case ChatConditionKind.FlagEquals:
                            AddExternalKeyPicker(card, "Flag 键", ChatExternalKeyRegistry.FlagKeys, c.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v));
                            card.Add(TextEditor("期望值", c.StringValue, v => Edit(asset, $"{p}._stringValue", prop => prop.stringValue = v)));
                            break;
                        case ChatConditionKind.FlagNotSet:
                            AddExternalKeyPicker(card, "Flag 键", ChatExternalKeyRegistry.FlagKeys, c.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v));
                            break;
                        case ChatConditionKind.ThreadCompleted:
                        case ChatConditionKind.ThreadNotCompleted:
                            card.Add(ThreadTargetPicker("目标剧情", c.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v)));
                            break;
                    }
                    _detailsScroll.Add(card);
                }
            }

            _detailsScroll.Add(SmallButton("+ 添加条件", () =>
            {
                using var so = new SerializedObject(asset);
                var arr = so.FindProperty(arrayPath);
                int idx = arr.arraySize;
                arr.InsertArrayElementAtIndex(idx);
                var elem = arr.GetArrayElementAtIndex(idx);
                elem.FindPropertyRelative("_kind").intValue = (int)ChatConditionKind.StatAtLeast;
                elem.FindPropertyRelative("_key").stringValue = "like";
                elem.FindPropertyRelative("_intValue").intValue = 0;
                so.ApplyModifiedProperties();
                QueueSave(asset);
                DrawDetails();
            }));
        }

        private void DrawEffectsSection(Object asset, string arrayPath, IReadOnlyList<ChatEffect> list)
        {
            _detailsScroll.Add(DetailTitle($"附带效果器 ({list?.Count ?? 0})"));
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = i;
                    var e = list[idx];
                    string p = $"{arrayPath}.Array.data[{idx}]";
                    var card = new VisualElement();
                    card.AddToClassList("chat-sub-card");

                    var top = new VisualElement();
                    top.AddToClassList("chat-horizontal");
                    var kindPicker = new PopupField<ChatEffectKind>(null, EffectKinds, e.Kind, EffectLabel, EffectLabel);
                    kindPicker.AddToClassList("chat-grow");
                    kindPicker.RegisterValueChangedCallback(evt =>
                    {
                        Edit(asset, $"{p}._kind", prop => prop.intValue = (int)evt.newValue);
                        DrawDetails();
                    });
                    top.Add(kindPicker);
                    top.Add(MiniIconBtn("×", "删除效果", () =>
                    {
                        using var so = new SerializedObject(asset);
                        so.FindProperty(arrayPath).DeleteArrayElementAtIndex(idx);
                        so.ApplyModifiedProperties();
                        QueueSave(asset);
                        Refresh();
                    }));
                    card.Add(top);

                    switch (e.Kind)
                    {
                        case ChatEffectKind.AddStat:
                        case ChatEffectKind.SetStat:
                            AddExternalKeyPicker(card, "数值键 (如 like)", ChatExternalKeyRegistry.StatKeys, e.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v));
                            card.Add(IntEditor(e.Kind == ChatEffectKind.AddStat ? "增减量" : "设为值", e.IntValue, v => Edit(asset, $"{p}._intValue", prop => prop.intValue = v)));
                            break;
                        case ChatEffectKind.SetFlag:
                            AddExternalKeyPicker(card, "Flag 键", ChatExternalKeyRegistry.FlagKeys, e.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v));
                            card.Add(TextEditor("写入值", e.StringValue, v => Edit(asset, $"{p}._stringValue", prop => prop.stringValue = v)));
                            break;
                        case ChatEffectKind.UnlockStamp:
                            card.Add(StampPicker("解锁表情", e.Stamp, s => Edit(asset, $"{p}._stamp", prop => prop.objectReferenceValue = s)));
                            break;
                        case ChatEffectKind.EmitSignal:
                            AddExternalKeyPicker(card, "信号键 (Signal)", ChatExternalKeyRegistry.SignalKeys, e.Key, v => Edit(asset, $"{p}._key", prop => prop.stringValue = v));
                            card.Add(TextEditor("附带参数", e.StringValue, v => Edit(asset, $"{p}._stringValue", prop => prop.stringValue = v)));
                            break;
                        case ChatEffectKind.SetContactOnline:
                        case ChatEffectKind.SetContactOffline:
                            card.Add(ContactPicker("联系人", "请选择联系人", _database.FindContactById(e.Key),
                                contact => Edit(asset, $"{p}._key", prop => prop.stringValue = contact != null ? contact.Id : string.Empty),
                                includePlayer: false));
                            break;
                    }
                    _detailsScroll.Add(card);
                }
            }

            _detailsScroll.Add(SmallButton("+ 添加效果", () =>
            {
                using var so = new SerializedObject(asset);
                var arr = so.FindProperty(arrayPath);
                int idx = arr.arraySize;
                arr.InsertArrayElementAtIndex(idx);
                var elem = arr.GetArrayElementAtIndex(idx);
                elem.FindPropertyRelative("_kind").intValue = (int)ChatEffectKind.AddStat;
                elem.FindPropertyRelative("_key").stringValue = "like";
                elem.FindPropertyRelative("_intValue").intValue = 5;
                so.ApplyModifiedProperties();
                QueueSave(asset);
                Refresh();
            }));
        }

        // ==================== VALIDATION DRAWER ====================

        private void RunValidation()
        {
            _validationBanner.Clear();
            if (!_database) return;

            var issues = ChatDatabaseValidator.Validate(_database);
            _validationBanner.style.display = DisplayStyle.Flex;

            var header = new VisualElement();
            header.AddToClassList("chat-horizontal");
            var lbl = new Label(issues.Count == 0 ? "✅ 校验通过，未发现问题。" : $"⚠ 发现 {issues.Count} 项待检查内容：");
            lbl.AddToClassList("chat-grow");
            header.Add(lbl);
            header.Add(SmallButton("收起", () => _validationBanner.style.display = DisplayStyle.None));
            _validationBanner.Add(header);

            foreach (var issue in issues)
            {
                var row = new VisualElement();
                row.AddToClassList("chat-horizontal");
                row.style.marginTop = 2;
                var box = new HelpBox(issue.Message, issue.Severity == MessageType.Error ? HelpBoxMessageType.Error : HelpBoxMessageType.Warning);
                box.AddToClassList("chat-grow");
                row.Add(box);
                if (issue.Channel || issue.Thread || issue.Reaction)
                {
                    row.Add(SmallButton("定位", () =>
                    {
                        if (issue.Channel) _channel = issue.Channel;
                        if (issue.Thread) { _thread = issue.Thread; _reaction = null; _blockId = issue.BlockId ?? "root"; _detailTarget = DetailTarget.Thread; }
                        else if (issue.Reaction) { _reaction = issue.Reaction; _thread = null; _detailTarget = DetailTarget.Reaction; }
                        else if (issue.Channel) { _detailTarget = DetailTarget.Channel; }
                        Refresh();
                    }));
                }
                _validationBanner.Add(row);
            }
        }

        // ==================== LIVE IN-EDITOR PLAY PREVIEW ====================

        private void ToggleLivePreview()
        {
            if (_isLivePreviewing)
                StopLivePreview();
            else
                StartLivePreview();
        }

        private void StartLivePreview()
        {
            if (!_database) return;
            SaveEdits();

            _previewSignalLog.Clear();
            _previewContext = new InMemoryChatContext();
            _previewContext.SignalEmitted += (k, p, ch) => _previewSignalLog.Add($"[{DateTime.Now:HH:mm:ss}] {ch?.DisplayTitle} ⚡ {k}({p})");
            _previewService = new ChatService(_database, _previewContext) { AutoDeliverCheckInterval = 1f };
            _previewService.ChannelsChanged += QueuePreviewRefresh;
            _previewService.ChannelUpdated += _ => QueuePreviewRefresh();
            _previewService.StampUnlocked += _ => QueuePreviewRefresh();

            _isLivePreviewing = true;
            _previewService.CheckAutoDeliverThreads();
            _lastPreviewTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += TickLivePreview;

            _editContainer.style.display = DisplayStyle.None;
            _previewContainer.style.display = DisplayStyle.Flex;
            _previewToggleBtn.text = "■ 退出试播";
            DrawLivePreview();
        }

        private void StopLivePreview()
        {
            if (!_isLivePreviewing) return;
            _isLivePreviewing = false;
            EditorApplication.update -= TickLivePreview;
            _previewService = null;
            _previewContext = null;

            if (_editContainer != null) _editContainer.style.display = DisplayStyle.Flex;
            if (_previewContainer != null) _previewContainer.style.display = DisplayStyle.None;
            if (_previewToggleBtn != null) _previewToggleBtn.text = "▶ 实时试播";
            Refresh();
        }

        private void TickLivePreview()
        {
            if (!_isLivePreviewing || _previewService == null) return;
            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - _lastPreviewTime), 0f, 0.25f);
            _lastPreviewTime = now;
            _previewService.Tick(dt);
            if (_previewRefreshPending)
                DrawLivePreview();
        }

        private void QueuePreviewRefresh() => _previewRefreshPending = true;

        private void DrawLivePreview()
        {
            _previewRefreshPending = false;
            if (_previewContainer == null || _previewService == null) return;
            _previewContainer.Clear();

            var bar = new VisualElement();
            bar.AddToClassList("chat-preview-bar");
            bar.Add(new Label($"总未读红点: {_previewService.TotalUnreadCount}  |  模拟推送："));

            foreach (var t in _database.Threads)
            {
                if (!t || !t.Channel) continue;
                var captured = t;
                bar.Add(SmallButton($"推送「{captured.Title}」", () => _previewService.TryStartThread(captured, force: true)));
            }
            bar.Add(SmallButton("收起聊天(测红点)", () => _previewService.CloseOpenChannel()));
            bar.Add(SmallButton("重置试播", () => { StopLivePreview(); StartLivePreview(); }));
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
                    if (_previewService.CanSaveStamp(msg))
                    {
                        var capturedStamp = msg.Stamp;
                        b.tooltip = "右键点击：添加到表情";
                        b.RegisterCallback<PointerDownEvent>(evt =>
                        {
                            if (evt.button != 1) return;
                            evt.StopPropagation();
                            var menu = new GenericMenu();
                            if (_previewService.IsStampUnlocked(capturedStamp))
                                menu.AddDisabledItem(new GUIContent($"「{capturedStamp.Label}」已在表情库中"));
                            else
                                menu.AddItem(new GUIContent($"添加到表情：{capturedStamp.Label}"), false, () =>
                                {
                                    if (_previewService.TrySaveStamp(capturedStamp))
                                        ShowNotification(new GUIContent($"已添加到表情：{capturedStamp.Label}"));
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

        // ==================== PICKER HELPERS ====================

        private PopupField<ChatContact> ContactPicker(string label, string empty, ChatContact current, Action<ChatContact> changed,
            bool includePlayer = true)
        {
            var list = new List<ChatContact> { null };
            list.AddRange(_database.Contacts.Where(c => c && (includePlayer || !c.IsPlayer)).Distinct());
            int idx = current ? Mathf.Max(0, list.IndexOf(current)) : 0;
            string Fmt(ChatContact c) => c ? (c.DisplayName + (c.IsPlayer ? " (我)" : "")) : empty;
            var picker = new PopupField<ChatContact>(label, list, idx, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private PopupField<ChatStamp> StampPicker(string label, ChatStamp current, Action<ChatStamp> changed)
        {
            var list = new List<ChatStamp> { null };
            list.AddRange(_database.Stamps.Where(s => s).Distinct());
            int idx = current ? Mathf.Max(0, list.IndexOf(current)) : 0;
            string Fmt(ChatStamp s) => s ? s.Label : "未选择";
            var picker = new PopupField<ChatStamp>(label, list, idx, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private PopupField<string> BlockTargetPicker(ChatThread thread, string label, string currentId, Action<string> changed)
        {
            var ids = new List<string> { string.Empty };
            ids.AddRange(thread.Blocks.Where(b => b != null).Select(b => b.Id));
            string sel = currentId ?? string.Empty;
            if (!ids.Contains(sel)) ids.Add(sel);
            string Fmt(string id)
            {
                if (string.IsNullOrEmpty(id)) return "结束剧情";
                var b = thread.FindBlock(id);
                return b != null ? $"{b.Title} ({b.Id})" : "无效 · " + id;
            }
            var picker = new PopupField<string>(label, ids, sel, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private PopupField<string> ThreadTargetPicker(string label, string currentId, Action<string> changed)
        {
            var ids = new List<string> { string.Empty };
            ids.AddRange(_database.Threads.Where(t => t != null).Select(t => t.Id));
            string sel = currentId ?? string.Empty;
            if (!ids.Contains(sel)) ids.Add(sel);
            string Fmt(string id)
            {
                if (string.IsNullOrEmpty(id)) return "无";
                var t = _database.FindThreadById(id);
                return t != null ? $"{t.Channel?.DisplayTitle} / {t.Title}" : "无效 · " + id;
            }
            var picker = new PopupField<string>(label, ids, sel, Fmt, Fmt);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private static TextField ReadOnlyId(string id)
        {
            var f = new TextField("稳定 ID") { isReadOnly = true, tooltip = id };
            f.SetValueWithoutNotify(id ?? string.Empty);
            return f;
        }

        private static TextField TextEditor(string label, string value, Action<string> changed)
        {
            var f = new TextField(label);
            f.SetValueWithoutNotify(value ?? string.Empty);
            f.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return f;
        }

        private static IntegerField IntEditor(string label, int value, Action<int> changed)
        {
            var f = new IntegerField(label);
            f.SetValueWithoutNotify(value);
            f.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return f;
        }

        private const string ChatCustomKeySentinel = "__WWCHAT_CUSTOM_KEY__";

        private static void AddExternalKeyPicker(
            VisualElement host,
            string label,
            IReadOnlyList<ChatKeyPreset> presets,
            string currentValue,
            Action<string> onChanged,
            string tooltip = null)
        {
            if (presets == null || presets.Count == 0)
            {
                var field = TextEditor(label, currentValue, onChanged);
                if (!string.IsNullOrEmpty(tooltip))
                    field.tooltip = tooltip;
                host.Add(field);
                return;
            }

            var choices = new List<string> { string.Empty };
            var labelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [string.Empty] = "无"
            };
            for (int i = 0; i < presets.Count; i++)
            {
                var p = presets[i];
                if (p == null || string.IsNullOrWhiteSpace(p.Key))
                    continue;
                if (!labelMap.ContainsKey(p.Key))
                {
                    choices.Add(p.Key);
                    labelMap[p.Key] = p.Label;
                }
            }
            choices.Add(ChatCustomKeySentinel);
            labelMap[ChatCustomKeySentinel] = "自定义输入…";

            string normalized = currentValue ?? string.Empty;
            string matched = choices.FirstOrDefault(c => c != ChatCustomKeySentinel && string.Equals(c, normalized, StringComparison.OrdinalIgnoreCase));
            bool isCustom = !string.IsNullOrEmpty(normalized) && matched == null;
            string initial = isCustom ? ChatCustomKeySentinel : (matched ?? string.Empty);

            var customField = TextEditor(label + "（自定义）", normalized, onChanged);
            customField.style.display = isCustom ? DisplayStyle.Flex : DisplayStyle.None;

            var dropdown = new PopupField<string>(
                label, choices, initial,
                k => labelMap.TryGetValue(k, out var t) ? t : k,
                k => labelMap.TryGetValue(k, out var t) ? t : k);
            if (!string.IsNullOrEmpty(tooltip))
                dropdown.tooltip = tooltip;

            dropdown.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue == ChatCustomKeySentinel)
                {
                    customField.style.display = DisplayStyle.Flex;
                    customField.Focus();
                }
                else
                {
                    customField.style.display = DisplayStyle.None;
                    customField.SetValueWithoutNotify(evt.newValue);
                    onChanged(evt.newValue);
                }
            });

            host.Add(dropdown);
            host.Add(customField);
        }

        private static string MsgKindLabel(ChatMessageKind k) => k switch
        {
            ChatMessageKind.Stamp => "表情",
            ChatMessageKind.Image => "图片 / 照片",
            ChatMessageKind.SystemNotice => "系统灰字",
            ChatMessageKind.Attachment => "附件卡片",
            _ => "文字气泡"
        };

        private static string CondLabel(ChatConditionKind k) => k switch
        {
            ChatConditionKind.StatAtLeast => "数值 ≥",
            ChatConditionKind.StatAtMost => "数值 ≤",
            ChatConditionKind.FlagEquals => "Flag 等于",
            ChatConditionKind.FlagNotSet => "Flag 未设置",
            ChatConditionKind.ThreadCompleted => "剧情已完成",
            ChatConditionKind.ThreadNotCompleted => "剧情未完成",
            _ => k.ToString()
        };

        private static string EffectLabel(ChatEffectKind k) => k switch
        {
            ChatEffectKind.AddStat => "增减数值 (+/-)",
            ChatEffectKind.SetStat => "设置数值 (=)",
            ChatEffectKind.SetFlag => "写入 Flag",
            ChatEffectKind.UnlockStamp => "解锁表情",
            ChatEffectKind.EmitSignal => "发送外部信号",
            ChatEffectKind.SetContactOnline => "联系人上线",
            ChatEffectKind.SetContactOffline => "联系人下线",
            _ => k.ToString()
        };
    }
}
