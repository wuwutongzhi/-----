using UnityEngine;

namespace WWChat
{
    public sealed class ChatStamp : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _label = string.Empty;
        [SerializeField] private string _categoryTag = "日常";
        [SerializeField] private Sprite _sprite;
        [SerializeField] private bool _unlockedByDefault = true;

        public string Id => _id;
        public string Label => string.IsNullOrWhiteSpace(_label) ? name : _label;
        public string CategoryTag => string.IsNullOrWhiteSpace(_categoryTag) ? "日常" : _categoryTag.Trim();
        public Sprite Sprite => _sprite;
        public bool UnlockedByDefault => _unlockedByDefault;
    }
}
