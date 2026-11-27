using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    [Serializable]
    public sealed class BrowserHistorySaveState
    {
        public List<string> Entries = new();
    }

    /// <summary>
    /// Modular global save participant for in-game browser search history.
    /// Registered into WWSave as an independent global block ("browser_history").
    /// </summary>
    public sealed class BrowserHistoryStore : ISaveable<BrowserHistorySaveState>, IVersionedSaveable, IDisposable
    {
        public const int DefaultMaxEntries = 20;

        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private readonly List<string> _entries = new();

        public string SaveId => "browser_history";
        public int DataVersion => 1;
        public IReadOnlyList<string> Entries => _entries;

        public event Action Changed;

        public BrowserHistoryStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager ?? throw new ArgumentNullException(nameof(saveManager));
            _registration = _saveManager.Register(this);
        }

        public void Dispose()
        {
            _registration?.Dispose();
        }

        public async UniTask<bool> RecordQueryAsync(string query, int maxEntries = DefaultMaxEntries)
        {
            string trimmed = query?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return true;

            int cap = maxEntries > 0 ? maxEntries : DefaultMaxEntries;
            _entries.RemoveAll(item => string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase));
            _entries.Insert(0, trimmed);
            if (_entries.Count > cap)
                _entries.RemoveRange(cap, _entries.Count - cap);

            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("browser search");
        }

        public async UniTask<bool> ClearAsync()
        {
            if (_entries.Count == 0)
                return true;

            _entries.Clear();
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("clear browser history");
        }

        public BrowserHistorySaveState CaptureState() => new()
        {
            Entries = new List<string>(_entries)
        };

        public void RestoreState(BrowserHistorySaveState state)
        {
            _entries.Clear();
            if (state?.Entries != null)
            {
                for (int i = 0; i < state.Entries.Count && _entries.Count < DefaultMaxEntries; i++)
                {
                    string item = state.Entries[i]?.Trim();
                    if (string.IsNullOrEmpty(item))
                        continue;

                    bool exists = false;
                    for (int j = 0; j < _entries.Count; j++)
                    {
                        if (string.Equals(_entries[j], item, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                        _entries.Add(item);
                }
            }

            Changed?.Invoke();
        }
    }
}
