using System;
using System.Collections.Generic;
using System.Linq;

namespace WWChat
{
    public sealed partial class ChatService
    {
        public ChatSaveData CaptureState()
        {
            var save = new ChatSaveData
            {
                UnlockedChannelIds = _unlockedChannelIds.ToList(),
                OfflineContactIds = _offlineContactIds.ToList(),
                UnlockedStampIds = _unlockedStampIds.ToList(),
                AutoDeliveredThreadIds = _autoDeliveredWhileEligible.ToList()
            };

            if (_external is InMemoryChatContext memory)
                memory.Capture(save);

            foreach (var entry in _threadCompletionCounts)
                save.ThreadProgress.Add(new ChatThreadProgressRecord { ThreadId = entry.Key, Count = entry.Value });

            foreach (var state in _channels.Values)
                save.Channels.Add(CaptureChannel(state));

            return save;
        }

        private ChatChannelSaveData CaptureChannel(ChatChannelState state)
        {
            var saved = new ChatChannelSaveData
            {
                ChannelId = state.Channel.Id,
                UnreadCount = state.UnreadCount,
                LastActivityTick = state.LastActivityTick,
                LastTimestampText = state.LastTimestampText,
                ActiveThreadId = state.ActiveThread?.Id,
                ActiveBlockId = state.ActiveBlock?.Id,
                WaitMode = state.WaitMode,
                WaitTimeoutRemaining = state.WaitTimeoutRemaining,
                LastReactionId = _lastReactionByChannel.GetValueOrDefault(state.Channel.Id),
                PendingChainThreadId = state.PendingChainThreadId,
                DeliveryTimer = state.DeliveryTimer
            };

            foreach (var msg in state.Messages)
            {
                saved.Messages.Add(new ChatMessageSaveData
                {
                    MessageId = msg.MessageId,
                    Kind = (int)msg.Kind,
                    SenderId = msg.Sender ? msg.Sender.Id : string.Empty,
                    IsFromPlayer = msg.IsFromPlayer,
                    AvatarVariantKey = msg.AvatarVariantKey,
                    Text = msg.Text,
                    StampId = msg.Stamp ? msg.Stamp.Id : string.Empty,
                    TimestampText = msg.TimestampText,
                    OrderTick = msg.OrderTick,
                    IsRead = msg.IsRead,
                    IsRecalled = msg.IsRecalled,
                    RecallNotice = msg.RecallNotice,
                    AttachmentKey = msg.Attachment?.Key,
                    AttachmentTitle = msg.Attachment?.Title,
                    AttachmentSubtitle = msg.Attachment?.Subtitle,
                    AttachmentCategory = msg.Attachment?.Category,
                    Source = msg.Source
                });
            }

            foreach (var choice in state.ActiveChoices)
                saved.ActiveChoiceIds.Add(choice.Id);
            if (state.HasCurrentDelivery)
                saved.CurrentDelivery = CaptureDelivery(state.CurrentDelivery);
            foreach (var delivery in state.DeliveryQueue)
                saved.DeliveryQueue.Add(CaptureDelivery(delivery));
            foreach (var timer in state.PendingReads)
                saved.PendingReads.Add(CaptureTimer(timer.Message, timer.RemainingSeconds));
            foreach (var timer in state.PendingRecalls)
                saved.PendingRecalls.Add(CaptureTimer(timer.Message, timer.RemainingSeconds));

            return saved;
        }

        public void RestoreState(ChatSaveData save)
        {
            InitializeFromDatabase();
            _offlineContactIds.Clear();
            _threadCompletionCounts.Clear();
            _lastReactionByChannel.Clear();
            _autoDeliveredWhileEligible.Clear();
            _autoDeliverTimer = 0f;
            OpenChannelId = null;

            if (_external is InMemoryChatContext memory)
                memory.Restore(save);

            if (save?.UnlockedChannelIds != null)
                foreach (var id in save.UnlockedChannelIds)
                    if (!string.IsNullOrWhiteSpace(id))
                        _unlockedChannelIds.Add(id);

            if (save?.OfflineContactIds != null)
                _offlineContactIds.UnionWith(save.OfflineContactIds);

            if (save?.UnlockedStampIds != null)
                foreach (var id in save.UnlockedStampIds)
                    if (!string.IsNullOrWhiteSpace(id))
                        _unlockedStampIds.Add(id);

            if (save?.AutoDeliveredThreadIds != null)
                _autoDeliveredWhileEligible.UnionWith(save.AutoDeliveredThreadIds);

            if (save?.ThreadProgress != null)
                foreach (var progress in save.ThreadProgress)
                    if (progress != null && !string.IsNullOrWhiteSpace(progress.ThreadId) && progress.Count > 0)
                        _threadCompletionCounts[progress.ThreadId] = progress.Count;

            if (save?.Channels != null)
                foreach (var channel in save.Channels)
                    if (channel != null && GetChannelState(channel.ChannelId) is { } state)
                        RestoreChannel(state, channel);

            ChannelsChanged?.Invoke();
        }

        private void RestoreChannel(ChatChannelState state, ChatChannelSaveData saved)
        {
            state.UnreadCount = Math.Max(0, saved.UnreadCount);
            state.LastActivityTick = saved.LastActivityTick;
            state.LastTimestampText = saved.LastTimestampText ?? string.Empty;
            if (!string.IsNullOrEmpty(saved.LastReactionId))
                _lastReactionByChannel[state.Channel.Id] = saved.LastReactionId;

            var messagesById = new Dictionary<string, ChatRuntimeMessage>(StringComparer.Ordinal);
            if (saved.Messages != null)
            {
                foreach (var msg in saved.Messages)
                {
                    if (msg == null) continue;
                    var kind = (ChatMessageKind)msg.Kind;
                    var node = FindMessageNode(msg.Source);
                    string locKey = ResolveSourceKey(msg.Source);
                    string text = node != null ? ResolveText(locKey, node.Text) : msg.Text;
                    string recallNotice = node != null ? ResolveText(ChatLocalizationKeys.RecallNotice(msg.Source), node.RecallNotice) : msg.RecallNotice;
                    ChatAttachmentData attachment = null;
                    if (kind == ChatMessageKind.Attachment || !string.IsNullOrWhiteSpace(msg.AttachmentKey) || !string.IsNullOrWhiteSpace(msg.AttachmentTitle))
                    {
                        attachment = new ChatAttachmentData(
                            !string.IsNullOrWhiteSpace(msg.AttachmentKey) ? msg.AttachmentKey : node?.Attachment?.Key,
                            !string.IsNullOrWhiteSpace(msg.AttachmentTitle) ? msg.AttachmentTitle : node?.Attachment?.Title,
                            !string.IsNullOrWhiteSpace(msg.AttachmentSubtitle) ? msg.AttachmentSubtitle : node?.Attachment?.Subtitle,
                            !string.IsNullOrWhiteSpace(msg.AttachmentCategory) ? msg.AttachmentCategory : node?.Attachment?.Category,
                            node?.Attachment?.Icon);
                    }
                    var restored = new ChatRuntimeMessage(
                        msg.MessageId, kind, _database.FindContactById(msg.SenderId), msg.IsFromPlayer,
                        msg.AvatarVariantKey, text, _database.FindStampById(msg.StampId),
                        kind == ChatMessageKind.Image ? node?.Image : null,
                        msg.TimestampText, msg.OrderTick, msg.IsRead, msg.IsRecalled, recallNotice, attachment)
                    {
                        Source = msg.Source,
                        LocalizationKey = locKey
                    };
                    state.MutableMessages.Add(restored);
                    messagesById[restored.MessageId] = restored;
                }
                TrimChannelHistory(state);
            }

            if (saved.PendingReads != null)
                foreach (var timer in saved.PendingReads)
                    if (messagesById.TryGetValue(timer.MessageId ?? string.Empty, out var message))
                        state.PendingReads.Add(new ChatPendingRead { Message = message, RemainingSeconds = timer.RemainingSeconds });

            if (saved.PendingRecalls != null)
                foreach (var timer in saved.PendingRecalls)
                    if (messagesById.TryGetValue(timer.MessageId ?? string.Empty, out var message))
                        state.PendingRecalls.Add(new ChatPendingRecall { Message = message, RemainingSeconds = timer.RemainingSeconds });

            var thread = _database.FindThreadById(saved.ActiveThreadId);
            var block = thread?.FindBlock(saved.ActiveBlockId);
            if (block != null && thread.Channel == state.Channel)
            {
                state.ActiveThread = thread;
                state.ActiveBlock = block;
                state.WaitMode = saved.WaitMode;
                state.WaitTimeoutRemaining = saved.WaitTimeoutRemaining;
                if (state.WaitMode == ChatWaitMode.WaitingForChoice)
                {
                    foreach (var choice in block.Choices)
                        if (choice != null && saved.ActiveChoiceIds?.Contains(choice.Id) == true)
                            state.MutableActiveChoices.Add(choice);
                }
                else if (state.WaitMode == ChatWaitMode.WaitingForStamp)
                {
                    RefreshAllowedStamps(state);
                }
            }

            state.PendingChainThreadId = saved.PendingChainThreadId;
            if (TryRestoreDelivery(saved.CurrentDelivery, out var current))
            {
                state.CurrentDelivery = current;
                state.HasCurrentDelivery = true;
                state.DeliveryTimer = saved.DeliveryTimer;
                RefreshTypingContact(state);
            }

            if (saved.DeliveryQueue != null)
                foreach (var savedDelivery in saved.DeliveryQueue)
                    if (TryRestoreDelivery(savedDelivery, out var queued))
                        state.DeliveryQueue.Enqueue(queued);

            // Content edits can remove the block, reply, or choices that were active when the slot was saved.
            if (!state.HasCurrentDelivery && state.DeliveryQueue.Count > 0)
            {
                state.CurrentDelivery = state.DeliveryQueue.Dequeue();
                state.HasCurrentDelivery = true;
                state.DeliveryTimer = state.CurrentDelivery.Node.DelaySeconds;
                RefreshTypingContact(state);
            }
            if ((state.WaitMode == ChatWaitMode.WaitingForChoice && state.ActiveChoices.Count == 0) ||
                (state.WaitMode == ChatWaitMode.None && !state.IsBusySending))
            {
                state.ActiveThread = null;
                state.ActiveBlock = null;
                state.WaitMode = ChatWaitMode.None;
                state.PendingChainThreadId = null;
            }
        }

        private ChatMessageNode FindMessageNode(ChatMessageSource source)
        {
            var nodes = !string.IsNullOrEmpty(source.ReactionId)
                ? _database.FindReactionById(source.ReactionId)?.Replies
                : _database.FindThreadById(source.ThreadId)?.FindBlock(source.BlockId)?.Messages;
            if (nodes == null)
                return null;

            if (string.IsNullOrEmpty(source.NodeId))
                return source.NodeIndex >= 0 && source.NodeIndex < nodes.Count ? nodes[source.NodeIndex] : null;

            return nodes.FirstOrDefault(node => node != null && node.Id == source.NodeId);
        }

        private bool TryRestoreDelivery(ChatDeliverySaveData saved, out ChatQueuedDelivery delivery)
        {
            delivery = default;
            var node = saved == null ? null : FindMessageNode(saved.Source);
            if (node == null)
                return false;

            delivery = new ChatQueuedDelivery { Node = node, Source = saved.Source };
            return true;
        }

        private static ChatDeliverySaveData CaptureDelivery(ChatQueuedDelivery delivery) => new()
        {
            Source = delivery.Source
        };

        private static ChatMessageTimerSaveData CaptureTimer(ChatRuntimeMessage message, float seconds) => new()
        {
            MessageId = message.MessageId,
            RemainingSeconds = seconds
        };
    }
}
