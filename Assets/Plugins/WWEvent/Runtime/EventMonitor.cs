using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWEvent
{
    /// <summary>
    /// Global ring-buffer monitor and live bus registry for Play Mode debugging and WWEvent Studio inspection.
    /// </summary>
    public static class EventMonitor
    {
        public const int Capacity = 256;

        private static readonly List<EventMonitorRecord> _records = new List<EventMonitorRecord>(Capacity);
        private static readonly List<IEventBus> _liveBuses = new List<IEventBus>();
        private static readonly object _sync = new object();
        private static long _nextSequence;

        public static event Action<EventMonitorRecord> Recorded;
        public static event Action LiveBusesChanged;

        public static IReadOnlyList<EventMonitorRecord> Records
        {
            get
            {
                lock (_sync)
                {
                    return _records.ToArray();
                }
            }
        }

        public static IReadOnlyList<IEventBus> LiveBuses
        {
            get
            {
                lock (_sync)
                {
                    return _liveBuses.ToArray();
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            lock (_sync)
            {
                _records.Clear();
                _liveBuses.Clear();
                _nextSequence = 0;
            }
            Recorded = null;
            LiveBusesChanged = null;
        }

        public static long NextSequenceId()
        {
            lock (_sync)
            {
                return ++_nextSequence;
            }
        }

        public static void RegisterLiveBus(IEventBus bus)
        {
            if (bus == null)
                return;

            bool added = false;
            lock (_sync)
            {
                if (!_liveBuses.Contains(bus))
                {
                    _liveBuses.Add(bus);
                    added = true;
                }
            }

            if (added)
                LiveBusesChanged?.Invoke();
        }

        public static void UnregisterLiveBus(IEventBus bus)
        {
            if (bus == null)
                return;

            bool removed;
            lock (_sync)
            {
                removed = _liveBuses.Remove(bus);
            }

            if (removed)
                LiveBusesChanged?.Invoke();
        }

        public static void Record(
            long sequenceId,
            string eventTypeName,
            string key,
            string source,
            string payload,
            bool isSignal,
            int hopDepth = 0)
        {
            var entry = new EventMonitorRecord(
                sequenceId,
                DateTime.Now.ToString("HH:mm:ss.fff"),
                eventTypeName,
                key,
                source,
                payload,
                isSignal,
                hopDepth);

            lock (_sync)
            {
                if (_records.Count >= Capacity)
                    _records.RemoveAt(0);
                _records.Add(entry);
            }

            Recorded?.Invoke(entry);
        }

        public static void Clear()
        {
            lock (_sync)
            {
                _records.Clear();
            }
        }

        public static bool TryFireSignal(string key, string payload = null, string source = "WWEventStudio")
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            IEventBus[] snapshot;
            lock (_sync)
            {
                if (_liveBuses.Count == 0)
                    return false;
                snapshot = _liveBuses.ToArray();
            }

            for (int i = 0; i < snapshot.Length; i++)
                snapshot[i]?.EmitSignal(key, source, payload);
            return true;
        }
    }
}
