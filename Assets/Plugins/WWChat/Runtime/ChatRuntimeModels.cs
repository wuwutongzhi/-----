using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWChat
{
    public enum ChatWaitMode
    {
        None = 0,
        WaitingForChoice = 1,
        WaitingForStamp = 2
    }

    /// <summary>
    /// A single message displayed inside a channel's live chat history.
    /// </summary>
    public sealed class ChatRuntimeMessage
    {
        public string MessageId { get; }
        public ChatMessageKind Kind { get; }
        public ChatContact Sender { get; }
        public bool IsFromPlayer { get; }
        public string AvatarVariantKey { get; }
        public string Text { get; internal set; }
        public ChatStamp Stamp { get; }
        public Sprite Image { get; }
        public ChatAttachmentData Attachment { get; }
        public string TimestampText { get; }
        public long OrderTick { get; }
        public bool IsRead { get; internal set; }
        public bool IsRecalled { get; internal set; }
        public string RecallNotice { get; internal set; }
        public string LocalizationKey { get; internal set; }
        internal ChatMessageSource Source { get; set; }

        public string PreviewSummary
        {
            get
            {
                if (IsRecalled)
                    return RecallNotice;

                string prefix = !IsFromPlayer && Sender != null ? $"{Sender.DisplayName}: " : string.Empty;
                return Kind switch
                {
                    ChatMessageKind.Stamp => prefix + (Stamp != null ? $"[{Stamp.Label}]" : "[表情]"),
                    ChatMessageKind.Image => prefix + "[图片]",
                    ChatMessageKind.Attachment => prefix + (Attachment != null && !string.IsNullOrWhiteSpace(Attachment.Title) ? $"[附件: {Attachment.Title}]" : "[附件]"),
                    ChatMessageKind.SystemNotice => Text ?? string.Empty,
                    _ => prefix + (Text ?? string.Empty)
                };
            }
        }

        public ChatRuntimeMessage(
            string messageId,
            ChatMessageKind kind,
            ChatContact sender,
            bool isFromPlayer,
            string avatarVariantKey,
            string text,
            ChatStamp stamp,
            Sprite image,
            string timestampText,
            long orderTick,
            bool isRead = true,
            bool isRecalled = false,
            string recallNotice = null,
            ChatAttachmentData attachment = null)
        {
            MessageId = string.IsNullOrEmpty(messageId) ? Guid.NewGuid().ToString("N") : messageId;
            Kind = kind;
            Sender = sender;
            IsFromPlayer = isFromPlayer;
            AvatarVariantKey = avatarVariantKey ?? string.Empty;
            Text = text ?? string.Empty;
            Stamp = stamp;
            Image = image;
            Attachment = attachment;
            TimestampText = timestampText ?? string.Empty;
            OrderTick = orderTick;
            IsRead = isRead;
            IsRecalled = isRecalled;
            RecallNotice = string.IsNullOrWhiteSpace(recallNotice) ? "对方撤回了一条消息" : recallNotice;
        }
    }

    public sealed class ChatChannelState
    {
        internal readonly List<ChatRuntimeMessage> MutableMessages = new List<ChatRuntimeMessage>();
        internal readonly Queue<ChatQueuedDelivery> DeliveryQueue = new Queue<ChatQueuedDelivery>();
        internal readonly List<ChatPendingRead> PendingReads = new List<ChatPendingRead>();
        internal readonly List<ChatPendingRecall> PendingRecalls = new List<ChatPendingRecall>();
        internal readonly List<ChatChoiceOption> MutableActiveChoices = new List<ChatChoiceOption>();
        internal readonly List<ChatStamp> MutableAllowedStamps = new List<ChatStamp>();

        internal ChatThread ActiveThread;
        internal ChatBlock ActiveBlock;
        internal string PendingChainThreadId;
        internal float DeliveryTimer;
        internal bool HasCurrentDelivery;
        internal ChatQueuedDelivery CurrentDelivery;
        internal float WaitTimeoutRemaining;

        public ChatChannel Channel { get; }
        public int DatabaseOrderIndex { get; }
        public IReadOnlyList<ChatRuntimeMessage> Messages => MutableMessages;
        public int UnreadCount { get; internal set; }
        public long LastActivityTick { get; internal set; }
        public string LastTimestampText { get; internal set; } = string.Empty;
        public ChatContact TypingContact { get; internal set; }
        public ChatWaitMode WaitMode { get; internal set; }
        public IReadOnlyList<ChatChoiceOption> ActiveChoices => MutableActiveChoices;
        public IReadOnlyList<ChatStamp> AllowedStamps => MutableAllowedStamps;
        public bool RestrictsReplyStamps => WaitMode == ChatWaitMode.WaitingForStamp && ActiveBlock?.AllowedStamps.Count > 0;
        public bool IsBusySending => HasCurrentDelivery || DeliveryQueue.Count > 0;
        public bool HasActiveThread => ActiveThread != null;

        public ChatRuntimeMessage LastMessage =>
            MutableMessages.Count > 0 ? MutableMessages[MutableMessages.Count - 1] : null;

        public ChatChannelState(ChatChannel channel, int databaseOrderIndex)
        {
            Channel = channel;
            DatabaseOrderIndex = databaseOrderIndex;
        }
    }

    internal struct ChatQueuedDelivery
    {
        public ChatMessageNode Node;
        public ChatMessageSource Source;
    }

    internal struct ChatPendingRead
    {
        public ChatRuntimeMessage Message;
        public float RemainingSeconds;
    }

    internal struct ChatPendingRecall
    {
        public ChatRuntimeMessage Message;
        public float RemainingSeconds;
    }

    // ---- Serializable Save DTOs ----

    [Serializable]
    public sealed class ChatSaveData
    {
        public List<ChatChannelSaveData> Channels = new List<ChatChannelSaveData>();
        public List<string> UnlockedChannelIds = new List<string>();
        public List<string> OfflineContactIds = new List<string>();
        public List<string> UnlockedStampIds = new List<string>();
        public List<ChatThreadProgressRecord> ThreadProgress = new List<ChatThreadProgressRecord>();
        public List<string> AutoDeliveredThreadIds = new List<string>();
        public Dictionary<string, int> Stats;
        public Dictionary<string, string> Flags;
    }

    [Serializable]
    public sealed class ChatChannelSaveData
    {
        public string ChannelId;
        public int UnreadCount;
        public long LastActivityTick;
        public string LastTimestampText;
        public List<ChatMessageSaveData> Messages = new List<ChatMessageSaveData>();
        public string ActiveThreadId;
        public string ActiveBlockId;
        public ChatWaitMode WaitMode;
        public float WaitTimeoutRemaining;
        public List<string> ActiveChoiceIds = new List<string>();
        public string LastReactionId;
        public string PendingChainThreadId;
        public ChatDeliverySaveData CurrentDelivery;
        public float DeliveryTimer;
        public List<ChatDeliverySaveData> DeliveryQueue = new List<ChatDeliverySaveData>();
        public List<ChatMessageTimerSaveData> PendingReads = new List<ChatMessageTimerSaveData>();
        public List<ChatMessageTimerSaveData> PendingRecalls = new List<ChatMessageTimerSaveData>();
    }

    [Serializable]
    public sealed class ChatMessageSaveData
    {
        public string MessageId;
        public int Kind;
        public string SenderId;
        public bool IsFromPlayer;
        public string AvatarVariantKey;
        public string Text;
        public string StampId;
        public string TimestampText;
        public long OrderTick;
        public bool IsRead;
        public bool IsRecalled;
        public string RecallNotice;
        public string AttachmentKey;
        public string AttachmentTitle;
        public string AttachmentSubtitle;
        public string AttachmentCategory;
        public ChatMessageSource Source;
    }

    [Serializable]
    public struct ChatMessageSource
    {
        public string ThreadId;
        public string BlockId;
        public string ReactionId;
        public string NodeId;
        public int NodeIndex;
    }

    [Serializable]
    public sealed class ChatDeliverySaveData
    {
        public ChatMessageSource Source;
    }

    [Serializable]
    public sealed class ChatMessageTimerSaveData
    {
        public string MessageId;
        public float RemainingSeconds;
    }

    [Serializable]
    public sealed class ChatThreadProgressRecord
    {
        public string ThreadId;
        public int Count;
    }

    public sealed class InMemoryChatContext : IChatExternalContext
    {
        private readonly Dictionary<string, int> _stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public event Action<string, string, ChatChannel> SignalEmitted;

        internal void Capture(ChatSaveData save)
        {
            save.Stats = new Dictionary<string, int>(_stats, StringComparer.OrdinalIgnoreCase);
            save.Flags = new Dictionary<string, string>(_flags, StringComparer.OrdinalIgnoreCase);
        }

        internal void Restore(ChatSaveData save)
        {
            _stats.Clear();
            _flags.Clear();
            if (save?.Stats != null)
                foreach (var entry in save.Stats)
                    _stats[entry.Key] = entry.Value;
            if (save?.Flags != null)
                foreach (var entry in save.Flags)
                    _flags[entry.Key] = entry.Value;
        }

        public int GetStat(string key) =>
            !string.IsNullOrWhiteSpace(key) && _stats.TryGetValue(key.Trim(), out int val) ? val : 0;

        public void AddStat(string key, int delta)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            _stats[key.Trim()] = GetStat(key) + delta;
        }

        public void SetStat(string key, int value)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            _stats[key.Trim()] = value;
        }

        public bool MatchesFlag(string key, string expectedValue) =>
            !string.IsNullOrWhiteSpace(key) &&
            _flags.TryGetValue(key.Trim(), out string actual) &&
            string.Equals(actual, expectedValue ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        public bool HasFlag(string key) =>
            !string.IsNullOrWhiteSpace(key) && _flags.ContainsKey(key.Trim());

        public void SetFlag(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            _flags[key.Trim()] = value ?? string.Empty;
        }

        public void OnSignal(string signalKey, string payload, ChatChannel channel)
        {
            SignalEmitted?.Invoke(signalKey, payload, channel);
        }
    }
}
