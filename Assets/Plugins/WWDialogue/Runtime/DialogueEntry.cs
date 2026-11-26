using System;
using UnityEngine;

namespace WWDialogue
{
    public enum DialogueCategory
    {
        First,
        Second,
        Daily,
        AfterEvent,
        Story
    }

    [Flags]
    public enum DialogueTrigger
    {
        None = 0,
        Proximity = 1,
        Click = 2,
        Event = 4
    }

    [Serializable]
    public sealed class DialogueEntry
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private DialogueCharacter _owner;
        [SerializeField] private DialogueCategory _category;
        [SerializeField] private DialogueTrigger _triggers = DialogueTrigger.Click;
        [SerializeField] private string _requiredEventKey = string.Empty;
        [SerializeField] private DialogueCharacter _affinityCharacter;
        [SerializeField] private int _minimumAffinity;
        [SerializeField] private string _triggerEventKey = string.Empty;
        [SerializeField] private int _priority;
        [SerializeField, Min(0)] private int _playLimit;
        [SerializeField, Min(0)] private int _weight = 1;
        [SerializeField] private string _requiredCompletedEntryId = string.Empty;
        [SerializeField] private DialogueConversation _conversation;

        public string Id => _id;
        public DialogueCharacter Owner => _owner;
        public DialogueCategory Category => _category;
        public DialogueTrigger Triggers => _triggers;
        public string RequiredEventKey => _requiredEventKey;
        public DialogueCharacter AffinityCharacter => _affinityCharacter;
        public int MinimumAffinity => _minimumAffinity;
        public string TriggerEventKey => _triggerEventKey;
        public int Priority => _priority;
        public int PlayLimit => _playLimit;
        public int Weight => _weight;
        public string RequiredCompletedEntryId => _requiredCompletedEntryId;
        public DialogueConversation Conversation => _conversation;
    }
}
