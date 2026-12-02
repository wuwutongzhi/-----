using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWEvent
{
    [Serializable]
    public sealed class EventDefinition
    {
        [SerializeField] private string _key = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField] private string _category = string.Empty;
        [SerializeField] private EventKind _kind = EventKind.Event;
        [SerializeField, TextArea(2, 4)] private string _description = string.Empty;
        [SerializeField] private string _payloadSchema = string.Empty;
        [SerializeField] private string _defaultTestPayload = string.Empty;

        public string Key => _key;
        public string DisplayName => _displayName;
        public string Category => _category;
        public EventKind Kind => _kind;
        public string Description => _description;
        public string PayloadSchema => _payloadSchema;
        public string DefaultTestPayload => _defaultTestPayload;

        public string Label => string.IsNullOrWhiteSpace(_displayName)
            ? _key
            : string.Equals(_displayName, _key, StringComparison.OrdinalIgnoreCase)
                ? _key
                : $"{_displayName} ({_key})";

        public EventDefinition() { }

        public EventDefinition(
            string key,
            string displayName,
            EventKind kind,
            string category = null,
            string description = null,
            string payloadSchema = null,
            string defaultTestPayload = null)
        {
            _key = key?.Trim() ?? string.Empty;
            _displayName = displayName?.Trim() ?? string.Empty;
            _kind = kind;
            _category = category?.Trim() ?? string.Empty;
            _description = description?.Trim() ?? string.Empty;
            _payloadSchema = payloadSchema?.Trim() ?? string.Empty;
            _defaultTestPayload = defaultTestPayload?.Trim() ?? string.Empty;
        }
    }

    [Serializable]
    public sealed class EventReactionRule
    {
        [SerializeField] private string _id = string.Empty;
        [SerializeField] private bool _enabled = true;
        [SerializeField] private string _whenSignalKey = string.Empty;
        [SerializeField] private string _emitSignalKey = string.Empty;
        [SerializeField] private bool _forwardPayload = true;
        [SerializeField] private string _overridePayload = string.Empty;
        [SerializeField] private string _note = string.Empty;

        public string Id => _id;
        public bool Enabled => _enabled;
        public string WhenSignalKey => _whenSignalKey;
        public string EmitSignalKey => _emitSignalKey;
        public bool ForwardPayload => _forwardPayload;
        public string OverridePayload => _overridePayload;
        public string Note => _note;

        public EventReactionRule() { }

        public EventReactionRule(
            string id,
            string whenSignalKey,
            string emitSignalKey,
            bool enabled = true,
            bool forwardPayload = true,
            string overridePayload = null,
            string note = null)
        {
            _id = id?.Trim() ?? string.Empty;
            _whenSignalKey = whenSignalKey?.Trim() ?? string.Empty;
            _emitSignalKey = emitSignalKey?.Trim() ?? string.Empty;
            _enabled = enabled;
            _forwardPayload = forwardPayload;
            _overridePayload = overridePayload?.Trim() ?? string.Empty;
            _note = note?.Trim() ?? string.Empty;
        }
    }

    [CreateAssetMenu(fileName = "EventCatalog", menuName = "WW/Event/Event Catalog")]
    public sealed class EventCatalog : ScriptableObject
    {
        [SerializeField] private List<EventDefinition> _events = new List<EventDefinition>();
        [SerializeField] private List<EventReactionRule> _reactionRules = new List<EventReactionRule>();

        private Dictionary<string, EventDefinition> _lookup;
        private int _lookupCount = -1;

        public IReadOnlyList<EventDefinition> Events => _events;
        public IReadOnlyList<EventReactionRule> ReactionRules => _reactionRules;

        private void OnEnable()
        {
            InvalidateLookup();
        }

        public void InvalidateLookup()
        {
            _lookup = null;
            _lookupCount = -1;
        }

        public bool TryGetEvent(string key, out EventDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(key))
                return false;

            EnsureLookup();
            if (_lookup.TryGetValue(key.Trim(), out definition))
                return true;

            // In case inspector modified keys in place without changing Count.
            string trimmed = key.Trim();
            for (int i = 0; i < _events.Count; i++)
            {
                var item = _events[i];
                if (item != null && string.Equals(item.Key?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    InvalidateLookup();
                    definition = item;
                    return true;
                }
            }
            return false;
        }

        public List<EventDefinition> GetByKind(EventKind kind)
        {
            var result = new List<EventDefinition>();
            for (int i = 0; i < _events.Count; i++)
            {
                var item = _events[i];
                if (item != null && item.Kind == kind && !string.IsNullOrWhiteSpace(item.Key))
                    result.Add(item);
            }
            return result;
        }

        public void GetMatchingReactionRules(string signalKey, List<EventReactionRule> results)
        {
            if (results == null)
                return;
            results.Clear();
            if (string.IsNullOrWhiteSpace(signalKey))
                return;

            string trimmed = signalKey.Trim();
            for (int i = 0; i < _reactionRules.Count; i++)
            {
                var rule = _reactionRules[i];
                if (rule != null &&
                    rule.Enabled &&
                    !string.IsNullOrWhiteSpace(rule.WhenSignalKey) &&
                    !string.IsNullOrWhiteSpace(rule.EmitSignalKey) &&
                    string.Equals(rule.WhenSignalKey.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(rule);
                }
            }
        }

        public void SetEntries(IEnumerable<EventDefinition> events, IEnumerable<EventReactionRule> reactionRules = null)
        {
            _events = events != null ? new List<EventDefinition>(events) : new List<EventDefinition>();
            if (reactionRules != null)
                _reactionRules = new List<EventReactionRule>(reactionRules);
            InvalidateLookup();
        }

        private void EnsureLookup()
        {
            if (_lookup != null && _lookupCount == _events.Count)
                return;

            _lookup = new Dictionary<string, EventDefinition>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _events.Count; i++)
            {
                var item = _events[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Key))
                    continue;
                _lookup.TryAdd(item.Key.Trim(), item);
            }
            _lookupCount = _events.Count;
        }
    }
}
