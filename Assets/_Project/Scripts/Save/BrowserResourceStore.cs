using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    public sealed class BrowserResourceSaveState
    {
        public List<BrowserResource> Published = new();
        public Dictionary<string, int> Downloads = new(StringComparer.Ordinal);
        public HashSet<string> Favorites = new(StringComparer.Ordinal);
        public HashSet<string> SignedInSites = new(StringComparer.Ordinal);
    }

    public sealed class BrowserResourceStore : ISaveable<BrowserResourceSaveState>, IDisposable
    {
        public const string DefaultSiteId = "fileharbor";
        private readonly GameSaveManager _save;
        private readonly ComputerFileSystemStore _files;
        private readonly IDisposable _registration;
        private BrowserResourceSaveState _state = new();

        public string SaveId => "browser_resources";
        public IReadOnlyList<BrowserResource> Published => _state.Published;
        public event Action Changed;

        public BrowserResourceStore(GameSaveManager save, ComputerFileSystemStore files)
        {
            _save = save;
            _files = files;
            _registration = _save.Register(this);
        }

        public static string SiteOf(BrowserResource resource) =>
            string.IsNullOrEmpty(resource.SiteId) ? DefaultSiteId : resource.SiteId;

        public bool IsSignedIn(string siteId) => _state.SignedInSites.Contains(siteId);

        public bool IsFavorite(string siteId, BrowserResource resource) =>
            _state.Favorites.Contains(ResourceKey(siteId, resource));

        public int DownloadsFor(string siteId, BrowserResource resource) =>
            resource.InitialDownloads + (_state.Downloads.TryGetValue(ResourceKey(siteId, resource), out int count) ? count : 0);

        public bool IsDownloaded(string siteId, BrowserResource resource) =>
            _files.TryGetFile(DownloadId(siteId, resource), out _);

        public async UniTask SetSignedInAsync(string siteId, bool signedIn)
        {
            if (signedIn ? _state.SignedInSites.Add(siteId) : _state.SignedInSites.Remove(siteId))
                await CommitAsync("change browser site sign-in");
        }

        public async UniTask ToggleFavoriteAsync(string siteId, BrowserResource resource)
        {
            var key = ResourceKey(siteId, resource);
            if (!_state.Favorites.Remove(key))
                _state.Favorites.Add(key);
            await CommitAsync("toggle site resource favorite");
        }

        public async UniTask<bool> DownloadAsync(string siteId, BrowserResource resource)
        {
            string resolvedItemId = string.IsNullOrEmpty(resource.ItemId) ? resource.MaterialId : resource.ItemId;
            if (!_files.TryAddWebDownload(DownloadId(siteId, resource), resource.FileName, resource.Extension,
                resource.Text, resource.ImageKey, resource.VideoKey, resource.MaterialId,
                resource.PackRecipeId, resource.PackSummary, resolvedItemId))
                return false;

            string key = ResourceKey(siteId, resource);
            _state.Downloads.TryGetValue(key, out int previousDownloads);
            _state.Downloads[key] = previousDownloads + 1;
            return await CommitAsync("download browser resource");
        }

        public async UniTask<bool> PublishAsync(string siteId, ComputerFileEntry file)
        {
            if (!IsSignedIn(siteId))
                return false;

            _state.Published.Insert(0, new BrowserResource
            {
                Id = Guid.NewGuid().ToString("N"),
                SiteId = siteId,
                FileName = file.BaseName,
                Extension = file.Extension,
                Uploader = "我",
                Description = file.Subtitle,
                Text = file.Content,
                ImageKey = file.ImageKey,
                VideoKey = file.VideoKey,
                ItemId = file.ItemId,
                MaterialId = file.MaterialId,
                PackRecipeId = file.PackRecipeId,
                PackSummary = file.PackSummary
            });
            return await CommitAsync("publish browser resource");
        }

        public BrowserResourceSaveState CaptureState() => new()
        {
            Published = new List<BrowserResource>(_state.Published),
            Downloads = new Dictionary<string, int>(_state.Downloads, StringComparer.Ordinal),
            Favorites = new HashSet<string>(_state.Favorites, StringComparer.Ordinal),
            SignedInSites = new HashSet<string>(_state.SignedInSites, StringComparer.Ordinal)
        };

        public void RestoreState(BrowserResourceSaveState state)
        {
            _state = state ?? new BrowserResourceSaveState();
            _state.Published ??= new List<BrowserResource>();
            _state.Downloads ??= new Dictionary<string, int>(StringComparer.Ordinal);
            _state.Favorites ??= new HashSet<string>(StringComparer.Ordinal);
            _state.SignedInSites ??= new HashSet<string>(StringComparer.Ordinal);
            Changed?.Invoke();
        }

        public void Dispose() => _registration.Dispose();

        private UniTask<bool> CommitAsync(string reason)
        {
            Changed?.Invoke();
            return _save.CommitChangeAsync(reason);
        }

        private static string ResourceKey(string siteId, BrowserResource resource) =>
            siteId == DefaultSiteId ? resource.Id : siteId + "/" + resource.Id;

        private static string DownloadId(string siteId, BrowserResource resource) =>
            "wwweb." + siteId + "." + resource.Id;
    }
}
