using System;
using UnityEngine;

namespace WWChat
{
    public enum ChatChannelKind
    {
        Direct = 0,
        Group = 1
    }

    public enum ChatMessageKind
    {
        Text = 0,
        Stamp = 1,
        Image = 2,
        SystemNotice = 3,
        Attachment = 4
    }

    /// <summary>
    /// Decoupled generic attachment payload (e.g. downloadable file card, link card, gift card).
    /// Carries only opaque string keys and presentation metadata — zero dependency on WWItem or host systems.
    /// </summary>
    [Serializable]
    public sealed class ChatAttachmentData
    {
        [SerializeField] private string _key = string.Empty;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private string _subtitle = string.Empty;
        [SerializeField] private string _category = string.Empty;
        [SerializeField] private Sprite _icon;

        public string Key => _key;
        public string Title => _title;
        public string Subtitle => _subtitle;
        public string Category => _category;
        public Sprite Icon => _icon;
        public bool IsEmpty => string.IsNullOrWhiteSpace(_key) && string.IsNullOrWhiteSpace(_title);

        public ChatAttachmentData() { }

        public ChatAttachmentData(string key, string title, string subtitle = null, string category = null, Sprite icon = null)
        {
            _key = key ?? string.Empty;
            _title = title ?? string.Empty;
            _subtitle = subtitle ?? string.Empty;
            _category = category ?? string.Empty;
            _icon = icon;
        }

        public ChatAttachmentData Clone() => new ChatAttachmentData(_key, _title, _subtitle, _category, _icon);
    }

    public enum ChatBlockEndingKind
    {
        EndThread = 0,
        JumpToBlock = 1,
        JumpToThread = 2,
        WaitForChoice = 3,
        WaitForStamp = 4
    }

    public enum ChatStampMatchMode
    {
        SpecificStamp = 0,
        CategoryTag = 1,
        AnyFallback = 2
    }

    public enum ChatConditionKind
    {
        StatAtLeast = 0,
        StatAtMost = 1,
        FlagEquals = 2,
        FlagNotSet = 3,
        ThreadCompleted = 4,
        ThreadNotCompleted = 5
    }

    public enum ChatEffectKind
    {
        AddStat = 0,
        SetStat = 1,
        SetFlag = 2,
        UnlockStamp = 3,
        EmitSignal = 4,
        SetContactOnline = 5,
        SetContactOffline = 6
    }

    [Serializable]
    public sealed class ChatAvatarVariant
    {
        [SerializeField] private string _key = "default";
        [SerializeField] private string _displayName = "默认";
        [SerializeField] private Sprite _sprite;

        public string Key => _key;
        public string DisplayName => string.IsNullOrWhiteSpace(_displayName) ? _key : _displayName;
        public Sprite Sprite => _sprite;

        public ChatAvatarVariant() { }

        public ChatAvatarVariant(string key, string displayName, Sprite sprite = null)
        {
            _key = key ?? "default";
            _displayName = displayName ?? _key;
            _sprite = sprite;
        }
    }

    [Serializable]
    public sealed class ChatCondition
    {
        [SerializeField] private ChatConditionKind _kind = ChatConditionKind.StatAtLeast;
        [SerializeField] private string _key = string.Empty;
        [SerializeField] private string _stringValue = string.Empty;
        [SerializeField] private int _intValue;

        public ChatConditionKind Kind => _kind;
        public string Key => _key;
        public string StringValue => _stringValue;
        public int IntValue => _intValue;

        public ChatCondition() { }

        public static ChatCondition StatAtLeast(string statKey, int minValue) => new()
        {
            _kind = ChatConditionKind.StatAtLeast,
            _key = statKey ?? string.Empty,
            _intValue = minValue
        };

        public static ChatCondition FlagEquals(string flagKey, string value = "true") => new()
        {
            _kind = ChatConditionKind.FlagEquals,
            _key = flagKey ?? string.Empty,
            _stringValue = value ?? string.Empty
        };

        public static ChatCondition ThreadCompleted(string threadId) => new()
        {
            _kind = ChatConditionKind.ThreadCompleted,
            _key = threadId ?? string.Empty
        };
    }

    [Serializable]
    public sealed class ChatEffect
    {
        [SerializeField] private ChatEffectKind _kind = ChatEffectKind.AddStat;
        [SerializeField] private string _key = string.Empty;
        [SerializeField] private string _stringValue = string.Empty;
        [SerializeField] private int _intValue;
        [SerializeField] private ChatStamp _stamp;

        public ChatEffectKind Kind => _kind;
        public string Key => _key;
        public string StringValue => _stringValue;
        public int IntValue => _intValue;
        public ChatStamp Stamp => _stamp;

        public ChatEffect() { }

        public static ChatEffect AddStat(string statKey, int delta) => new()
        {
            _kind = ChatEffectKind.AddStat,
            _key = statKey ?? string.Empty,
            _intValue = delta
        };

        public static ChatEffect SetFlag(string flagKey, string value = "true") => new()
        {
            _kind = ChatEffectKind.SetFlag,
            _key = flagKey ?? string.Empty,
            _stringValue = value ?? string.Empty
        };

        public static ChatEffect UnlockStamp(ChatStamp stamp) => new()
        {
            _kind = ChatEffectKind.UnlockStamp,
            _stamp = stamp
        };

        public static ChatEffect EmitSignal(string signalKey, string payload = "") => new()
        {
            _kind = ChatEffectKind.EmitSignal,
            _key = signalKey ?? string.Empty,
            _stringValue = payload ?? string.Empty
        };
    }
}
