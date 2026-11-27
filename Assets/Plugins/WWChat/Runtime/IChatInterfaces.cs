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
}
