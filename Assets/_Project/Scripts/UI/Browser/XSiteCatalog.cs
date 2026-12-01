using System;
using System.Collections.Generic;
using UnityEngine;

namespace DesktopGame
{
    [Serializable]
    public sealed class XSiteProfile
    {
        public string Id;
        public string Name;
        public Sprite Avatar;
        public Sprite Cover;
        [TextArea] public string Bio;

        public string Handle => "@" + Id;
    }

    [Serializable]
    public sealed class XSitePost
    {
        public string Id;
        public string AuthorId;
        public string TimeLabel;
        [TextArea] public string Text;
        public Sprite Photo;
        [Min(0)] public int Likes;
    }

    [CreateAssetMenu(menuName = "Desktop Game/Browser/X Site Catalog")]
    public sealed class XSiteCatalog : ScriptableObject
    {
        [SerializeField] private string _localProfileId;
        [SerializeField] private XSiteProfile[] _profiles;
        [SerializeField] private XSitePost[] _posts;

        public XSiteProfile LocalProfile => FindProfile(_localProfileId);
        public IReadOnlyList<XSiteProfile> Profiles => _profiles;
        public IReadOnlyList<XSitePost> Posts => _posts;

        public XSiteProfile FindProfile(string id)
        {
            id = id?.Trim();
            if (string.IsNullOrEmpty(id))
                return null;

            if (id[0] == '@')
                id = id.Substring(1);

            foreach (var profile in _profiles)
                if (string.Equals(profile.Id, id, StringComparison.OrdinalIgnoreCase))
                    return profile;

            return null;
        }
    }
}
