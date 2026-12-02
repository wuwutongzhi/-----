using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using VContainer;
using WWEvent;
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
        private readonly IEventBus _eventBus;
        private readonly IDisposable _registration;
        private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);

        public string SaveId => "desktop_apps";
        public event Action Changed;

        [Inject]
        public DesktopAppStore(GameSaveManager saveManager, IEventBus eventBus = null)
        {
            _saveManager = saveManager;
            _eventBus = eventBus;
            _registration = _saveManager.Register(this);
        }

        public bool IsUnlocked(string appId) => _unlocked.Contains(appId);

        public async UniTask<bool> UnlockAsync(string appId)
        {
            if (string.IsNullOrWhiteSpace(appId))
                return false;

            bool added = _unlocked.Add(appId);
            if (added)
                Changed?.Invoke();
            else if (!_saveManager.HasUnsavedChanges)
                return true;

            bool committed = await _saveManager.CommitChangeAsync("unlock desktop app");
            if (added && committed)
            {
                _eventBus?.Publish(new DesktopAppUnlockedEvent(appId));
                _eventBus?.EmitSignal(DesktopEventKeys.AppUnlocked(appId), nameof(DesktopAppStore), appId);
            }
            return committed;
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
