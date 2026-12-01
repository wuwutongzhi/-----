using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    [Serializable]
    public sealed class XSiteLikeSaveState
    {
        public List<string> PostIds = new();
    }

    public sealed class XSiteLikeStore : ISaveable<XSiteLikeSaveState>, IDisposable
    {
        private readonly GameSaveManager _save;
        private readonly IDisposable _registration;
        private readonly HashSet<string> _liked = new(StringComparer.Ordinal);

        public string SaveId => "x_site_likes";
        public event Action Changed;

        public XSiteLikeStore(GameSaveManager save)
        {
            _save = save;
            _registration = save.Register(this);
        }

        public bool IsLiked(string postId) => _liked.Contains(postId);

        public async UniTask ToggleAsync(string postId)
        {
            if (!_liked.Add(postId))
                _liked.Remove(postId);

            Changed?.Invoke();
            await _save.CommitChangeAsync("toggle X like");
        }

        public XSiteLikeSaveState CaptureState() => new() { PostIds = new List<string>(_liked) };

        public void RestoreState(XSiteLikeSaveState state)
        {
            _liked.Clear();
            if (state?.PostIds != null)
                _liked.UnionWith(state.PostIds);

            Changed?.Invoke();
        }

        public void Dispose() => _registration.Dispose();
    }
}
