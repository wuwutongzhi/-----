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
    }
}
