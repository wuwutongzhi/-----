using System;

namespace WWEvent
{
    public enum EventKind
    {
        Event = 0,
        Flag = 1,
        Stat = 2,
        Signal = 3
    }

    /// <summary>
    /// Unified signal message carried over MessagePipe for designer-authored keys
    /// across plugins (WWDialogue, WWChat, WWWeb, pet growth, story milestones).
    /// </summary>
    public readonly struct GameSignalEvent
    {
        public string Key { get; }
        public string Source { get; }
        public string Payload { get; }
        public float RealtimeSinceStartup { get; }
        public long SequenceId { get; }
        public int HopDepth { get; }

        public GameSignalEvent(
            string key,
            string source,
            string payload,
            float realtimeSinceStartup,
            long sequenceId,
            int hopDepth = 0)
        {
            Key = key ?? string.Empty;
            Source = source ?? string.Empty;
            Payload = payload ?? string.Empty;
            RealtimeSinceStartup = realtimeSinceStartup;
            SequenceId = sequenceId;
            HopDepth = hopDepth;
        }

        public override string ToString() =>
            string.IsNullOrEmpty(Payload)
                ? $"{Key} (src={Source}, hop={HopDepth})"
                : $"{Key} [{Payload}] (src={Source}, hop={HopDepth})";
    }

    /// <summary>
    /// Snapshot stored in <see cref="EventMonitor"/> for Play Mode live diagnostics.
    /// </summary>
    public readonly struct EventMonitorRecord
    {
        public long SequenceId { get; }
        public string Timestamp { get; }
        public string EventTypeName { get; }
        public string Key { get; }
        public string Source { get; }
        public string Payload { get; }
        public bool IsSignal { get; }
        public int HopDepth { get; }

        public EventMonitorRecord(
            long sequenceId,
            string timestamp,
            string eventTypeName,
            string key,
            string source,
            string payload,
            bool isSignal,
            int hopDepth)
        {
            SequenceId = sequenceId;
            Timestamp = timestamp ?? string.Empty;
            EventTypeName = eventTypeName ?? string.Empty;
            Key = key ?? string.Empty;
            Source = source ?? string.Empty;
            Payload = payload ?? string.Empty;
            IsSignal = isSignal;
            HopDepth = hopDepth;
        }
    }
}
