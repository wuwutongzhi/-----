using UnityEngine;

namespace WWDialogue
{
    public sealed class DialogueCharacter : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField] private Sprite _portrait;

        public string Id => _id;
        public string DisplayName => _displayName;
        public Sprite Portrait => _portrait;
    }
}
