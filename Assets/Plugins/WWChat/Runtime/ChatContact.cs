using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWChat
{
    public sealed class ChatContact : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField] private string _accountNumber = string.Empty;
        [SerializeField] private string _bio = string.Empty;
        [SerializeField] private bool _isPlayer;
        [SerializeField] private Color _accentColor = new Color(0.76f, 0.64f, 0.96f, 1f);
        [SerializeField] private Sprite _defaultAvatar;
        [SerializeField] private List<ChatAvatarVariant> _avatarVariants = new List<ChatAvatarVariant>();

        public string Id => _id;
        public string DisplayName => string.IsNullOrWhiteSpace(_displayName) ? name : _displayName;
        public string AccountNumber => _accountNumber;
        public string Bio => _bio;
        public bool IsPlayer => _isPlayer;
        public Color AccentColor => _accentColor;
        public Sprite DefaultAvatar => _defaultAvatar;
        public IReadOnlyList<ChatAvatarVariant> AvatarVariants => _avatarVariants;

        public Sprite ResolveAvatar(string variantKey)
        {
            if (!string.IsNullOrWhiteSpace(variantKey) && _avatarVariants != null)
            {
                for (int i = 0; i < _avatarVariants.Count; i++)
                {
                    var v = _avatarVariants[i];
                    if (v != null && string.Equals(v.Key, variantKey, StringComparison.OrdinalIgnoreCase) && v.Sprite != null)
                        return v.Sprite;
                }
            }

            if (_defaultAvatar != null)
                return _defaultAvatar;

            if (_avatarVariants != null && _avatarVariants.Count > 0)
                return _avatarVariants[0]?.Sprite;

            return null;
        }
    }
}
