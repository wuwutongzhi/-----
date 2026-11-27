using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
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
        [SerializeField] private string _groupTag = "默认";
        [SerializeField] private DialogueTrigger _triggers = DialogueTrigger.Click;
        [SerializeField] private string _triggerEventKey = string.Empty;
        [SerializeField] private int _priority = 100;
        [SerializeField, Min(0)] private int _playLimit;
        [SerializeField, Min(0)] private int _weight = 1;
        [SerializeField] private bool _avoidImmediateRepeat = true;
        [SerializeField] private DialogueInterruptPolicy _interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority;
        [SerializeField] private List<DialogueCondition> _conditions = new List<DialogueCondition>();
        [SerializeField] private DialogueConversation _conversation;

        public string Id => _id;
        public DialogueCharacter Owner => _owner;
        public string GroupTag => string.IsNullOrWhiteSpace(_groupTag) ? "默认" : _groupTag;
        public DialogueTrigger Triggers => _triggers;
        public string TriggerEventKey => _triggerEventKey;
        public int Priority => _priority;
        public int PlayLimit => _playLimit;
        public int Weight => _weight;
        public bool AvoidImmediateRepeat => _avoidImmediateRepeat;
        public DialogueInterruptPolicy InterruptPolicy => _interruptPolicy;
        public IReadOnlyList<DialogueCondition> Conditions => _conditions;
        public DialogueConversation Conversation => _conversation;
    }
}
