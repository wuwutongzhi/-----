using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    [Serializable]
    public sealed class DesktopAppSaveState
    {
        public List<string> UnlockedIds = new();
    }

    public sealed class DesktopAppStore : ISaveable<DesktopAppSaveState>, IDisposable
    {
        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);

        public string SaveId => "desktop_apps";
        public event Action Changed;

        public DesktopAppStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager;
            _registration = _saveManager.Register(this);
        }

        public bool IsUnlocked(string appId) => _unlocked.Contains(appId);

        public UniTask<bool> UnlockAsync(string appId)
        {
            if (string.IsNullOrWhiteSpace(appId))
                return UniTask.FromResult(false);

            if (_unlocked.Add(appId))
                Changed?.Invoke();
            else if (!_saveManager.HasUnsavedChanges)
                return UniTask.FromResult(true);

            return _saveManager.CommitChangeAsync("unlock desktop app");
        }

        public DesktopAppSaveState CaptureState() => new() { UnlockedIds = new List<string>(_unlocked) };

        public void RestoreState(DesktopAppSaveState state)
        {
            _unlocked.Clear();
            if (state?.UnlockedIds != null)
                foreach (string id in state.UnlockedIds)
                    if (!string.IsNullOrWhiteSpace(id))
                        _unlocked.Add(id);

            Changed?.Invoke();
        }

        public void Dispose() => _registration.Dispose();
    }
}
