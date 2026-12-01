using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    [Serializable]
    public sealed class XSiteFollowSaveState
    {
        public List<string> ProfileIds = new();
    }

    public sealed class XSiteFollowStore : ISaveable<XSiteFollowSaveState>, IDisposable
    {
        private readonly GameSaveManager _save;
        private readonly IDisposable _registration;
        private readonly HashSet<string> _following = new(StringComparer.OrdinalIgnoreCase);

        public string SaveId => "x_site_follows";
        public event Action Changed;

        public XSiteFollowStore(GameSaveManager save)
        {
            _save = save;
            _registration = save.Register(this);
        }

        public bool IsFollowing(string profileId) => _following.Contains(profileId);

        public async UniTask ToggleAsync(string profileId)
        {
            if (!_following.Add(profileId))
                _following.Remove(profileId);

            Changed?.Invoke();
            await _save.CommitChangeAsync("toggle X follow");
        }

        public XSiteFollowSaveState CaptureState() => new() { ProfileIds = new List<string>(_following) };

        public void RestoreState(XSiteFollowSaveState state)
        {
            _following.Clear();
            if (state?.ProfileIds != null)
                _following.UnionWith(state.ProfileIds);

            Changed?.Invoke();
        }

        public void Dispose() => _registration.Dispose();
    }
}
