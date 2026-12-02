using System;
using System.Collections.Generic;

namespace WWEvent
{
    /// <summary>
    /// Thin read-only blackboard query surface ("what is the world state right now?").
    /// Forward reads to authoritative domain stores without duplicating persistent save data.
    /// </summary>
    public interface IStateBlackboard
    {
        bool IsEventCompleted(string key);
        bool HasFlag(string key);
        string GetFlag(string key);
        bool MatchesFlag(string key, string expectedValue);
        int GetStat(string key);
    }

    public interface IMutableStateBlackboard : IStateBlackboard
    {
        void MarkEventCompleted(string key);
        void SetFlag(string key, string value);
        void SetStat(string key, int value);
        void AddStat(string key, int delta);
    }

    public sealed class StateBlackboard : IMutableStateBlackboard
    {
        private readonly Dictionary<string, Func<string>> _flagProviders = new Dictionary<string, Func<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Prefix, Func<string, string> Getter)> _flagPrefixProviders = new List<(string, Func<string, string>)>();
        private readonly Dictionary<string, Action<string>> _flagSetters = new Dictionary<string, Action<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Prefix, Action<string, string> Setter)> _flagPrefixSetters = new List<(string, Action<string, string>)>();

        private readonly Dictionary<string, Func<int>> _statProviders = new Dictionary<string, Func<int>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Action<int>> _statSetters = new Dictionary<string, Action<int>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Func<string, bool>> _eventCheckers = new List<Func<string, bool>>();

        private readonly HashSet<string> _completedEvents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public void RegisterFlagProvider(string key, Func<string> getter)
        {
            if (!string.IsNullOrWhiteSpace(key) && getter != null)
                _flagProviders[key.Trim()] = getter;
        }

        public void RegisterFlagPrefixProvider(string prefix, Func<string, string> getter)
        {
            if (!string.IsNullOrWhiteSpace(prefix) && getter != null)
                _flagPrefixProviders.Add((prefix.Trim(), getter));
        }

        public void RegisterFlagSetter(string key, Action<string> setter)
        {
            if (!string.IsNullOrWhiteSpace(key) && setter != null)
                _flagSetters[key.Trim()] = setter;
        }

        public void RegisterFlagPrefixSetter(string prefix, Action<string, string> setter)
        {
            if (!string.IsNullOrWhiteSpace(prefix) && setter != null)
                _flagPrefixSetters.Add((prefix.Trim(), setter));
        }

        public void RegisterStatProvider(string key, Func<int> getter)
        {
            if (!string.IsNullOrWhiteSpace(key) && getter != null)
                _statProviders[key.Trim()] = getter;
        }

        public void RegisterStatSetter(string key, Action<int> setter)
        {
            if (!string.IsNullOrWhiteSpace(key) && setter != null)
                _statSetters[key.Trim()] = setter;
        }

        public void RegisterEventCompletedChecker(Func<string, bool> checker)
        {
            if (checker != null)
                _eventCheckers.Add(checker);
        }

        public bool IsEventCompleted(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            string trimmed = key.Trim();
            for (int i = 0; i < _eventCheckers.Count; i++)
            {
                if (_eventCheckers[i](trimmed))
                    return true;
            }
            return _completedEvents.Contains(trimmed);
        }

        public void MarkEventCompleted(string key)
        {
            if (!string.IsNullOrWhiteSpace(key))
                _completedEvents.Add(key.Trim());
        }

        public bool HasFlag(string key)
        {
            string value = GetFlag(key);
            return !string.IsNullOrEmpty(value) &&
                   !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(value, "0", StringComparison.Ordinal);
        }

        public string GetFlag(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return string.Empty;

            string trimmed = key.Trim();
            if (_flagProviders.TryGetValue(trimmed, out var getter))
                return getter() ?? string.Empty;

            for (int i = 0; i < _flagPrefixProviders.Count; i++)
            {
                var entry = _flagPrefixProviders[i];
                if (trimmed.StartsWith(entry.Prefix, StringComparison.OrdinalIgnoreCase))
                    return entry.Getter(trimmed.Substring(entry.Prefix.Length)) ?? string.Empty;
            }

            return _flags.TryGetValue(trimmed, out var value) ? (value ?? string.Empty) : string.Empty;
        }

        public bool MatchesFlag(string key, string expectedValue)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            string expected = expectedValue?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(expected))
                return HasFlag(key);

            return string.Equals(GetFlag(key).Trim(), expected, StringComparison.OrdinalIgnoreCase);
        }

        public void SetFlag(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            string trimmed = key.Trim();
            string normalized = value ?? string.Empty;

            if (_flagSetters.TryGetValue(trimmed, out var setter))
            {
                setter(normalized);
                return;
            }

            for (int i = 0; i < _flagPrefixSetters.Count; i++)
            {
                var entry = _flagPrefixSetters[i];
                if (trimmed.StartsWith(entry.Prefix, StringComparison.OrdinalIgnoreCase))
                {
                    entry.Setter(trimmed.Substring(entry.Prefix.Length), normalized);
                    return;
                }
            }

            _flags[trimmed] = normalized;
        }

        public int GetStat(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return 0;

            string trimmed = key.Trim();
            if (_statProviders.TryGetValue(trimmed, out var getter))
                return getter();

            return _stats.TryGetValue(trimmed, out int value) ? value : 0;
        }

        public void SetStat(string key, int value)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            string trimmed = key.Trim();
            if (_statSetters.TryGetValue(trimmed, out var setter))
            {
                setter(value);
                return;
            }

            _stats[trimmed] = value;
        }

        public void AddStat(string key, int delta)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            SetStat(key, GetStat(key) + delta);
        }
    }
}
