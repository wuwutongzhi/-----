using System;

namespace WWChat
{
    /// <summary>
    /// Provides formatted timestamps and sortable ticks for messages and channel auto-sorting.
    /// Implement to plug in custom in-game calendars (e.g., "Day 3 18:40"); defaults to system local time.
    /// </summary>
    public interface IChatClock
    {
        string FormatNow();
        long GetOrderTick();
    }

    public sealed class SystemChatClock : IChatClock
    {
        private long _sequence;

        public string FormatNow() => DateTime.Now.ToString("HH:mm");

        public long GetOrderTick()
        {
            long ticks = DateTime.UtcNow.Ticks;
            if (ticks <= _sequence)
                ticks = _sequence + 1;
            _sequence = ticks;
            return ticks;
        }
    }

    /// <summary>
    /// Host game integration bridge for stats, flags, and external signals (e.g., triggering WWDialogue or pet animations).
    /// </summary>
    public interface IChatExternalContext
    {
        int GetStat(string key);
        void AddStat(string key, int delta);
        void SetStat(string key, int value);
        bool MatchesFlag(string key, string expectedValue);
        bool HasFlag(string key);
        void SetFlag(string key, string value);
        void OnSignal(string signalKey, string payload, ChatChannel channel);
    }

    /// <summary>
    /// Optional pluggable audio player so hosts can route message cues/clips into a unified audio system (e.g. WWAudio).
    /// </summary>
    public interface IChatAudioPlayer
    {
        void PlayMessageSfx(string cueId, UnityEngine.AudioClip fallbackClip, ChatChannel channel);
    }

    /// <summary>
    /// Optional pluggable text localizer for multi-language support (e.g. Unity Localization StringTable or CSV dictionary).
    /// When omitted, WWChat returns authored fallback text directly with zero overhead.
    /// </summary>
    public interface IChatTextLocalizer
    {
        string Resolve(string key, string fallbackText);
    }

    /// <summary>
    /// Deterministic localization key builder based on WWChat's stable asset/node GUIDs.
    /// </summary>
    public static class ChatLocalizationKeys
    {
        public static string ContactName(ChatContact contact) =>
            contact != null && !string.IsNullOrEmpty(contact.Id) ? $"chat.contact.{contact.Id}.name" : string.Empty;

        public static string ChannelTitle(ChatChannel channel) =>
            channel != null && !string.IsNullOrEmpty(channel.Id) ? $"chat.channel.{channel.Id}.title" : string.Empty;

        public static string StampLabel(ChatStamp stamp) =>
            stamp != null && !string.IsNullOrEmpty(stamp.Id) ? $"chat.stamp.{stamp.Id}.label" : string.Empty;

        public static string ThreadMessage(string threadId, string blockId, string nodeId) =>
            !string.IsNullOrEmpty(threadId) && !string.IsNullOrEmpty(blockId) && !string.IsNullOrEmpty(nodeId)
                ? $"chat.msg.{threadId}.{blockId}.{nodeId}"
                : string.Empty;

        public static string ReactionMessage(string reactionId, string nodeId) =>
            !string.IsNullOrEmpty(reactionId) && !string.IsNullOrEmpty(nodeId)
                ? $"chat.reaction.{reactionId}.{nodeId}"
                : string.Empty;

        public static string ChoiceButton(string threadId, string blockId, string choiceId) =>
            !string.IsNullOrEmpty(threadId) && !string.IsNullOrEmpty(blockId) && !string.IsNullOrEmpty(choiceId)
                ? $"chat.choice.{threadId}.{blockId}.{choiceId}.btn"
                : string.Empty;

        public static string ChoiceSendText(string threadId, string blockId, string choiceId) =>
            !string.IsNullOrEmpty(threadId) && !string.IsNullOrEmpty(blockId) && !string.IsNullOrEmpty(choiceId)
                ? $"chat.choice.{threadId}.{blockId}.{choiceId}.send"
                : string.Empty;

        public static string RecallNotice(ChatMessageSource source)
        {
            if (!string.IsNullOrEmpty(source.ReactionId) && !string.IsNullOrEmpty(source.NodeId))
                return $"chat.reaction.{source.ReactionId}.{source.NodeId}.recall";
            if (!string.IsNullOrEmpty(source.ThreadId) && !string.IsNullOrEmpty(source.BlockId) && !string.IsNullOrEmpty(source.NodeId))
                return $"chat.msg.{source.ThreadId}.{source.BlockId}.{source.NodeId}.recall";
            return string.Empty;
        }
    }
}
