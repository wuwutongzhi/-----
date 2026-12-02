using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWFrame.Managers.UIManager;
using WWWeb;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Browser")]
    public sealed class BrowserPresenter : DesktopWindowPresenter<BrowserView>, IConfigurable<string>
    {
        [Inject] private IObjectResolver _resolver;
        [Inject] private WebSiteCatalog _catalog;
        [Inject] private BrowserHistoryStore _historyStore;
        [Inject] private DesktopNetworkService _network;

        private WebBrowserSession _session;
        private string _initialTarget;
        private Vector2 _offset;
        private bool _minimized;

        public string CurrentTitle { get; private set; } = "浏览器";
        public event Action<string> TitleChanged;

        public void Configure(string target) => _initialTarget = target;
        public void SetInitialWindowOffset(Vector2 offset) => _offset = offset;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.RectTransform.anchoredPosition += _offset;
            IWebExternalContext externalContext = null;
            if (_resolver != null && _resolver.TryResolve(typeof(IWebExternalContext), out var ctxObj))
                externalContext = ctxObj as IWebExternalContext;
            _session = new WebBrowserSession(_catalog, externalContext);
            _minimized = false;
            var browser = View.Browser;
            browser.Back.onClick.AddListener(Back);
            browser.Forward.onClick.AddListener(Forward);
            browser.Home.onClick.AddListener(Home);
            browser.Search.onClick.AddListener(Search);
            browser.HomeSearch.onClick.AddListener(SearchFromHome);
            browser.History.onClick.AddListener(ToggleHistory);
            browser.Favorite.onClick.AddListener(ToggleFavorite);
            browser.Favorites.onClick.AddListener(ToggleFavorites);
            browser.Address.onSubmit.AddListener(Submit);
            browser.HomeAddress.onSubmit.AddListener(Submit);
            browser.LinkSelected += FollowLink;
            browser.HistorySelected += OpenHistoryEntry;
            browser.HistoryDeleteSelected += DeleteHistoryEntry;
            _historyStore.Changed += OnHistoryChanged;
            _historyStore.VisitedChanged += OnVisitedChanged;
            _historyStore.FavoritesChanged += OnFavoritesChanged;
            _network.Changed += OnNetworkChanged;

            OnNetworkChanged();
        }

        protected override void OnBeforeHide()
        {
            View?.ReleaseWindowSelection();
            View?.Surface.SetPageActive(false);
            base.OnBeforeHide();
        }

        protected override void OnAfterHide()
        {
            _historyStore.Changed -= OnHistoryChanged;
            _historyStore.VisitedChanged -= OnVisitedChanged;
            _historyStore.FavoritesChanged -= OnFavoritesChanged;
            _network.Changed -= OnNetworkChanged;
            if (View != null)
            {
                var browser = View.Browser;
                browser.Back.onClick.RemoveListener(Back);
                browser.Forward.onClick.RemoveListener(Forward);
                browser.Home.onClick.RemoveListener(Home);
                browser.Search.onClick.RemoveListener(Search);
                browser.HomeSearch.onClick.RemoveListener(SearchFromHome);
                browser.History.onClick.RemoveListener(ToggleHistory);
                browser.Favorite.onClick.RemoveListener(ToggleFavorite);
                browser.Favorites.onClick.RemoveListener(ToggleFavorites);
                browser.Address.onSubmit.RemoveListener(Submit);
                browser.HomeAddress.onSubmit.RemoveListener(Submit);
                browser.LinkSelected -= FollowLink;
                browser.HistorySelected -= OpenHistoryEntry;
                browser.HistoryDeleteSelected -= DeleteHistoryEntry;
                View.Surface.ClearPage();
                browser.Clear();
            }
            base.OnAfterHide();
        }

        public override void Restore()
        {
            base.Restore();
            _minimized = false;
            if (View != null)
                View.Surface.SetPageActive(_network.IsConnected && !View.Browser.ShowingList);
        }

        protected override void Minimize()
        {
            _minimized = true;
            View.ReleaseWindowSelection();
            View.Surface.SetPageActive(false);
            base.Minimize();
        }

        private void Search() => SearchFor(View.Browser.Address.text);
        private void SearchFromHome() => SearchFor(View.Browser.HomeAddress.text);
        private void Submit(string query) => SearchFor(query);

        private void SearchFor(string query, bool clickedLink = false)
        {
            if (!_network.IsConnected || string.IsNullOrWhiteSpace(query))
                return;
            var entry = Navigate(query, fromAddressInput: !clickedLink);
            if (entry.Page?.AddressInputOnly != true)
                _historyStore.RecordQueryAsync(query, visitedAddress: clickedLink ? entry.Address : null).Forget();
        }

        private void FollowLink(string target)
        {
            if (_network.IsConnected)
                _historyStore.MarkVisitedAsync(Navigate(target).Address).Forget();
        }

        private void OpenHistoryEntry(string query) => SearchFor(query, clickedLink: true);
        private void DeleteHistoryEntry(string query) => _historyStore.RemoveQueryAsync(query).Forget();

        private WebNavigationEntry Navigate(string target, bool fromAddressInput = false)
        {
            RememberScroll();
            var entry = fromAddressInput ? _session.NavigateAddressInput(target) : _session.Navigate(target);
            Render(entry);
            return entry;
        }

        private void Home()
        {
            if (!_network.IsConnected) return;
            RememberScroll();
            Render(_session.OpenHome());
        }

        private void Back()
        {
            if (!_network.IsConnected) return;
            if (View.Browser.ShowingList)
            {
                CloseList();
                return;
            }
            RememberScroll();
            Render(_session.GoBack());
        }

        private void Forward()
        {
            if (!_network.IsConnected) return;
            RememberScroll();
            Render(_session.GoForward());
        }

        private void RememberScroll()
        {
            if (!View.Browser.ShowingList)
                _session.SaveScrollPosition(View.Surface.ScrollPosition);
        }

        private void ToggleHistory()
        {
            if (!_network.IsConnected) return;
            if (View.Browser.ShowingHistory)
            {
                CloseList();
                return;
            }

            SuspendPage();
            RenderHistory();
        }

        private void ToggleFavorites()
        {
            if (!_network.IsConnected) return;
            if (View.Browser.ShowingFavorites)
            {
                CloseList();
                return;
            }

            SuspendPage();
            RenderFavorites();
        }

        private void SuspendPage()
        {
            RememberScroll();
            View.Surface.SetPageActive(false);
        }

        private void CloseList()
        {
            View.Browser.CloseList();
            View.Surface.SetPageActive(!_minimized);
            UpdateFavoriteState();
            View.RefreshFocusTargets();
        }

        private void ToggleFavorite()
        {
            var entry = _session.Current;
            if (_network.IsConnected && !View.Browser.ShowingList && CanFavorite(entry))
                _historyStore.ToggleFavoriteAsync(entry.Address).Forget();
        }

        private void OnHistoryChanged()
        {
            if (View.Browser.ShowingHistory)
                RenderHistory();
        }

        private void OnVisitedChanged() => View.Browser.UpdateLinkColors(IsVisited);

        private void OnFavoritesChanged()
        {
            UpdateFavoriteState();
            if (View.Browser.ShowingFavorites)
                RenderFavorites();
        }

        private bool IsVisited(string target) => _historyStore.IsVisited(_catalog.Resolve(target).Address.Trim());

        private void UpdateFavoriteState()
        {
            var entry = _session.Current;
            bool available = CanFavorite(entry);
            View.Browser.UpdateFavorite(available, available && _historyStore.IsFavorite(entry.Address));
        }

        private static bool CanFavorite(WebNavigationEntry entry) => entry?.Page is { AddressInputOnly: false };

        private void RenderHistory()
        {
            View.Browser.ShowHistory(_historyStore.Entries, _catalog);
            View.RefreshFocusTargets();
        }

        private void RenderFavorites()
        {
            View.Browser.ShowFavorites(_historyStore.Favorites, _catalog, IsVisited);
            View.RefreshFocusTargets();
        }

        private void OnNetworkChanged()
        {
            bool online = _network.IsConnected;
            if (!online)
            {
                RememberScroll();
                View.ReleaseWindowSelection();
                View.Surface.SetPageActive(false);
                View.SetWindowTitle("浏览器（离线）");
            }

            if (online)
            {
                if (_session.Current == null)
                    Render(string.IsNullOrWhiteSpace(_initialTarget) ? _session.OpenHome() : _session.Navigate(_initialTarget));
                else
                {
                    View.SetWindowTitle(_session.Current.Title);
                    View.Surface.SetPageActive(!_minimized && !View.Browser.ShowingList);
                }
            }
            View.RefreshFocusTargets();
        }

        private void Render(WebNavigationEntry entry)
        {
            if (entry == null)
                return;
            View.Browser.ShowPage(entry, _catalog, _session.CanGoBack, _session.CanGoForward, IsVisited);
            View.Surface.ShowPage(entry, FollowLink, (prefab, parent) => _resolver.Instantiate(prefab, parent));
            View.Surface.SetPageActive(!_minimized);
            UpdateFavoriteState();
            View.RefreshFocusTargets();
            View.SetWindowTitle(entry.Title);
            if (CurrentTitle != entry.Title)
            {
                CurrentTitle = entry.Title;
                TitleChanged?.Invoke(CurrentTitle);
            }
        }
    }
}

