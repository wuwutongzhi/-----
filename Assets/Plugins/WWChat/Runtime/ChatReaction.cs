using System.Collections.Generic;
using UnityEngine;

namespace WWChat
{
    /// <summary>
    /// Player-initiated stamp reaction rule (Minamisan-style free interaction when no scripted thread is waiting).
    /// Supports matching a specific stamp, a stamp category tag, or any fallback, with conditions, weight, multi-message replies, and optional thread trigger.
    /// </summary>
    public sealed class ChatReaction : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private ChatChannel _channel;
        [SerializeField] private ChatStampMatchMode _matchMode = ChatStampMatchMode.SpecificStamp;
        [SerializeField] private ChatStamp _stamp;
        [SerializeField] private string _categoryTag = string.Empty;
        [SerializeField] private int _priority = 100;
        [SerializeField, Min(1)] private int _weight = 1;
        [SerializeField] private bool _avoidImmediateRepeat = true;
        [SerializeField] private List<ChatCondition> _conditions = new List<ChatCondition>();
        [SerializeField] private List<ChatMessageNode> _replies = new List<ChatMessageNode>();
        [SerializeField] private List<ChatEffect> _effects = new List<ChatEffect>();
        [SerializeField, Tooltip("Optional: chain into a full scripted ChatThread after sending these replies.")]
        private string _triggerThreadId = string.Empty;

        public string Id => _id;
        public string Title => string.IsNullOrWhiteSpace(_title) ? name : _title;
        public ChatChannel Channel => _channel;
        public ChatStampMatchMode MatchMode => _matchMode;
        public ChatStamp Stamp => _stamp;
        public string CategoryTag => _categoryTag;
        public int Priority => _priority;
        public int Weight => Mathf.Max(1, _weight);
        public bool AvoidImmediateRepeat => _avoidImmediateRepeat;
        public IReadOnlyList<ChatCondition> Conditions => _conditions;
        public IReadOnlyList<ChatMessageNode> Replies => _replies;
        public IReadOnlyList<ChatEffect> Effects => _effects;
        public string TriggerThreadId => _triggerThreadId;

        public bool MatchesStamp(ChatStamp sent)
        {
            if (sent == null)
                return false;

            return _matchMode switch
            {
                ChatStampMatchMode.SpecificStamp => _stamp == sent,
                ChatStampMatchMode.CategoryTag => !string.IsNullOrWhiteSpace(_categoryTag) &&
                    string.Equals(sent.CategoryTag, _categoryTag.Trim(), System.StringComparison.OrdinalIgnoreCase),
                ChatStampMatchMode.AnyFallback => true,
                _ => false
            };
        }
    }
}
