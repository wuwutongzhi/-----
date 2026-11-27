using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    [CreateAssetMenu(fileName = "DialogueDatabase", menuName = "WWDialogue/Dialogue Database")]
    public sealed class DialogueDatabase : ScriptableObject
    {
        [SerializeField] private List<DialogueCharacter> _characters = new List<DialogueCharacter>();
        [SerializeField] private List<DialogueEntry> _entries = new List<DialogueEntry>();

        public IReadOnlyList<DialogueCharacter> Characters => _characters;
        public IReadOnlyList<DialogueEntry> Entries => _entries;

        public DialogueCharacter FindCharacterById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            for (int i = 0; i < _characters.Count; i++)
            {
                var c = _characters[i];
                if (c != null && string.Equals(c.Id, id, StringComparison.Ordinal))
                    return c;
            }
            return null;
        }

        public DialogueEntry FindEntryById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e != null && string.Equals(e.Id, id, StringComparison.Ordinal))
                    return e;
            }
            return null;
        }
    }
}
