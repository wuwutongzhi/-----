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
    public sealed partial class ChatService
    {
        private readonly ChatDatabase _database;
        private readonly IChatExternalContext _external;
        private readonly IChatClock _clock;
        private readonly Dictionary<string, ChatChannelState> _channels = new Dictionary<string, ChatChannelState>(StringComparer.Ordinal);
        private readonly HashSet<string> _unlockedChannelIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _offlineContactIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _unlockedStampIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _threadCompletionCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _lastReactionByChannel = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _autoDeliveredWhileEligible = new HashSet<string>(StringComparer.Ordinal);
        private readonly ChatThread[] _autoDeliverThreads;
        private float _autoDeliverTimer;

        public float PlayerReadReceiptDelay { get; set; } = 0.45f;
        public float AutoDeliverCheckInterval { get; set; }
        /// <summary>
        /// Max retained messages per channel (FIFO). Keeps memory and save files bounded. Set &lt;= 0 for unlimited.
        /// </summary>
        public int MaxMessagesPerChannel { get; set; } = 300;
        /// <summary>
        /// When true, the player may send any unlocked stamp at any time (even while a thread is running, NPCs are typing,
        /// or a choice is pending, or the channel disallows free stamps). Such "casual" stamps are appended to the chat
        /// without advancing the story. Explicit WaitForStamp blocks still route stamps as authored.
        /// </summary>
        public bool AllowStampAnytime { get; set; }

        /// <summary>True when <see cref="SubmitStamp"/> would currently accept a stamp for this channel.</summary>
        public bool CanSubmitStamp(ChatChannelState state)
        {
            if (state == null || !IsChannelAvailable(state.Channel)) return false;
            if (state.WaitMode == ChatWaitMode.WaitingForStamp) return true;
            if (AllowStampAnytime) return true;
            return !state.HasActiveThread && !state.IsBusySending && state.Channel.AllowFreeStamp;
        }
        /// <summary>
        /// Optional pluggable audio player so hosts can route message CueIds/AudioClips through WWAudio.
        /// </summary>
        public IChatAudioPlayer AudioPlayer { get; set; }
        /// <summary>
        /// Optional pluggable text localizer. When null, authored text is used directly.
        /// </summary>
        public IChatTextLocalizer Localizer { get; set; }
        public ChatDatabase Database => _database;
        public string OpenChannelId { get; private set; }
        public ChatChannelState OpenChannelState => !string.IsNullOrEmpty(OpenChannelId) && _channels.TryGetValue(OpenChannelId, out var s) ? s : null;
        public int TotalUnreadCount
        {
            get
            {
                int total = 0;
                foreach (var state in _channels.Values)
                    if (_unlockedChannelIds.Contains(state.Channel.Id))
                        total += state.UnreadCount;
                return total;
            }
        }

        public event Action ChannelsChanged;
        public event Action<ChatChannelState> ChannelUpdated;
        public event Action<ChatChannelState, ChatRuntimeMessage> MessageReceived;
        public event Action<ChatChannelState, ChatRuntimeMessage> MessageUpdated;
        public event Action<ChatChannelState, AudioClip> SoundRequested;
        public event Action<ChatChannelState, string, AudioClip> SoundCueRequested;
        public event Action<ChatThread> ThreadCompleted;
        public event Action<ChatStamp> StampUnlocked;
        public event Action<ChatChannel> ChannelAdded;
        public event Action<string, string, ChatChannel> SignalEmitted;
        public event Action StateChanged;

        public ChatService(
            ChatDatabase database,
            IChatExternalContext externalContext = null,
            IChatClock clock = null,
            IChatTextLocalizer localizer = null)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _external = externalContext ?? new InMemoryChatContext();
            _clock = clock ?? new SystemChatClock();
            Localizer = localizer;
            _autoDeliverThreads = _database.Threads.Where(thread => thread != null && thread.AutoDeliverWhenEligible).ToArray();

            InitializeFromDatabase();
        }

        public string ResolveText(string key, string fallbackText)
        {
            if (Localizer == null || string.IsNullOrEmpty(key))
                return fallbackText ?? string.Empty;
            string resolved = Localizer.Resolve(key, fallbackText);
            return resolved ?? fallbackText ?? string.Empty;
        }

        public string ResolveContactName(ChatContact contact) =>
            contact != null ? ResolveText(ChatLocalizationKeys.ContactName(contact), contact.DisplayName) : string.Empty;

        public string ResolveChannelTitle(ChatChannel channel) =>
            channel != null ? ResolveText(ChatLocalizationKeys.ChannelTitle(channel), channel.DisplayTitle) : string.Empty;

        public string ResolveStampLabel(ChatStamp stamp) =>
            stamp != null ? ResolveText(ChatLocalizationKeys.StampLabel(stamp), stamp.Label) : string.Empty;

        public string ResolveChoiceLabel(ChatChannelState state, ChatChoiceOption option)
        {
            if (option == null) return string.Empty;
            string key = state != null && state.ActiveThread != null && state.ActiveBlock != null
                ? ChatLocalizationKeys.ChoiceButton(state.ActiveThread.Id, state.ActiveBlock.Id, option.Id)
                : string.Empty;
            return ResolveText(key, option.ButtonLabel);
        }

        /// <summary>
        /// Re-resolves stored history message texts using the current Localizer (call after switching game language).
        /// </summary>
        public void RefreshLocalizedTexts()
        {
            foreach (var state in _channels.Values)
            {
                bool anyChanged = false;
                for (int i = 0; i < state.MutableMessages.Count; i++)
                {
                    var msg = state.MutableMessages[i];
                    var node = FindMessageNode(msg.Source);
                    if (node != null)
                    {
                        string key = ResolveSourceKey(msg.Source);
                        string newText = ResolveText(key, node.Text);
                        string newRecall = ResolveText(ChatLocalizationKeys.RecallNotice(msg.Source), node.RecallNotice);
                        if (!string.Equals(msg.Text, newText, StringComparison.Ordinal) ||
                            !string.Equals(msg.RecallNotice, newRecall, StringComparison.Ordinal))
                        {
                            msg.Text = newText;
                            msg.RecallNotice = newRecall;
                            MessageUpdated?.Invoke(state, msg);
                            anyChanged = true;
                        }
                    }
                    else if (!string.IsNullOrEmpty(msg.LocalizationKey))
                    {
                        string newText = ResolveText(msg.LocalizationKey, msg.Text);
                        if (!string.Equals(msg.Text, newText, StringComparison.Ordinal))
                        {
                            msg.Text = newText;
                            MessageUpdated?.Invoke(state, msg);
                            anyChanged = true;
                        }
                    }
                }
                if (anyChanged)
                    ChannelUpdated?.Invoke(state);
            }
            ChannelsChanged?.Invoke();
        }

        /// <summary>
        /// Clears visible chat history for a channel (e.g. at the start of a new in-game day/chapter)
        /// while preserving unlocked stamps and thread completion progress.
        /// </summary>
        public void ClearChannelHistory(string channelId, bool keepActiveThread = false)
        {
            var state = GetChannelState(channelId);
            if (state == null) return;

            state.MutableMessages.Clear();
            state.PendingReads.Clear();
            state.PendingRecalls.Clear();
            state.UnreadCount = 0;

            if (!keepActiveThread)
            {
                state.DeliveryQueue.Clear();
                state.HasCurrentDelivery = false;
                state.TypingContact = null;
                state.ActiveThread = null;
                state.ActiveBlock = null;
                state.WaitMode = ChatWaitMode.None;
                state.WaitTimeoutRemaining = 0f;
                state.MutableActiveChoices.Clear();
                state.MutableAllowedStamps.Clear();
                state.PendingChainThreadId = null;
            }

            ChannelUpdated?.Invoke(state);
            ChannelsChanged?.Invoke();
            StateChanged?.Invoke();
        }

        public void ClearAllHistory(bool keepActiveThreads = false)
        {
            foreach (var channelId in _channels.Keys)
                ClearChannelHistory(channelId, keepActiveThreads);
        }

        private void InitializeFromDatabase()
        {
            _channels.Clear();
            _unlockedChannelIds.Clear();
            for (int i = 0; i < _database.Channels.Count; i++)
            {
                var ch = _database.Channels[i];
                if (ch != null && !string.IsNullOrWhiteSpace(ch.Id))
                {
                    _channels[ch.Id] = new ChatChannelState(ch, i);
                    if (ch.UnlockedByDefault)
                        _unlockedChannelIds.Add(ch.Id);
                }
            }

            _unlockedStampIds.Clear();
            for (int i = 0; i < _database.Stamps.Count; i++)
            {
                var stamp = _database.Stamps[i];
                if (stamp != null && stamp.UnlockedByDefault && !string.IsNullOrWhiteSpace(stamp.Id))
                    _unlockedStampIds.Add(stamp.Id);
            }
        }

        public bool IsChannelUnlocked(ChatChannel channel) =>
            channel != null && !string.IsNullOrWhiteSpace(channel.Id) && _unlockedChannelIds.Contains(channel.Id);

        public bool IsChannelUnlocked(string channelId) =>
            !string.IsNullOrWhiteSpace(channelId) && _unlockedChannelIds.Contains(channelId);

        public bool IsContactOnline(string contactId) => !_offlineContactIds.Contains(contactId);

        public bool IsChannelAvailable(ChatChannel channel) =>
            channel.Kind != ChatChannelKind.Direct ||
            channel.PrimaryContact == null ||
            IsContactOnline(channel.PrimaryContact.Id);

        /// <summary>Changes an NPC's availability for private chats from a game or story event.</summary>
        public void SetContactOnline(string contactId, bool online)
        {
            var contact = _database.FindContactById(contactId);
            if (contact == null || contact.IsPlayer)
                return;

            bool changed = online ? _offlineContactIds.Remove(contactId) : _offlineContactIds.Add(contactId);
            if (!changed)
                return;

            ChannelsChanged?.Invoke();
            StateChanged?.Invoke();
        }

        public ChatChannel FindDirectChannelByAccountNumber(string accountNumber)
        {
            string number = accountNumber?.Trim();
            if (string.IsNullOrEmpty(number))
                return null;

            foreach (var channel in _database.Channels)
            {
                if (channel == null || channel.Kind != ChatChannelKind.Direct ||
                    string.IsNullOrWhiteSpace(channel.Id) || channel.PrimaryContact == null ||
                    channel.PrimaryContact.IsPlayer)
                    continue;

                if (string.Equals(channel.PrimaryContact.AccountNumber, number, StringComparison.Ordinal))
                    return channel;
            }

            return null;
        }

        /// <summary>
        /// Searches all channels in the database by name, primary contact name, bio, or ID (for Search & Add Friend).
        /// </summary>
        public List<ChatChannel> SearchChannels(string query, bool includeAlreadyAdded = true)
        {
            var results = new List<ChatChannel>();
            string q = query?.Trim() ?? string.Empty;
            for (int i = 0; i < _database.Channels.Count; i++)
            {
                var ch = _database.Channels[i];
                if (ch == null || string.IsNullOrWhiteSpace(ch.Id)) continue;
                if (!includeAlreadyAdded && IsChannelUnlocked(ch)) continue;

                if (string.IsNullOrEmpty(q))
                {
                    results.Add(ch);
                    continue;
                }

                string title = ResolveChannelTitle(ch);
                string contactName = ch.PrimaryContact != null ? ResolveContactName(ch.PrimaryContact) : string.Empty;
                string bio = ch.PrimaryContact != null ? (ch.PrimaryContact.Bio ?? string.Empty) : string.Empty;

                if (title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    contactName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bio.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ch.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    results.Add(ch);
                }
            }
            return results;
        }

        /// <summary>
        /// Adds a friend/channel to the active CHATS list (returns true if newly added).
        /// </summary>
        public bool TryAddChannel(ChatChannel channel)
        {
            if (channel == null || string.IsNullOrWhiteSpace(channel.Id) || !_channels.TryGetValue(channel.Id, out var state))
                return false;
            if (!_unlockedChannelIds.Add(channel.Id))
                return false;

            state.LastActivityTick = _clock.GetOrderTick();
            ChannelAdded?.Invoke(channel);
            ChannelsChanged?.Invoke();
            StateChanged?.Invoke();
            CheckAutoDeliverThreads();
            return true;
        }

        /// <summary>
        /// Returns unlocked (added) channels sorted with most recently active channel floating to the top.
        /// </summary>
        public List<ChatChannelState> GetOrderedChannels()
        {
            var list = new List<ChatChannelState>(_channels.Count);
            foreach (var state in _channels.Values)
                if (_unlockedChannelIds.Contains(state.Channel.Id))
                    list.Add(state);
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
                StateChanged?.Invoke();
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

        public bool CanSaveStamp(ChatRuntimeMessage message) =>
            message != null &&
            !message.IsFromPlayer &&
            !message.IsRecalled &&
            message.Kind == ChatMessageKind.Stamp &&
            message.Stamp != null;

        /// <summary>
        /// Saves/collects a stamp (e.g., right-clicking another contact's sticker in chat) into the player's stamp collection.
        /// Returns true if newly added, false if invalid or already owned.
        /// </summary>
        public bool TrySaveStamp(ChatStamp stamp)
        {
            if (stamp == null || string.IsNullOrWhiteSpace(stamp.Id))
                return false;
            if (!_unlockedStampIds.Add(stamp.Id))
                return false;

            foreach (var state in _channels.Values)
                if (state.RestrictsReplyStamps)
                    RefreshAllowedStamps(state);
            StampUnlocked?.Invoke(stamp);
            ChannelsChanged?.Invoke();
            StateChanged?.Invoke();
            return true;
        }

        public void UnlockStamp(ChatStamp stamp) => TrySaveStamp(stamp);

        public int GetThreadCompletionCount(string threadId) =>
            !string.IsNullOrWhiteSpace(threadId) && _threadCompletionCounts.TryGetValue(threadId, out int count) ? count : 0;

        /// <summary>
        /// Checks all AutoDeliverWhenEligible threads and launches the highest-priority eligible one per idle channel.
        /// </summary>
        public int CheckAutoDeliverThreads()
        {
            int started = 0;
            bool eligibilityReset = false;
            Dictionary<string, ChatThread> bestByChannel = null;
            _autoDeliverTimer = AutoDeliverCheckInterval;

            foreach (var thread in _autoDeliverThreads)
            {
                var state = GetChannelState(thread.Channel);
                if (state == null || !_unlockedChannelIds.Contains(state.Channel.Id))
                    continue;

                if (!CanStartThread(thread))
                {
                    eligibilityReset |= _autoDeliveredWhileEligible.Remove(thread.Id);
                    continue;
                }

                if (!IsChannelAvailable(state.Channel) || state.HasActiveThread ||
                    state.IsBusySending || _autoDeliveredWhileEligible.Contains(thread.Id))
                    continue;

                bestByChannel ??= new Dictionary<string, ChatThread>(StringComparer.Ordinal);
                if (!bestByChannel.TryGetValue(thread.Channel.Id, out var existing) || thread.Priority > existing.Priority)
                    bestByChannel[thread.Channel.Id] = thread;
            }

            if (bestByChannel != null)
            {
                foreach (var thread in bestByChannel.Values)
                {
                    if (thread.PlayLimit != 1)
                        _autoDeliveredWhileEligible.Add(thread.Id);
                    if (TryStartThread(thread))
                        started++;
                    else
                        _autoDeliveredWhileEligible.Remove(thread.Id);
                }
            }

            if (eligibilityReset)
                StateChanged?.Invoke();
            return started;
        }

        /// <summary>
        /// Actively triggers threads whose TriggerEventKey matches eventKey (highest-priority eligible thread per idle channel).
        /// </summary>
        public int TryTriggerEvent(string eventKey, bool force = false)
        {
            if (string.IsNullOrWhiteSpace(eventKey))
                return 0;

            string trimmed = eventKey.Trim();
            Dictionary<string, ChatThread> bestByChannel = null;

            foreach (var thread in _database.Threads)
            {
                if (thread == null || thread.Channel == null || string.IsNullOrWhiteSpace(thread.TriggerEventKey))
                    continue;
                if (!string.Equals(thread.TriggerEventKey.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                    continue;

                var state = GetChannelState(thread.Channel);
                if (state == null || !_unlockedChannelIds.Contains(state.Channel.Id))
                    continue;
                if (!force && (!IsChannelAvailable(state.Channel) || state.HasActiveThread || state.IsBusySending || !CanStartThread(thread)))
                    continue;

                bestByChannel ??= new Dictionary<string, ChatThread>(StringComparer.Ordinal);
                if (!bestByChannel.TryGetValue(state.Channel.Id, out var existing) || thread.Priority > existing.Priority)
                    bestByChannel[state.Channel.Id] = thread;
            }

            if (bestByChannel == null)
                return 0;

            int started = 0;
            foreach (var thread in bestByChannel.Values)
            {
                if (TryStartThread(thread, force))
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

            if (!force && (state.HasActiveThread || state.IsBusySending || !CanStartThread(thread)))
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
            StateChanged?.Invoke();
            return true;
        }

        public bool SubmitChoice(string channelId, string choiceOptionId)
        {
            var state = GetChannelState(channelId);
            if (state == null || !IsChannelAvailable(state.Channel) ||
                state.WaitMode != ChatWaitMode.WaitingForChoice || state.ActiveBlock == null)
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
                string sendKey = state.ActiveThread != null && state.ActiveBlock != null
                    ? ChatLocalizationKeys.ChoiceSendText(state.ActiveThread.Id, state.ActiveBlock.Id, chosen.Id)
                    : string.Empty;
                string localizedSend = ResolveText(sendKey, chosen.EffectiveSendText);
                var sent = AppendRuntimeMessage(state, ChatMessageKind.Text, player, true, string.Empty,
                    localizedSend, null, null, 0f, null, null);
                if (sent != null)
                    sent.LocalizationKey = sendKey;
            }

            ApplyEffects(chosen.Effects, state.Channel);

            if (!string.IsNullOrWhiteSpace(chosen.TargetBlockId))
                EnterBlock(state, state.ActiveThread?.FindBlock(chosen.TargetBlockId));
            else
                FinishActiveThread(state);

            StateChanged?.Invoke();
            return true;
        }

        public bool SubmitStamp(string channelId, ChatStamp stamp)
        {
            var state = GetChannelState(channelId);
            if (state == null || !IsChannelAvailable(state.Channel) || stamp == null || !IsStampUnlocked(stamp))
                return false;

            // Case 1: Thread is explicitly waiting for a stamp reply
            if (state.WaitMode == ChatWaitMode.WaitingForStamp && state.ActiveBlock != null)
            {
                if (state.RestrictsReplyStamps && !state.MutableAllowedStamps.Contains(stamp))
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
                StateChanged?.Invoke();
                return true;
            }

            // Case 2: Channel is idle — Minamisan-style player-initiated stamp reaction!
            if (state.HasActiveThread || state.IsBusySending || !state.Channel.AllowFreeStamp)
            {
                if (!AllowStampAnytime)
                    return false;

                // Case 3: Casual stamp — just post it, never interrupt the running thread.
                AppendRuntimeMessage(state, ChatMessageKind.Stamp, _database.PlayerContact, true, string.Empty,
                    string.Empty, stamp, null, 0f, null, null);
                StateChanged?.Invoke();
                return true;
            }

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
                        state.DeliveryQueue.Enqueue(new ChatQueuedDelivery
                        {
                            Node = reaction.Replies[i],
                            Source = new ChatMessageSource { ReactionId = reaction.Id, NodeId = reaction.Replies[i]?.Id, NodeIndex = i }
                        });
                    }
                    PumpDeliveryQueue(state);
                }
                else
                {
                    TryRunPendingChainThread(state);
                }
            }

            StateChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Must be called each frame (or on an Editor timer during live preview) with unscaled delta seconds.
        /// </summary>
        public void Tick(float deltaSeconds)
        {
            if (deltaSeconds <= 0f)
                return;

            bool stateChanged = false;
            foreach (var state in _channels.Values)
            {
                if (!IsChannelAvailable(state.Channel))
                    continue;

                bool dirty = false;
                var waitingBlock = state.WaitMode == ChatWaitMode.None ? null : state.ActiveBlock;

                // 1. Pending read receipts ("已读")
                for (int i = state.PendingReads.Count - 1; i >= 0; i--)
                {
                    var pr = state.PendingReads[i];
                    pr.RemainingSeconds -= deltaSeconds;
                    if (pr.RemainingSeconds <= 0f)
                    {
                        pr.Message.IsRead = true;
                        state.PendingReads.RemoveAt(i);
                        MessageUpdated?.Invoke(state, pr.Message);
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
                        MessageUpdated?.Invoke(state, rec.Message);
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
                        stateChanged = true;
                        dirty = false; // DeliverCurrent already notified listeners
                    }
                }

                // 4. Ignored / timeout branch while waiting for player reply
                if (waitingBlock != null && waitingBlock == state.ActiveBlock &&
                    state.WaitMode != ChatWaitMode.None && waitingBlock.TimeoutSeconds > 0f)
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
                        stateChanged = true;
                        dirty = false;
                    }
                }

                if (dirty)
                {
                    stateChanged = true;
                    ChannelUpdated?.Invoke(state);
                    ChannelsChanged?.Invoke();
                }
            }

            if (stateChanged)
                StateChanged?.Invoke();

            if (AutoDeliverCheckInterval > 0f)
            {
                _autoDeliverTimer -= deltaSeconds;
                if (_autoDeliverTimer <= 0f)
                    CheckAutoDeliverThreads();
            }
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
                    Source = new ChatMessageSource
                    {
                        ThreadId = state.ActiveThread?.Id,
                        BlockId = block.Id,
                        NodeId = block.Messages[i]?.Id,
                        NodeIndex = i
                    }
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
            RefreshTypingContact(state);

            if (state.DeliveryTimer <= 0.001f && IsChannelAvailable(state.Channel))
                DeliverCurrent(state);
            else if (string.Equals(OpenChannelId, state.Channel.Id, StringComparison.Ordinal))
                ChannelUpdated?.Invoke(state);
        }

        private void RefreshTypingContact(ChatChannelState state)
        {
            var node = state.CurrentDelivery.Node;
            var sender = ResolveSender(state.Channel, node);
            // Only Direct (1-on-1) chats show "typing..." — Group chats never show typing indicators.
            bool showTyping = node != null &&
                              node.ShowTypingIndicator &&
                              state.Channel != null &&
                              state.Channel.Kind == ChatChannelKind.Direct &&
                              node.Kind != ChatMessageKind.SystemNotice &&
                              (sender == null || !sender.IsPlayer) &&
                              state.DeliveryTimer > 0.02f;

            state.TypingContact = showTyping ? sender : null;
        }

        private void DeliverCurrent(ChatChannelState state)
        {
            var delivery = state.CurrentDelivery;
            var activeBlock = state.ActiveBlock;
            state.HasCurrentDelivery = false;
            state.TypingContact = null;

            var node = delivery.Node;
            if (node != null)
            {
                var sender = ResolveSender(state.Channel, node);
                bool isPlayer = sender != null && sender.IsPlayer && node.Kind != ChatMessageKind.SystemNotice;
                string locKey = ResolveSourceKey(delivery.Source);
                string resolvedText = ResolveText(locKey, node.Text);
                string resolvedRecall = ResolveText(ChatLocalizationKeys.RecallNotice(delivery.Source), node.RecallNotice);
                var deliveredMsg = AppendRuntimeMessage(
                    state,
                    node.Kind,
                    sender,
                    isPlayer,
                    node.AvatarVariantKey,
                    resolvedText,
                    node.Stamp,
                    node.Image,
                    node.RecallAfterSeconds,
                    resolvedRecall,
                    node.SoundEffect,
                    delivery.Source,
                    node.Kind == ChatMessageKind.Attachment ? node.Attachment?.Clone() : null,
                    node.SoundCueId);
                if (deliveredMsg != null)
                    deliveredMsg.LocalizationKey = locKey;

                ApplyEffects(node.Effects, state.Channel);
            }

            if (state.HasCurrentDelivery || state.ActiveBlock != activeBlock)
                return;

            if (state.DeliveryQueue.Count > 0)
            {
                PumpDeliveryQueue(state);
            }
            else if (activeBlock != null)
            {
                ResolveBlockEnding(state, activeBlock);
            }
            else
            {
                TryRunPendingChainThread(state);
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
                    state.WaitMode = ChatWaitMode.WaitingForStamp;
                    RefreshAllowedStamps(state);
                    state.WaitTimeoutRemaining = block.TimeoutSeconds;
                    ChannelUpdated?.Invoke(state);
                    ChannelsChanged?.Invoke();
                    break;

                default:
                    FinishActiveThread(state);
                    break;
            }
        }

        private void RefreshAllowedStamps(ChatChannelState state)
        {
            state.MutableAllowedStamps.Clear();
            foreach (var stamp in state.ActiveBlock.AllowedStamps)
                if (IsStampUnlocked(stamp))
                    state.MutableAllowedStamps.Add(stamp);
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

        private ChatRuntimeMessage AppendRuntimeMessage(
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
            AudioClip sfx,
            ChatMessageSource source = default,
            ChatAttachmentData attachment = null,
            string soundCueId = null)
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
                recallNotice,
                attachment) { Source = source };

            state.MutableMessages.Add(msg);
            TrimChannelHistory(state);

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

            bool hasAudio = !string.IsNullOrWhiteSpace(soundCueId) || sfx != null;
            if (hasAudio)
            {
                AudioPlayer?.PlayMessageSfx(soundCueId, sfx, state.Channel);
                SoundCueRequested?.Invoke(state, soundCueId ?? string.Empty, sfx);
                if (sfx != null)
                    SoundRequested?.Invoke(state, sfx);
            }

            MessageReceived?.Invoke(state, msg);
            ChannelUpdated?.Invoke(state);
            ChannelsChanged?.Invoke();
            return msg;
        }

        private void TrimChannelHistory(ChatChannelState state)
        {
            if (MaxMessagesPerChannel <= 0 || state.MutableMessages.Count <= MaxMessagesPerChannel)
                return;

            int excess = state.MutableMessages.Count - MaxMessagesPerChannel;
            var removed = new HashSet<ChatRuntimeMessage>();
            for (int i = 0; i < excess; i++)
                removed.Add(state.MutableMessages[i]);

            state.MutableMessages.RemoveRange(0, excess);

            for (int i = state.PendingReads.Count - 1; i >= 0; i--)
                if (removed.Contains(state.PendingReads[i].Message))
                    state.PendingReads.RemoveAt(i);

            for (int i = state.PendingRecalls.Count - 1; i >= 0; i--)
                if (removed.Contains(state.PendingRecalls[i].Message))
                    state.PendingRecalls.RemoveAt(i);
        }

        private static string ResolveSourceKey(ChatMessageSource source)
        {
            if (!string.IsNullOrEmpty(source.ReactionId) && !string.IsNullOrEmpty(source.NodeId))
                return ChatLocalizationKeys.ReactionMessage(source.ReactionId, source.NodeId);
            if (!string.IsNullOrEmpty(source.ThreadId) && !string.IsNullOrEmpty(source.BlockId) && !string.IsNullOrEmpty(source.NodeId))
                return ChatLocalizationKeys.ThreadMessage(source.ThreadId, source.BlockId, source.NodeId);
            return string.Empty;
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
                    case ChatEffectKind.SetContactOnline:
                    case ChatEffectKind.SetContactOffline:
                        SetContactOnline(e.Key, e.Kind == ChatEffectKind.SetContactOnline);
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
