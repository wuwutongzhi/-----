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
        public List<string> Visited = new();
        public List<string> Favorites = new();
    }

    /// <summary>
    /// Saves browser history, visited links and favorites in the existing browser_history block.
    /// </summary>
    public sealed class BrowserHistoryStore : ISaveable<BrowserHistorySaveState>, IVersionedSaveable, IDisposable
    {
        public const int DefaultMaxEntries = 20;

        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private readonly List<string> _entries = new();
        private readonly HashSet<string> _visited = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _favorites = new();

        public string SaveId => "browser_history";
        public int DataVersion => 1;
        public IReadOnlyList<string> Entries => _entries;
        public IReadOnlyList<string> Favorites => _favorites;

        public event Action Changed;
        public event Action VisitedChanged;
        public event Action FavoritesChanged;

        public BrowserHistoryStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager ?? throw new ArgumentNullException(nameof(saveManager));
            _registration = _saveManager.Register(this);
        }

        public void Dispose()
        {
            _registration?.Dispose();
        }

        public async UniTask<bool> RecordQueryAsync(string query, int maxEntries = DefaultMaxEntries,
            string visitedAddress = null)
        {
            string trimmed = query?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return true;

            int cap = maxEntries > 0 ? maxEntries : DefaultMaxEntries;
            _entries.RemoveAll(item => SameAddress(item, trimmed));
            _entries.Insert(0, trimmed);
            if (_entries.Count > cap)
                _entries.RemoveRange(cap, _entries.Count - cap);

            AddVisited(visitedAddress);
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

        public async UniTask<bool> RemoveQueryAsync(string query)
        {
            if (_entries.RemoveAll(item => SameAddress(item, query)) == 0)
                return true;

            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("remove browser search");
        }

        public bool IsVisited(string address) => _visited.Contains(address);

        public async UniTask<bool> MarkVisitedAsync(string address)
        {
            if (!AddVisited(address))
                return true;

            return await _saveManager.CommitChangeAsync("visit browser link");
        }

        private bool AddVisited(string address)
        {
            if (string.IsNullOrWhiteSpace(address) || !_visited.Add(address.Trim()))
                return false;

            VisitedChanged?.Invoke();
            return true;
        }

        public bool IsFavorite(string address) => _favorites.Exists(item => SameAddress(item, address));

        public async UniTask<bool> ToggleFavoriteAsync(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
                return true;

            address = address.Trim();
            if (_favorites.RemoveAll(item => SameAddress(item, address)) == 0)
                _favorites.Insert(0, address);

            FavoritesChanged?.Invoke();
            return await _saveManager.CommitChangeAsync("toggle browser favorite");
        }

        public BrowserHistorySaveState CaptureState() => new()
        {
            Entries = new List<string>(_entries),
            Visited = new List<string>(_visited),
            Favorites = new List<string>(_favorites)
        };

        public void RestoreState(BrowserHistorySaveState state)
        {
            RestoreEntries(_entries, state?.Entries, DefaultMaxEntries);
            RestoreEntries(_favorites, state?.Favorites);
            _visited.Clear();
            if (state?.Visited != null)
                foreach (string address in state.Visited)
                    if (!string.IsNullOrWhiteSpace(address))
                        _visited.Add(address.Trim());

            Changed?.Invoke();
            VisitedChanged?.Invoke();
            FavoritesChanged?.Invoke();
        }

        private static void RestoreEntries(List<string> destination, List<string> source, int cap = int.MaxValue)
        {
            destination.Clear();
            if (source == null)
                return;

            foreach (string value in source)
            {
                if (destination.Count >= cap)
                    break;
                string entry = value?.Trim();
                if (!string.IsNullOrEmpty(entry) && !destination.Exists(item => SameAddress(item, entry)))
                    destination.Add(entry);
            }
        }

        private static bool SameAddress(string left, string right) =>
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
