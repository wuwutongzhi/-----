using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWChat
{
    [CreateAssetMenu(fileName = "ChatDatabase", menuName = "WWChat/Chat Database")]
    public sealed class ChatDatabase : ScriptableObject
    {
        [SerializeField] private List<ChatContact> _contacts = new List<ChatContact>();
        [SerializeField] private List<ChatStamp> _stamps = new List<ChatStamp>();
        [SerializeField] private List<ChatChannel> _channels = new List<ChatChannel>();
        [SerializeField] private List<ChatThread> _threads = new List<ChatThread>();
        [SerializeField] private List<ChatReaction> _reactions = new List<ChatReaction>();

        public IReadOnlyList<ChatContact> Contacts => _contacts;
        public IReadOnlyList<ChatStamp> Stamps => _stamps;
        public IReadOnlyList<ChatChannel> Channels => _channels;
        public IReadOnlyList<ChatThread> Threads => _threads;
        public IReadOnlyList<ChatReaction> Reactions => _reactions;

        public ChatContact PlayerContact
        {
            get
            {
                for (int i = 0; i < _contacts.Count; i++)
                {
                    if (_contacts[i] != null && _contacts[i].IsPlayer)
                        return _contacts[i];
                }
                return null;
            }
        }

        public ChatContact FindContactById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (int i = 0; i < _contacts.Count; i++)
                if (_contacts[i] != null && string.Equals(_contacts[i].Id, id, StringComparison.Ordinal))
                    return _contacts[i];
            return null;
        }

        public ChatStamp FindStampById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (int i = 0; i < _stamps.Count; i++)
                if (_stamps[i] != null && string.Equals(_stamps[i].Id, id, StringComparison.Ordinal))
                    return _stamps[i];
            return null;
        }

        public ChatChannel FindChannelById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (int i = 0; i < _channels.Count; i++)
                if (_channels[i] != null && string.Equals(_channels[i].Id, id, StringComparison.Ordinal))
                    return _channels[i];
            return null;
        }

        public ChatThread FindThreadById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (int i = 0; i < _threads.Count; i++)
                if (_threads[i] != null && string.Equals(_threads[i].Id, id, StringComparison.Ordinal))
                    return _threads[i];
            return null;
        }

        public ChatReaction FindReactionById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (int i = 0; i < _reactions.Count; i++)
                if (_reactions[i] != null && string.Equals(_reactions[i].Id, id, StringComparison.Ordinal))
                    return _reactions[i];
            return null;
        }
    }
}
