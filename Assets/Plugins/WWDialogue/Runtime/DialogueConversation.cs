using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    public sealed class DialogueConversation : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private List<DialogueLine> _lines = new List<DialogueLine>();

        public string Id => _id;
        public string Title => _title;
        public IReadOnlyList<DialogueLine> Lines => _lines;
    }
}
