using System;
using System.Collections.Generic;
using System.Globalization;

namespace DesktopGame
{
    public sealed class AnonymousThreadSession
    {
        internal const int ReplyLimit = 300;

        private readonly List<AnonymousThreadPost> _replies = new();
        private readonly string _author = Guid.NewGuid().ToString("N").Substring(0, 8);

        internal IReadOnlyList<AnonymousThreadPost> Replies => _replies;
        internal event Action ReplyAdded;

        internal void AddReply(int lastOriginalNumber, string body)
        {
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd(ddd) HH:mm:ss",
                CultureInfo.GetCultureInfo("zh-CN"));
            var reply = new AnonymousThreadPost(lastOriginalNumber + _replies.Count + 1, _author, timestamp, body);
            _replies.Add(reply);
            ReplyAdded?.Invoke();
        }
    }
}
