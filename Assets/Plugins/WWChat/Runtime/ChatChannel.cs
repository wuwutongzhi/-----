using System.Collections.Generic;
using UnityEngine;

namespace WWChat
{
    public sealed class ChatChannel : ScriptableObject
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private ChatChannelKind _kind = ChatChannelKind.Direct;
        [SerializeField] private string _title = string.Empty;
        [SerializeField] private Sprite _groupIcon;
        [SerializeField] private ChatContact _primaryContact;
        [SerializeField] private List<ChatContact> _members = new List<ChatContact>();
        [SerializeField] private bool _allowFreeStamp = true;
        [SerializeField, Tooltip("Uncheck to hide this friend/channel initially so the player can discover and add them via Search.")]
        private bool _unlockedByDefault = true;

        public string Id => _id;
        public ChatChannelKind Kind => _kind;
        public Sprite GroupIcon => _groupIcon;
        public ChatContact PrimaryContact => _primaryContact;
        public IReadOnlyList<ChatContact> Members => _members;
        public bool AllowFreeStamp => _allowFreeStamp;
        public bool UnlockedByDefault => _unlockedByDefault;

        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_title))
                    return _title;
                if (_kind == ChatChannelKind.Direct && _primaryContact != null)
                    return _primaryContact.DisplayName;
                return name;
            }
        }

        public Sprite DisplayIcon
        {
            get
            {
                if (_kind == ChatChannelKind.Group)
                    return _groupIcon != null ? _groupIcon : (_primaryContact != null ? _primaryContact.DefaultAvatar : null);
                return _primaryContact != null ? _primaryContact.DefaultAvatar : _groupIcon;
            }
        }
    }
}
