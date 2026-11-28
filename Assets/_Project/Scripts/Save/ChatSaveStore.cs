using System;
using Cysharp.Threading.Tasks;
using WWChat;
using WWSave;

namespace DesktopGame
{
    public sealed class ChatSaveStore : ISaveable<ChatSaveData>, IDisposable
    {
        private const float CommitDelay = 0.75f;
        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private ChatService _service;
        private ChatSaveData _snapshot;
        private bool _commitPending;
        private float _commitTimer;

        public string SaveId => "desktop_chat";

        public ChatSaveStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager;
            _registration = _saveManager.Register(this);
        }

        public void Attach(ChatService service)
        {
            _service = service;
            _service.RestoreState(_snapshot);
            _service.StateChanged += ScheduleCommit;
        }

        public void Detach(ChatService service)
        {
            if (_service != service)
                return;

            _service.StateChanged -= ScheduleCommit;
            _snapshot = _service.CaptureState();
            _service = null;
            if (_commitPending)
                Commit();
        }

        public void Tick(float delta)
        {
            if (!_commitPending)
                return;
            _commitTimer -= delta;
            if (_commitTimer <= 0f)
                Commit();
        }

        public ChatSaveData CaptureState() => _service?.CaptureState() ?? _snapshot;

        public void RestoreState(ChatSaveData state)
        {
            _commitPending = false;
            _snapshot = state;
            _service?.RestoreState(state);
        }

        public void Dispose()
        {
            if (_service != null)
                _service.StateChanged -= ScheduleCommit;
            _service = null;
            _registration.Dispose();
        }

        private void ScheduleCommit()
        {
            if (!_saveManager.IsAutoSave)
            {
                Commit();
                return;
            }
            if (_commitPending)
                return;
            _commitPending = true;
            _commitTimer = CommitDelay;
        }

        private void Commit()
        {
            _commitPending = false;
            _saveManager.CommitChangeAsync("chat progress").Forget();
        }
    }
}
