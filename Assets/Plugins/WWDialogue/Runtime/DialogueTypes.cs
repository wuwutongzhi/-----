using System;
using UnityEngine;

namespace WWDialogue
{
    /// <summary>
    /// Controls how a conversation or a specific line is presented to the player.
    /// </summary>
    public enum DialoguePresentationStyle
    {
        /// <summary>Line-only: inherit the conversation's default style.</summary>
        Inherit = 0,
        /// <summary>Classic bottom dialogue box (story, narration, item inspection).</summary>
        DialogueBox = 1,
        /// <summary>Speech bubble anchored above the speaker's 3D head/anchor.</summary>
        SpeechBubble = 2,
        /// <summary>Non-blocking lightweight subtitle/bark that auto-fades while moving.</summary>
        BarkSubtitle = 3,
        /// <summary>3D world-space floating text (e.g. MiSide-style diegetic scene text).</summary>
        WorldSpaceText = 4,
        /// <summary>Inner monologue / thought style.</summary>
        Thought = 5,
        /// <summary>Host-defined custom style matched by CustomStyleKey (e.g. toast, chat app).</summary>
        Custom = 6
    }

    /// <summary>
    /// Controls what happens if a new dialogue request arrives while another dialogue is active.
    /// </summary>
    public enum DialogueInterruptPolicy
    {
        /// <summary>Refuse the new request if any dialogue is currently playing.</summary>
        RejectIfBusy = 0,
        /// <summary>Interrupt only if the new request has strictly higher priority or the active one is non-blocking.</summary>
        InterruptLowerPriority = 1,
        /// <summary>Always cancel the active dialogue and start this one immediately.</summary>
        AlwaysInterrupt = 2
    }

    public enum DialogueConditionKind
    {
        EventCompleted = 0,
        EventNotCompleted = 1,
        EntryCompleted = 2,
        EntryNotCompleted = 3,
        AffinityAtLeast = 4,
        AffinityAtMost = 5,
        CustomFlag = 6
    }

    [Serializable]
    public sealed class DialogueKeyPreset
    {
        [SerializeField] private string _key = string.Empty;
        [SerializeField] private string _displayName = string.Empty;

        public string Key => _key;
        public string DisplayName => _displayName;

        public string Label => string.IsNullOrWhiteSpace(_displayName)
            ? _key
            : string.Equals(_displayName, _key, StringComparison.OrdinalIgnoreCase)
                ? _displayName
                : $"{_displayName} ({_key})";

        public DialogueKeyPreset() { }

        public DialogueKeyPreset(string key, string displayName = null)
        {
            _key = key ?? string.Empty;
            _displayName = displayName ?? string.Empty;
        }
    }

    [Serializable]
    public sealed class DialogueCondition
    {
        [SerializeField] private DialogueConditionKind _kind = DialogueConditionKind.EventCompleted;
        [SerializeField] private string _key = string.Empty;
        [SerializeField] private string _stringValue = string.Empty;
        [SerializeField] private DialogueCharacter _character;
        [SerializeField] private int _intValue;

        public DialogueConditionKind Kind => _kind;
        public string Key => _key;
        public string StringValue => _stringValue;
        public DialogueCharacter Character => _character;
        public int IntValue => _intValue;

        public DialogueCondition() { }

        public static DialogueCondition EventCompleted(string eventKey) => new()
        {
            _kind = DialogueConditionKind.EventCompleted,
            _key = eventKey ?? string.Empty
        };

        public static DialogueCondition EntryCompleted(string entryId) => new()
        {
            _kind = DialogueConditionKind.EntryCompleted,
            _key = entryId ?? string.Empty
        };

        public static DialogueCondition CustomFlag(string flagKey, string expectedValue) => new()
        {
            _kind = DialogueConditionKind.CustomFlag,
            _key = flagKey ?? string.Empty,
            _stringValue = expectedValue ?? string.Empty
        };
    }

    /// <summary>
    /// Resolved runtime snapshot for the currently active dialogue line.
    /// </summary>
    public readonly struct DialogueLineContext
    {
        public DialogueService Service { get; }
        public DialogueConversation Conversation { get; }
        public string EntryId { get; }
        public DialogueLine Line { get; }
        public int LineIndex { get; }
        public int LineCount { get; }
        public DialoguePresentationStyle EffectiveStyle { get; }
        public string EffectiveCustomStyleKey { get; }
        public IDialogueActor SpeakerActor { get; }
        public Transform WorldAnchor { get; }
        public bool IsBlocking { get; }
        public bool AutoAdvance { get; }
        public float AutoDuration { get; }
        public string DisplaySpeakerName { get; }
        public string DisplayText { get; }

        public bool HasMoreLines => LineIndex + 1 < LineCount;

        public DialogueLineContext(
            DialogueService service,
            DialogueConversation conversation,
            string entryId,
            DialogueLine line,
            int lineIndex,
            int lineCount,
            DialoguePresentationStyle effectiveStyle,
            string effectiveCustomStyleKey,
            IDialogueActor speakerActor,
            Transform worldAnchor,
            bool isBlocking,
            bool autoAdvance,
            float autoDuration,
            string displaySpeakerName = null,
            string displayText = null)
        {
            Service = service;
            Conversation = conversation;
            EntryId = entryId;
            Line = line;
            LineIndex = lineIndex;
            LineCount = lineCount;
            EffectiveStyle = effectiveStyle;
            EffectiveCustomStyleKey = effectiveCustomStyleKey;
            SpeakerActor = speakerActor;
            WorldAnchor = worldAnchor;
            IsBlocking = isBlocking;
            AutoAdvance = autoAdvance;
            AutoDuration = autoDuration;
            DisplaySpeakerName = displaySpeakerName ?? (line?.Speaker != null ? (string.IsNullOrWhiteSpace(line.Speaker.DisplayName) ? line.Speaker.name : line.Speaker.DisplayName) : string.Empty);
            DisplayText = displayText ?? (line?.Text ?? string.Empty);
        }
    }
}
