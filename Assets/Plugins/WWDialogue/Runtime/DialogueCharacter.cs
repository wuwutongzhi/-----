using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    public sealed class DialogueCharacter : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField] private Color _accentColor = new Color(0.92f, 0.78f, 0.53f, 1f);
        [SerializeField] private Sprite _portrait;
        [SerializeField] private List<DialogueKeyPreset> _expressions = new List<DialogueKeyPreset>();
        [SerializeField] private List<DialogueKeyPreset> _actions = new List<DialogueKeyPreset>();
        [SerializeField, HideInInspector] private string _keySyncSourceGuid = string.Empty;

        public string Id => _id;
        public string DisplayName => _displayName;
        public Color AccentColor => _accentColor;
        public Sprite Portrait => _portrait;
        public IReadOnlyList<DialogueKeyPreset> Expressions => _expressions;
        public IReadOnlyList<DialogueKeyPreset> Actions => _actions;
        public string KeySyncSourceGuid => _keySyncSourceGuid;

        public bool HasExpressionKey(string key) => ContainsKey(_expressions, key);
        public bool HasActionKey(string key) => ContainsKey(_actions, key);

        public string GetExpressionLabel(string key) => FindLabel(_expressions, key);
        public string GetActionLabel(string key) => FindLabel(_actions, key);

        private static bool ContainsKey(List<DialogueKeyPreset> list, string key)
        {
            if (string.IsNullOrWhiteSpace(key) || list == null)
                return false;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].Key, key, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string FindLabel(List<DialogueKeyPreset> list, string key)
        {
            if (string.IsNullOrWhiteSpace(key) || list == null)
                return key ?? string.Empty;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].Key, key, System.StringComparison.OrdinalIgnoreCase))
                    return string.IsNullOrWhiteSpace(list[i].DisplayName) ? list[i].Key : list[i].DisplayName;
            }
            return key;
        }
    }
}
