using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWChat
{
    [Serializable]
    public sealed class ChatMessageNode
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private ChatMessageKind _kind = ChatMessageKind.Text;
        [SerializeField] private ChatContact _sender;
        [SerializeField] private string _avatarVariantKey = string.Empty;
        [SerializeField, TextArea(2, 5)] private string _text = string.Empty;
        [SerializeField] private ChatStamp _stamp;
        [SerializeField] private Sprite _image;
        [SerializeField] private ChatAttachmentData _attachment = new ChatAttachmentData();

        [Header("Timing & Feel")]
        [SerializeField, Min(0f)] private float _delaySeconds = 0.7f;
        [SerializeField] private bool _showTypingIndicator = true;
        [SerializeField, Min(0f), Tooltip("> 0: automatically recall this message N seconds after sending (tsundere/yandere gag).")]
        private float _recallAfterSeconds;
        [SerializeField] private string _recallNotice = "对方撤回了一条消息";
        [SerializeField] private AudioClip _soundEffect;
        [SerializeField] private string _soundCueId = string.Empty;

        [Header("Effects")]
        [SerializeField] private List<ChatEffect> _effects = new List<ChatEffect>();

        public string Id => _id;
        public ChatMessageKind Kind => _kind;
        public ChatContact Sender => _sender;
        public string AvatarVariantKey => _avatarVariantKey;
        public string Text => _text;
        public ChatStamp Stamp => _stamp;
        public Sprite Image => _image;
        public ChatAttachmentData Attachment => _attachment;
        public float DelaySeconds => Mathf.Max(0f, _delaySeconds);
        public bool ShowTypingIndicator => _showTypingIndicator;
        public float RecallAfterSeconds => Mathf.Max(0f, _recallAfterSeconds);
        public string RecallNotice => string.IsNullOrWhiteSpace(_recallNotice) ? "对方撤回了一条消息" : _recallNotice;
        public AudioClip SoundEffect => _soundEffect;
        public string SoundCueId => _soundCueId;
        public IReadOnlyList<ChatEffect> Effects => _effects;
    }

    [Serializable]
    public sealed class ChatChoiceOption
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _buttonLabel = string.Empty;
        [SerializeField, TextArea(1, 3), Tooltip("Optional. If left empty, sends ButtonLabel as the player's chat bubble.")]
        private string _sendText = string.Empty;
        [SerializeField] private ChatStamp _sendStamp;
        [SerializeField] private string _targetBlockId = string.Empty;
        [SerializeField] private List<ChatCondition> _conditions = new List<ChatCondition>();
        [SerializeField] private List<ChatEffect> _effects = new List<ChatEffect>();

        public string Id => _id;
        public string ButtonLabel => _buttonLabel;
        public string EffectiveSendText => string.IsNullOrWhiteSpace(_sendText) ? _buttonLabel : _sendText;
        public ChatStamp SendStamp => _sendStamp;
        public string TargetBlockId => _targetBlockId;
        public IReadOnlyList<ChatCondition> Conditions => _conditions;
        public IReadOnlyList<ChatEffect> Effects => _effects;
    }

    [Serializable]
    public sealed class ChatStampRoute
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _label = string.Empty;
        [SerializeField] private ChatStampMatchMode _matchMode = ChatStampMatchMode.SpecificStamp;
        [SerializeField] private ChatStamp _stamp;
        [SerializeField] private string _categoryTag = string.Empty;
        [SerializeField] private string _targetBlockId = string.Empty;
        [SerializeField] private List<ChatEffect> _effects = new List<ChatEffect>();

        public string Id => _id;
        public string Label => _label;
        public ChatStampMatchMode MatchMode => _matchMode;
        public ChatStamp Stamp => _stamp;
        public string CategoryTag => _categoryTag;
        public string TargetBlockId => _targetBlockId;
        public IReadOnlyList<ChatEffect> Effects => _effects;

        public bool Matches(ChatStamp sent)
        {
            if (sent == null)
                return false;

            return _matchMode switch
            {
                ChatStampMatchMode.SpecificStamp => _stamp == sent,
                ChatStampMatchMode.CategoryTag => !string.IsNullOrWhiteSpace(_categoryTag) &&
                    string.Equals(sent.CategoryTag, _categoryTag.Trim(), StringComparison.OrdinalIgnoreCase),
                ChatStampMatchMode.AnyFallback => true,
                _ => false
            };
        }
    }

    [Serializable]
    public sealed class ChatBlock
    {
        [SerializeField] private string _id = "root";
        [SerializeField] private string _title = "主线";
        [SerializeField] private List<ChatMessageNode> _messages = new List<ChatMessageNode>();
        [SerializeField] private ChatBlockEndingKind _endingKind = ChatBlockEndingKind.EndThread;
        [SerializeField] private string _nextBlockId = string.Empty;
        [SerializeField] private string _nextThreadId = string.Empty;
        [SerializeField] private List<ChatChoiceOption> _choices = new List<ChatChoiceOption>();
        [SerializeField] private List<ChatStampRoute> _stampRoutes = new List<ChatStampRoute>();
        [SerializeField, Tooltip("Optional subset of allowed stamps for WaitForStamp. Leave empty to allow all unlocked stamps.")]
        private List<ChatStamp> _allowedStamps = new List<ChatStamp>();
        [SerializeField, Min(0f), Tooltip("> 0: if player ignores the reply for N seconds, jump to TimeoutBlockId.")]
        private float _timeoutSeconds;
        [SerializeField] private string _timeoutBlockId = string.Empty;

        public string Id => _id;
        public string Title => string.IsNullOrWhiteSpace(_title) ? _id : _title;
        public IReadOnlyList<ChatMessageNode> Messages => _messages;
        public ChatBlockEndingKind EndingKind => _endingKind;
        public string NextBlockId => _nextBlockId;
        public string NextThreadId => _nextThreadId;
        public IReadOnlyList<ChatChoiceOption> Choices => _choices;
        public IReadOnlyList<ChatStampRoute> StampRoutes => _stampRoutes;
        public IReadOnlyList<ChatStamp> AllowedStamps => _allowedStamps;
        public float TimeoutSeconds => Mathf.Max(0f, _timeoutSeconds);
        public string TimeoutBlockId => _timeoutBlockId;
    }

    /// <summary>
    /// A scripted chat conversation (JINE-style active thread) with flat blocks to support unlimited branching/merging cleanly.
    /// </summary>
    public sealed class ChatThread : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private string _groupTag = "剧情";
        [SerializeField] private ChatChannel _channel;
        [SerializeField] private int _priority = 100;
        [SerializeField, Min(0)] private int _playLimit = 1;
        [SerializeField] private bool _autoDeliverWhenEligible;
        [SerializeField, Tooltip("Optional external event key that actively triggers this thread via ChatService.TryTriggerEvent(eventKey).")]
        private string _triggerEventKey = string.Empty;
        [SerializeField] private List<ChatCondition> _conditions = new List<ChatCondition>();
        [SerializeField] private List<ChatBlock> _blocks = new List<ChatBlock>();

        public string Id => _id;
        public string Title => string.IsNullOrWhiteSpace(_title) ? name : _title;
        public string GroupTag => string.IsNullOrWhiteSpace(_groupTag) ? "剧情" : _groupTag;
        public ChatChannel Channel => _channel;
        public int Priority => _priority;
        public int PlayLimit => _playLimit;
        public bool AutoDeliverWhenEligible => _autoDeliverWhenEligible;
        public string TriggerEventKey => _triggerEventKey;
        public IReadOnlyList<ChatCondition> Conditions => _conditions;
        public IReadOnlyList<ChatBlock> Blocks => _blocks;

        public ChatBlock FindBlock(string blockId)
        {
            if (_blocks == null || _blocks.Count == 0)
                return null;

            if (string.IsNullOrWhiteSpace(blockId))
                return _blocks[0];

            for (int i = 0; i < _blocks.Count; i++)
            {
                if (_blocks[i] != null && string.Equals(_blocks[i].Id, blockId, StringComparison.Ordinal))
                    return _blocks[i];
            }
            return null;
        }
    }
}
