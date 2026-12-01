using System;
using System.Collections.Generic;
using UnityEngine;

namespace DesktopGame
{
    public sealed class AnonymousThreadContent : ScriptableObject
    {
        [SerializeField] private string _board;
        [SerializeField] private AnonymousThreadPost[] _posts;

        public string Board => _board;
        public IReadOnlyList<AnonymousThreadPost> Posts => _posts;
    }

    [Serializable]
    public sealed class AnonymousThreadPost
    {
        [SerializeField] private int _number;
        [SerializeField] private string _author;
        [SerializeField] private string _timestamp;
        [SerializeField] private int _quote;
        [SerializeField, TextArea(2, 6)] private string _body;
        [SerializeField] private Sprite _attachment;
        [SerializeField] private string _attachmentName;

        public int Number => _number;
        public string Author => _author;
        public string Timestamp => _timestamp;
        public int Quote => _quote;
        public string Body => _body;
        public Sprite Attachment => _attachment;
        public string AttachmentName => _attachmentName;

        internal AnonymousThreadPost(int number, string author, string timestamp, string body)
        {
            _number = number;
            _author = author;
            _timestamp = timestamp;
            _body = body;
        }
    }
}
