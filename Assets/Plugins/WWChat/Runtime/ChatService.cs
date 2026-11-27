using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WWChat
{
    /// <summary>
    /// Pure C# multi-channel chat engine powering Direct & Group chats, unread red dots, auto-float sorting,
    /// timestamps, typing indicators, read receipts, message recall, 3-choice replies, stamp reactions, and full persistence.
    /// </summary>
    public sealed class ChatService
    {
        private readonly ChatDatabase _database;
        private readonly IChatExternalContext _external;
        private readonly IChatClock _clock;
        private readonly Dictionary<string, ChatChannelState> _channels = new Dictionary<string, ChatChannelState>(StringComparer.Ordinal);
        private readonly HashSet<string> _unlockedStampIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _threadCompletionCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _lastReactionByChannel = new Dictionary<string, string>(StringComparer.Ordinal);

        public float PlayerReadReceiptDelay { get; set; } = 0.45f;
        public ChatDatabase Database => _database;
        public string OpenChannelId { get; private set; }
        public ChatChannelState OpenChannelState => !string.IsNullOrEmpty(OpenChannelId) && _channels.TryGetValue(OpenChannelId, out var s) ? s : null;
        public int TotalUnreadCount
        {
            get
            {
                int total = 0;
                foreach (var state in _channels.Values)
                    total += state.UnreadCount;
                return total;
            }
        }

        public event Action ChannelsChanged;
        public event Action<ChatChannelState> ChannelUpdated;
        public event Action<ChatChannelState, ChatRuntimeMessage> MessageReceived;
        public event Action<ChatChannelState, AudioClip> SoundRequested;
        public event Action<ChatThread> ThreadCompleted;
        public event Action<ChatStamp> StampUnlocked;
        public event Action<string, string, ChatChannel> SignalEmitted;

        public ChatService(ChatDatabase database, IChatExternalContext externalContext = null, IChatClock clock = null)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _external = externalContext ?? new InMemoryChatContext();
            _clock = clock ?? new SystemChatClock();

            InitializeFromDatabase();
        }

        private void InitializeFromDatabase()
        {
            _channels.Clear();
            for (int i = 0; i < _database.Channels.Count; i++)
            {
                var ch = _database.Channels[i];
                if (ch != null && !string.IsNullOrWhiteSpace(ch.Id))
                    _channels[ch.Id] = new ChatChannelState(ch, i);
            }

            _unlockedStampIds.Clear();
            for (int i = 0; i < _database.Stamps.Count; i++)
            {
                var stamp = _database.Stamps[i];
                if (stamp != null && stamp.UnlockedByDefault && !string.IsNullOrWhiteSpace(stamp.Id))
                    _unlockedStampIds.Add(stamp.Id);
            }
        }

        /// <summary>
        /// Returns channels sorted with most recently active channel floating to the top.
        /// </summary>
        public List<ChatChannelState> GetOrderedChannels()
        {
            var list = new List<ChatChannelState>(_channels.Values);
            list.Sort((a, b) =>
            {
                int tickCmp = b.LastActivityTick.CompareTo(a.LastActivityTick);
                return tickCmp != 0 ? tickCmp : a.DatabaseOrderIndex.CompareTo(b.DatabaseOrderIndex);
            });
            return list;
        }

        public ChatChannelState GetChannelState(string channelId) =>
            !string.IsNullOrEmpty(channelId) && _channels.TryGetValue(channelId, out var state) ? state : null;

        public ChatChannelState GetChannelState(ChatChannel channel) =>
            channel != null ? GetChannelState(channel.Id) : null;

        public void OpenChannel(string channelId)
        {
            if (string.IsNullOrEmpty(channelId) || !_channels.TryGetValue(channelId, out var state))
                return;

            OpenChannelId = channelId;
            bool unreadCleared = state.UnreadCount > 0;
            state.UnreadCount = 0;

            ChannelsChanged?.Invoke();
            ChannelUpdated?.Invoke(state);
            if (unreadCleared)
                ChannelsChanged?.Invoke();
        }

        public void CloseOpenChannel()
        {
            if (string.IsNullOrEmpty(OpenChannelId))
                return;

            OpenChannelId = null;
            ChannelsChanged?.Invoke();
        }

        public IReadOnlyList<ChatStamp> GetUnlockedStamps()
        {
            var list = new List<ChatStamp>();
            for (int i = 0; i < _database.Stamps.Count; i++)
            {
                var stamp = _database.Stamps[i];
                if (stamp != null && _unlockedStampIds.Contains(stamp.Id))
                    list.Add(stamp);
            }
            return list;
        }

        public bool IsStampUnlocked(ChatStamp stamp) =>
            stamp != null && _unlockedStampIds.Contains(stamp.Id);

        public void UnlockStamp(ChatStamp stamp)
        {
            if (stamp == null || string.IsNullOrWhiteSpace(stamp.Id))
                return;
            if (_unlockedStampIds.Add(stamp.Id))
            {
                StampUnlocked?.Invoke(stamp);
                ChannelsChanged?.Invoke();
            }
        }

        public int GetThreadCompletionCount(string threadId) =>
            !string.IsNullOrWhiteSpace(threadId) && _threadCompletionCounts.TryGetValue(threadId, out int count) ? count : 0;

        /// <summary>
        /// Checks all AutoDeliverWhenEligible threads and launches the highest-priority eligible one per idle channel.
        /// </summary>
        public int CheckAutoDeliverThreads()
        {
            int started = 0;
            var bestByChannel = new Dictionary<string, ChatThread>(StringComparer.Ordinal);

            for (int i = 0; i < _database.Threads.Count; i++)
            {
                var thread = _database.Threads[i];
                if (thread == null || !thread.AutoDeliverWhenEligible || thread.Channel == null)
                    continue;

                var state = GetChannelState(thread.Channel);
                if (state == null || state.HasActiveThread || state.IsBusySending)
                    continue;

                if (!CanStartThread(thread))
                    continue;

                if (!bestByChannel.TryGetValue(thread.Channel.Id, out var existing) || thread.Priority > existing.Priority)
                    bestByChannel[thread.Channel.Id] = thread;
            }

            foreach (var kvp in bestByChannel)
            {
                if (TryStartThread(kvp.Value))
                    started++;
            }

            return started;
        }

        public bool TryStartThread(string threadId, bool force = false) =>
            TryStartThread(_database.FindThreadById(threadId), force);

        public bool TryStartThread(ChatThread thread, bool force = false)
        {
            if (thread == null || thread.Channel == null || thread.Blocks.Count == 0)
                return false;

            var state = GetChannelState(thread.Channel);
            if (state == null)
                return false;

            if (!force && (state.HasActiveThread || !CanStartThread(thread)))
                return false;

            state.DeliveryQueue.Clear();
            state.HasCurrentDelivery = false;
            state.TypingContact = null;
            state.WaitMode = ChatWaitMode.None;
            state.MutableActiveChoices.Clear();
            state.MutableAllowedStamps.Clear();
            state.PendingChainThreadId = null;

            state.ActiveThread = thread;
            EnterBlock(state, thread.FindBlock(null));
            return true;
        }

        public bool SubmitChoice(string channelId, string choiceOptionId)
        {
            var state = GetChannelState(channelId);
            if (state == null || state.WaitMode != ChatWaitMode.WaitingForChoice || state.ActiveBlock == null)
                return false;

            ChatChoiceOption chosen = null;
            for (int i = 0; i < state.MutableActiveChoices.Count; i++)
            {
                if (state.MutableActiveChoices[i].Id == choiceOptionId)
                {
                    chosen = state.MutableActiveChoices[i];
                    break;
                }
            }

            if (chosen == null)
                return false;

            state.WaitMode = ChatWaitMode.None;
            state.WaitTimeoutRemaining = 0f;
            state.MutableActiveChoices.Clear();

            var player = _database.PlayerContact;
            if (chosen.SendStamp != null)
            {
                AppendRuntimeMessage(state, ChatMessageKind.Stamp, player, true, string.Empty,
                    string.Empty, chosen.SendStamp, null, 0f, null, null);
            }
            if (!string.IsNullOrWhiteSpace(chosen.EffectiveSendText))
            {
                AppendRuntimeMessage(state, ChatMessageKind.Text, player, true, string.Empty,
                    chosen.EffectiveSendText, null, null, 0f, null, null);
            }

            ApplyEffects(chosen.Effects, state.Channel);

            if (!string.IsNullOrWhiteSpace(chosen.TargetBlockId))
                EnterBlock(state, state.ActiveThread?.FindBlock(chosen.TargetBlockId));
            else
                FinishActiveThread(state);

            return true;
        }

        public bool SubmitStamp(string channelId, ChatStamp stamp)
        {
            var state = GetChannelState(channelId);
            if (state == null || stamp == null || !IsStampUnlocked(stamp))
                return false;

            // Case 1: Thread is explicitly waiting for a stamp reply
            if (state.WaitMode == ChatWaitMode.WaitingForStamp && state.ActiveBlock != null)
            {
                if (state.MutableAllowedStamps.Count > 0 && !state.MutableAllowedStamps.Contains(stamp))
                    return false;

                state.WaitMode = ChatWaitMode.None;
                state.WaitTimeoutRemaining = 0f;
                state.MutableAllowedStamps.Clear();

                AppendRuntimeMessage(state, ChatMessageKind.Stamp, _database.PlayerContact, true, string.Empty,
                    string.Empty, stamp, null, 0f, null, null);

                var route = MatchStampRoute(state.ActiveBlock.StampRoutes, stamp);
                if (route != null)
                {
                    ApplyEffects(route.Effects, state.Channel);
                    if (!string.IsNullOrWhiteSpace(route.TargetBlockId))
                        EnterBlock(state, state.ActiveThread?.FindBlock(route.TargetBlockId));
                    else
                        FinishActiveThread(state);
                }
                else
                {
                    FinishActiveThread(state);
                }
                return true;
            }

            // Case 2: Channel is idle — Minamisan-style player-initiated stamp reaction!
            if (state.HasActiveThread || state.IsBusySending || !state.Channel.AllowFreeStamp)
                return false;

            AppendRuntimeMessage(state, ChatMessageKind.Stamp, _database.PlayerContact, true, string.Empty,
                string.Empty, stamp, null, 0f, null, null);

            var reaction = PickFreeReaction(state.Channel, stamp);
            if (reaction != null)
            {
                _lastReactionByChannel[state.Channel.Id] = reaction.Id;
                state.PendingChainThreadId = reaction.TriggerThreadId;
                ApplyEffects(reaction.Effects, state.Channel);

                if (reaction.Replies != null && reaction.Replies.Count > 0)
                {
                    for (int i = 0; i < reaction.Replies.Count; i++)
                    {
                        bool isLast = i == reaction.Replies.Count - 1;
                        state.DeliveryQueue.Enqueue(new ChatQueuedDelivery
                        {
                            Node = reaction.Replies[i],
                            IsBlockFinal = false,
                            OnAfterDelivered = isLast ? () => TryRunPendingChainThread(state) : null
                        });
                    }
                    PumpDeliveryQueue(state);
                }
                else
                {
                    TryRunPendingChainThread(state);
                }
            }

            return true;
        }

        /// <summary>
        /// Must be called each frame (or on an Editor timer during live preview) with unscaled delta seconds.
        /// </summary>
        public void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
                return;

            foreach (var state in _channels.Values)
            {
                bool dirty = false;

                // 1. Pending read receipts ("已读")
                for (int i = state.PendingReads.Count - 1; i >= 0; i--)
                {
                    var pr = state.PendingReads[i];
                    pr.RemainingSeconds -= deltaSeconds;
                    if (pr.RemainingSeconds <= 0f)
                    {
                        pr.Message.IsRead = true;
                        state.PendingReads.RemoveAt(i);
                        dirty = true;
                    }
                    else
                    {
                        state.PendingReads[i] = pr;
                    }
                }

                // 2. Pending message recalls ("撤回")
                for (int i = state.PendingRecalls.Count - 1; i >= 0; i--)
                {
                    var rec = state.PendingRecalls[i];
                    rec.RemainingSeconds -= deltaSeconds;
                    if (rec.RemainingSeconds <= 0f)
                    {
                        rec.Message.IsRecalled = true;
                        state.PendingRecalls.RemoveAt(i);
                        dirty = true;
                    }
                    else
                    {
                        state.PendingRecalls[i] = rec;
                    }
                }

                // 3. Scheduled outgoing message delivery
                if (state.HasCurrentDelivery)
                {
                    state.DeliveryTimer -= deltaSeconds;
                    if (state.DeliveryTimer <= 0f)
                    {
                        DeliverCurrent(state);
                        dirty = false; // DeliverCurrent already notified listeners
                    }
                }

                // 4. Ignored / timeout branch while waiting for player reply
                if (state.WaitMode != ChatWaitMode.None && state.ActiveBlock != null && state.ActiveBlock.TimeoutSeconds > 0f)
                {
                    state.WaitTimeoutRemaining -= deltaSeconds;
                    if (state.WaitTimeoutRemaining <= 0f)
                    {
                        string timeoutTarget = state.ActiveBlock.TimeoutBlockId;
                        state.WaitMode = ChatWaitMode.None;
                        state.MutableActiveChoices.Clear();
                        state.MutableAllowedStamps.Clear();
                        if (!string.IsNullOrWhiteSpace(timeoutTarget))
                            EnterBlock(state, state.ActiveThread?.FindBlock(timeoutTarget));
                        else
                            FinishActiveThread(state);
                        dirty = false;
                    }
                }

                if (dirty)
                {
                    ChannelUpdated?.Invoke(state);
                    ChannelsChanged?.Invoke();
                }
            }
        }

        public ChatSaveData CaptureState()
        {
            var save = new ChatSaveData
            {
                UnlockedStampIds = _unlockedStampIds.ToList()
            };

            foreach (var kvp in _threadCompletionCounts)
            {
                save.ThreadProgress.Add(new ChatThreadProgressRecord
                {
                    ThreadId = kvp.Key,
                    Count = kvp.Value
                });
            }

            foreach (var state in _channels.Values)
            {
                var chSave = new ChatChannelSaveData
                {
                    ChannelId = state.Channel.Id,
                    UnreadCount = state.UnreadCount,
                    LastActivityTick = state.LastActivityTick,
                    LastTimestampText = state.LastTimestampText
                };

                for (int i = 0; i < state.MutableMessages.Count; i++)
                {
                    var m = state.MutableMessages[i];
                    chSave.Messages.Add(new ChatMessageSaveData
                    {
                        MessageId = m.MessageId,
                        Kind = (int)m.Kind,
                        SenderId = m.Sender ? m.Sender.Id : string.Empty,
                        IsFromPlayer = m.IsFromPlayer,
                        AvatarVariantKey = m.AvatarVariantKey,
                        Text = m.Text,
                        StampId = m.Stamp ? m.Stamp.Id : string.Empty,
                        TimestampText = m.TimestampText,
                        OrderTick = m.OrderTick,
                        IsRead = m.IsRead,
                        IsRecalled = m.IsRecalled,
                        RecallNotice = m.RecallNotice
                    });
                }

                save.Channels.Add(chSave);
            }

            return save;
        }

        public void RestoreState(ChatSaveData save)
        {
            InitializeFromDatabase();
            _threadCompletionCounts.Clear();
            _lastReactionByChannel.Clear();
            OpenChannelId = null;

            if (save != null)
            {
                if (save.UnlockedStampIds != null)
                {
                    foreach (string id in save.UnlockedStampIds)
                    {
                        if (!string.IsNullOrWhiteSpace(id))
                            _unlockedStampIds.Add(id);
                    }
                }

                if (save.ThreadProgress != null)
                {
                    foreach (var rec in save.ThreadProgress)
                    {
                        if (rec != null && !string.IsNullOrWhiteSpace(rec.ThreadId) && rec.Count > 0)
                            _threadCompletionCounts[rec.ThreadId] = rec.Count;
                    }
                }

                if (save.Channels != null)
                {
                    foreach (var chSave in save.Channels)
                    {
                        if (chSave == null || !_channels.TryGetValue(chSave.ChannelId ?? string.Empty, out var state))
                            continue;

                        state.UnreadCount = Mathf.Max(0, chSave.UnreadCount);
                        state.LastActivityTick = chSave.LastActivityTick;
                        state.LastTimestampText = chSave.LastTimestampText ?? string.Empty;
                        state.MutableMessages.Clear();

                        if (chSave.Messages != null)
                        {
                            foreach (var ms in chSave.Messages)
                            {
                                if (ms == null) continue;
                                var sender = _database.FindContactById(ms.SenderId);
                                var stamp = _database.FindStampById(ms.StampId);
                                state.MutableMessages.Add(new ChatRuntimeMessage(
                                    ms.MessageId,
                                    (ChatMessageKind)ms.Kind,
                                    sender,
                                    ms.IsFromPlayer,
                                    ms.AvatarVariantKey,
                                    ms.Text,
                                    stamp,
                                    null,
                                    ms.TimestampText,
                                    ms.OrderTick,
                                    ms.IsRead,
                                    ms.IsRecalled,
                                    ms.RecallNotice));
                            }
                        }
                    }
                }
            }

            ChannelsChanged?.Invoke();
        }

        private void EnterBlock(ChatChannelState state, ChatBlock block)
        {
            if (block == null)
            {
                FinishActiveThread(state);
                return;
            }

            state.ActiveBlock = block;
            state.WaitMode = ChatWaitMode.None;
            state.MutableActiveChoices.Clear();
            state.MutableAllowedStamps.Clear();

            if (block.Messages == null || block.Messages.Count == 0)
            {
                ResolveBlockEnding(state, block);
                return;
            }

            for (int i = 0; i < block.Messages.Count; i++)
            {
                state.DeliveryQueue.Enqueue(new ChatQueuedDelivery
                {
                    Node = block.Messages[i],
                    IsBlockFinal = i == block.Messages.Count - 1
                });
            }

            PumpDeliveryQueue(state);
        }

        private void PumpDeliveryQueue(ChatChannelState state)
        {
            if (state.HasCurrentDelivery || state.DeliveryQueue.Count == 0)
                return;

            var next = state.DeliveryQueue.Dequeue();
            state.CurrentDelivery = next;
            state.HasCurrentDelivery = true;
            state.DeliveryTimer = next.Node != null ? next.Node.DelaySeconds : 0f;

            var sender = ResolveSender(state.Channel, next.Node);
            // Only Direct (1-on-1) chats show "typing..." — Group chats never show typing indicators.
            bool showTyping = next.Node != null &&
                              next.Node.ShowTypingIndicator &&
                              state.Channel != null &&
                              state.Channel.Kind == ChatChannelKind.Direct &&
                              next.Node.Kind != ChatMessageKind.SystemNotice &&
                              (sender == null || !sender.IsPlayer) &&
                              state.DeliveryTimer > 0.02f;

            state.TypingContact = showTyping ? sender : null;

            if (state.DeliveryTimer <= 0.001f)
            {
                DeliverCurrent(state);
            }
            else if (showTyping && string.Equals(OpenChannelId, state.Channel.Id, StringComparison.Ordinal))
            {
                ChannelUpdated?.Invoke(state);
            }
        }

        private void DeliverCurrent(ChatChannelState state)
        {
            var delivery = state.CurrentDelivery;
            state.HasCurrentDelivery = false;
            state.TypingContact = null;

            var node = delivery.Node;
            if (node != null)
            {
                var sender = ResolveSender(state.Channel, node);
                bool isPlayer = sender != null && sender.IsPlayer && node.Kind != ChatMessageKind.SystemNotice;
                AppendRuntimeMessage(
                    state,
                    node.Kind,
                    sender,
                    isPlayer,
                    node.AvatarVariantKey,
                    node.Text,
                    node.Stamp,
                    node.Image,
                    node.RecallAfterSeconds,
                    node.RecallNotice,
                    node.SoundEffect);

                ApplyEffects(node.Effects, state.Channel);
            }

            delivery.OnAfterDelivered?.Invoke();

            if (state.DeliveryQueue.Count > 0)
            {
                PumpDeliveryQueue(state);
            }
            else if (delivery.IsBlockFinal && state.ActiveBlock != null)
            {
                ResolveBlockEnding(state, state.ActiveBlock);
            }
        }

        private void ResolveBlockEnding(ChatChannelState state, ChatBlock block)
        {
            switch (block.EndingKind)
            {
                case ChatBlockEndingKind.JumpToBlock:
                    EnterBlock(state, state.ActiveThread?.FindBlock(block.NextBlockId));
                    break;

                case ChatBlockEndingKind.JumpToThread:
                    string nextThreadId = block.NextThreadId;
                    FinishActiveThread(state);
                    if (!string.IsNullOrWhiteSpace(nextThreadId))
                        TryStartThread(nextThreadId, force: true);
                    break;

                case ChatBlockEndingKind.WaitForChoice:
                    state.MutableActiveChoices.Clear();
                    if (block.Choices != null)
                    {
                        for (int i = 0; i < block.Choices.Count; i++)
                        {
                            var opt = block.Choices[i];
                            if (opt != null && EvaluateConditions(opt.Conditions))
                                state.MutableActiveChoices.Add(opt);
                        }
                    }

                    if (state.MutableActiveChoices.Count == 0)
                    {
                        FinishActiveThread(state);
                    }
                    else
                    {
                        state.WaitMode = ChatWaitMode.WaitingForChoice;
                        state.WaitTimeoutRemaining = block.TimeoutSeconds;
                        ChannelUpdated?.Invoke(state);
                        ChannelsChanged?.Invoke();
                    }
                    break;

                case ChatBlockEndingKind.WaitForStamp:
                    state.MutableAllowedStamps.Clear();
                    if (block.AllowedStamps != null)
                    {
                        for (int i = 0; i < block.AllowedStamps.Count; i++)
                        {
                            var s = block.AllowedStamps[i];
                            if (s != null && IsStampUnlocked(s))
                                state.MutableAllowedStamps.Add(s);
                        }
                    }
                    state.WaitMode = ChatWaitMode.WaitingForStamp;
                    state.WaitTimeoutRemaining = block.TimeoutSeconds;
                    ChannelUpdated?.Invoke(state);
                    ChannelsChanged?.Invoke();
                    break;

                default:
                    FinishActiveThread(state);
                    break;
            }
        }

        private void FinishActiveThread(ChatChannelState state)
        {
            var finished = state.ActiveThread;
            state.ActiveThread = null;
            state.ActiveBlock = null;
            state.WaitMode = ChatWaitMode.None;
            state.WaitTimeoutRemaining = 0f;
            state.MutableActiveChoices.Clear();
            state.MutableAllowedStamps.Clear();

            if (finished != null && !string.IsNullOrWhiteSpace(finished.Id))
            {
                _threadCompletionCounts[finished.Id] = GetThreadCompletionCount(finished.Id) + 1;
                ThreadCompleted?.Invoke(finished);
            }

            ChannelUpdated?.Invoke(state);
            ChannelsChanged?.Invoke();
        }

        private void TryRunPendingChainThread(ChatChannelState state)
        {
            if (string.IsNullOrWhiteSpace(state.PendingChainThreadId))
                return;

            string targetId = state.PendingChainThreadId;
            state.PendingChainThreadId = null;
            TryStartThread(targetId, force: false);
        }

        private void AppendRuntimeMessage(
            ChatChannelState state,
            ChatMessageKind kind,
            ChatContact sender,
            bool isFromPlayer,
            string avatarVariantKey,
            string text,
            ChatStamp stamp,
            Sprite image,
            float recallAfterSeconds,
            string recallNotice,
            AudioClip sfx)
        {
            long tick = _clock.GetOrderTick();
            string ts = _clock.FormatNow();
            bool initiallyRead = !isFromPlayer || PlayerReadReceiptDelay <= 0.001f;

            var msg = new ChatRuntimeMessage(
                Guid.NewGuid().ToString("N"),
                kind,
                sender,
                isFromPlayer,
                avatarVariantKey,
                text,
                stamp,
                image,
                ts,
                tick,
                initiallyRead,
                false,
                recallNotice);

            state.MutableMessages.Add(msg);

            // Only real chat messages (not system notices) update channel activity order & timestamp.
            // Incoming unread red-dot increment and floating to top happen atomically on message delivery.
            if (kind != ChatMessageKind.SystemNotice)
            {
                state.LastActivityTick = tick;
                state.LastTimestampText = ts;
            }

            if (isFromPlayer && !initiallyRead)
            {
                state.PendingReads.Add(new ChatPendingRead
                {
                    Message = msg,
                    RemainingSeconds = PlayerReadReceiptDelay
                });
            }

            if (recallAfterSeconds > 0.01f)
            {
                state.PendingRecalls.Add(new ChatPendingRecall
                {
                    Message = msg,
                    RemainingSeconds = recallAfterSeconds
                });
            }

            bool isIncomingUnread = !isFromPlayer &&
                                    kind != ChatMessageKind.SystemNotice &&
                                    !string.Equals(OpenChannelId, state.Channel.Id, StringComparison.Ordinal);
            if (isIncomingUnread)
                state.UnreadCount++;

            if (sfx != null)
                SoundRequested?.Invoke(state, sfx);

            MessageReceived?.Invoke(state, msg);
            ChannelUpdated?.Invoke(state);
            ChannelsChanged?.Invoke();
        }

        private ChatContact ResolveSender(ChatChannel channel, ChatMessageNode node)
        {
            if (node == null || node.Kind == ChatMessageKind.SystemNotice)
                return null;
            if (node.Sender != null)
                return node.Sender;
            return channel != null ? channel.PrimaryContact : null;
        }

        private bool CanStartThread(ChatThread thread)
        {
            if (thread == null || thread.Blocks.Count == 0)
                return false;

            if (thread.PlayLimit > 0 && GetThreadCompletionCount(thread.Id) >= thread.PlayLimit)
                return false;

            return EvaluateConditions(thread.Conditions);
        }

        private bool EvaluateConditions(IReadOnlyList<ChatCondition> conditions)
        {
            if (conditions == null || conditions.Count == 0)
                return true;

            for (int i = 0; i < conditions.Count; i++)
            {
                var c = conditions[i];
                if (c == null) continue;

                bool ok = c.Kind switch
                {
                    ChatConditionKind.StatAtLeast => _external.GetStat(c.Key) >= c.IntValue,
                    ChatConditionKind.StatAtMost => _external.GetStat(c.Key) <= c.IntValue,
                    ChatConditionKind.FlagEquals => _external.MatchesFlag(c.Key, c.StringValue),
                    ChatConditionKind.FlagNotSet => !_external.HasFlag(c.Key),
                    ChatConditionKind.ThreadCompleted => GetThreadCompletionCount(c.Key) > 0,
                    ChatConditionKind.ThreadNotCompleted => GetThreadCompletionCount(c.Key) == 0,
                    _ => true
                };

                if (!ok)
                    return false;
            }

            return true;
        }

        private void ApplyEffects(IReadOnlyList<ChatEffect> effects, ChatChannel channel)
        {
            if (effects == null || effects.Count == 0)
                return;

            for (int i = 0; i < effects.Count; i++)
            {
                var e = effects[i];
                if (e == null) continue;

                switch (e.Kind)
                {
                    case ChatEffectKind.AddStat:
                        _external.AddStat(e.Key, e.IntValue);
                        break;
                    case ChatEffectKind.SetStat:
                        _external.SetStat(e.Key, e.IntValue);
                        break;
                    case ChatEffectKind.SetFlag:
                        _external.SetFlag(e.Key, e.StringValue);
                        break;
                    case ChatEffectKind.UnlockStamp:
                        UnlockStamp(e.Stamp);
                        break;
                    case ChatEffectKind.EmitSignal:
                        _external.OnSignal(e.Key, e.StringValue, channel);
                        SignalEmitted?.Invoke(e.Key, e.StringValue, channel);
                        break;
                }
            }
        }

        private static ChatStampRoute MatchStampRoute(IReadOnlyList<ChatStampRoute> routes, ChatStamp sent)
        {
            if (routes == null || sent == null)
                return null;

            ChatStampRoute categoryMatch = null;
            ChatStampRoute fallbackMatch = null;

            for (int i = 0; i < routes.Count; i++)
            {
                var r = routes[i];
                if (r == null || !r.Matches(sent))
                    continue;

                if (r.MatchMode == ChatStampMatchMode.SpecificStamp)
                    return r;
                if (r.MatchMode == ChatStampMatchMode.CategoryTag && categoryMatch == null)
                    categoryMatch = r;
                else if (r.MatchMode == ChatStampMatchMode.AnyFallback && fallbackMatch == null)
                    fallbackMatch = r;
            }

            return categoryMatch ?? fallbackMatch;
        }

        private ChatReaction PickFreeReaction(ChatChannel channel, ChatStamp sent)
        {
            var candidates = new List<ChatReaction>();
            int bestSpecRank = -1;
            int bestPriority = int.MinValue;

            for (int i = 0; i < _database.Reactions.Count; i++)
            {
                var r = _database.Reactions[i];
                if (r == null || r.Channel != channel || !r.MatchesStamp(sent) || !EvaluateConditions(r.Conditions))
                    continue;

                int specRank = r.MatchMode switch
                {
                    ChatStampMatchMode.SpecificStamp => 2,
                    ChatStampMatchMode.CategoryTag => 1,
                    _ => 0
                };

                if (r.Priority > bestPriority || (r.Priority == bestPriority && specRank > bestSpecRank))
                {
                    candidates.Clear();
                    candidates.Add(r);
                    bestPriority = r.Priority;
                    bestSpecRank = specRank;
                }
                else if (r.Priority == bestPriority && specRank == bestSpecRank)
                {
                    candidates.Add(r);
                }
            }

            if (candidates.Count == 0)
                return null;
            if (candidates.Count == 1)
                return candidates[0];

            _lastReactionByChannel.TryGetValue(channel.Id, out string lastId);
            var pool = new List<ChatReaction>(candidates.Count);
            if (!string.IsNullOrEmpty(lastId))
            {
                foreach (var c in candidates)
                {
                    if (c.Id == lastId && c.AvoidImmediateRepeat)
                        continue;
                    pool.Add(c);
                }
            }

            if (pool.Count == 0)
                pool.AddRange(candidates);

            double totalWeight = 0;
            for (int i = 0; i < pool.Count; i++)
                totalWeight += pool[i].Weight;

            double roll = UnityEngine.Random.value * totalWeight;
            for (int i = 0; i < pool.Count; i++)
            {
                roll -= pool[i].Weight;
                if (roll < 0)
                    return pool[i];
            }

            return pool[pool.Count - 1];
        }
    }
}
