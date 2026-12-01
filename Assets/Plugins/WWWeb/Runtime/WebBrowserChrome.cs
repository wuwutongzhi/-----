using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WWWeb
{
    public sealed class WebBrowserChrome : MonoBehaviour
    {
        private static readonly Color LinkColor = new Color32(23, 93, 193, 255);
        private static readonly Color VisitedLinkColor = new Color32(112, 71, 168, 255);
        private static readonly Color InvalidLinkColor = new Color32(187, 52, 71, 255);
        private static readonly Color ToolbarIconColor = new Color32(43, 53, 68, 255);

        [SerializeField] private Button _back;
        [SerializeField] private Button _forward;
        [SerializeField] private Button _home;
        [SerializeField] private Button _search;
        [SerializeField] private Button _history;
        [SerializeField] private Button _favorite;
        [SerializeField] private Image _favoriteIcon;
        [SerializeField] private Sprite _favoriteOutline;
        [SerializeField] private Sprite _favoriteFilled;
        [SerializeField] private Button _favorites;
        [SerializeField] private TMP_InputField _address;
        [SerializeField] private Outline _addressOutline;
        [SerializeField] private GameObject _pagePanel;
        [SerializeField] private GameObject _homeRoot;
        [SerializeField] private TMP_Text _homeTitle;
        [SerializeField] private TMP_InputField _homeAddress;
        [SerializeField] private Button _homeSearch;
        [SerializeField] private RectTransform _newsRows;
        [SerializeField] private GameObject _articleRoot;
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private RectTransform _links;
        [SerializeField] private ScrollRect _listPanel;
        [SerializeField] private TMP_Text _listTitle;
        [SerializeField] private RectTransform _listRows;
        [SerializeField] private TMP_Text _emptyList;
        [SerializeField] private WebBrowserLinkRow _linkTemplate;

        private readonly List<WebBrowserLinkRow> _pageLinks = new();
        private readonly List<WebBrowserLinkRow> _listLinks = new();
        private bool _canGoBack;
        private bool _canGoForward;

        public Button Back => _back;
        public Button Forward => _forward;
        public Button Home => _home;
        public Button Search => _search;
        public Button HomeSearch => _homeSearch;
        public Button History => _history;
        public Button Favorite => _favorite;
        public Button Favorites => _favorites;
        public TMP_InputField Address => _address;
        public TMP_InputField HomeAddress => _homeAddress;
        public bool ShowingHistory { get; private set; }
        public bool ShowingFavorites { get; private set; }
        public bool ShowingList => ShowingHistory || ShowingFavorites;

        public event Action<string> LinkSelected;
        public event Action<string> HistorySelected;
        public event Action<string> HistoryDeleteSelected;

        private void OnEnable()
        {
            if (_addressOutline == null)
                return;

            _addressOutline.enabled = _address.isFocused;
            _address.onSelect.AddListener(ShowAddressFocus);
            _address.onDeselect.AddListener(HideAddressFocus);
        }

        private void OnDisable()
        {
            if (_addressOutline == null)
                return;

            _address.onSelect.RemoveListener(ShowAddressFocus);
            _address.onDeselect.RemoveListener(HideAddressFocus);
            _addressOutline.enabled = false;
        }

        private void ShowAddressFocus(string _) => _addressOutline.enabled = true;
        private void HideAddressFocus(string _) => _addressOutline.enabled = false;

        public void ShowPage(WebNavigationEntry entry, WebSiteCatalog catalog, bool canGoBack, bool canGoForward,
            Func<string, bool> isVisited)
        {
            _canGoBack = canGoBack;
            _canGoForward = canGoForward;
            CloseList();
            _address.SetTextWithoutNotify(entry.Address);
            _homeRoot.SetActive(entry.IsHome);
            _homeAddress.SetTextWithoutNotify(string.Empty);
            _articleRoot.SetActive(!entry.IsHome && entry.Page?.PagePrefab == null);
            _title.text = entry.Title;
            _body.text = entry.IsError
                ? "找不到对应的游戏内网页。请检查网址或关键词后重试。"
                : entry.Page?.Body ?? string.Empty;

            ClearRows(_pageLinks);
            if (entry.IsHome)
            {
                _homeTitle.text = entry.Title;
                foreach (var news in catalog.News)
                    if (news != null)
                        AddLink(_pageLinks, _newsRows, news.Title, news.Target, isVisited);
            }
            if (entry.Page?.Links == null)
                return;
            Transform linkParent = entry.IsHome ? _newsRows : _links;
            foreach (var link in entry.Page.Links)
                if (link != null)
                    AddLink(_pageLinks, linkParent, link.Label, link.Target, isVisited);
        }

        public void UpdateLinkColors(Func<string, bool> isVisited)
        {
            foreach (var row in _pageLinks)
                row.SetLinkColor(GetLinkColor(row.Target, isVisited));
            if (ShowingFavorites)
                foreach (var row in _listLinks)
                    row.SetLinkColor(GetLinkColor(row.Target, isVisited));
        }

        public void UpdateFavorite(bool available, bool saved)
        {
            _favorite.interactable = available && !ShowingList;
            _favoriteIcon.sprite = saved ? _favoriteFilled : _favoriteOutline;
            _favoriteIcon.color = saved ? LinkColor : ToolbarIconColor;
        }

        public void ShowHistory(IReadOnlyList<string> entries, WebSiteCatalog catalog)
        {
            bool resetScroll = !ShowingHistory;
            ShowList(true, "搜索历史", "还没有搜索记录。");
            foreach (var query in entries)
            {
                if (catalog.ResolveAddressInput(query).Page?.AddressInputOnly == true)
                    continue;

                bool invalid = catalog.Resolve(query).IsError;
                var row = Instantiate(_linkTemplate, _listRows, false);
                row.Bind(query, query, invalid ? InvalidLinkColor : LinkColor,
                    () => HistorySelected?.Invoke(query), invalid, () => HistoryDeleteSelected?.Invoke(query));
                ActivateRow(_listLinks, row);
            }
            _emptyList.gameObject.SetActive(_listLinks.Count == 0);
            if (resetScroll)
                ResetListScroll();
        }

        public void ShowFavorites(IReadOnlyList<string> addresses, WebSiteCatalog catalog, Func<string, bool> isVisited)
        {
            bool resetScroll = !ShowingFavorites;
            ShowList(false, "收藏夹", "还没有收藏的网页。");
            foreach (string address in addresses)
            {
                if (catalog.ResolveAddressInput(address).Page?.AddressInputOnly == true)
                    continue;

                var entry = catalog.Resolve(address);
                AddLink(_listLinks, _listRows, entry.IsError ? address : entry.Title, address, isVisited);
            }
            _emptyList.gameObject.SetActive(_listLinks.Count == 0);
            if (resetScroll)
                ResetListScroll();
        }

        public void CloseList()
        {
            ShowingHistory = false;
            ShowingFavorites = false;
            _pagePanel.SetActive(true);
            _listPanel.gameObject.SetActive(false);
            _back.interactable = _canGoBack;
            _forward.interactable = _canGoForward;
            ClearRows(_listLinks);
        }

        public void Clear()
        {
            ClearRows(_pageLinks);
            CloseList();
        }

        private void ShowList(bool history, string title, string emptyMessage)
        {
            ShowingHistory = history;
            ShowingFavorites = !history;
            _pagePanel.SetActive(false);
            _listPanel.gameObject.SetActive(true);
            _back.interactable = true;
            _forward.interactable = false;
            _favorite.interactable = false;
            _listTitle.text = title;
            _emptyList.text = emptyMessage;
            ClearRows(_listLinks);
        }

        private void ResetListScroll()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_listPanel.content);
            _listPanel.StopMovement();
            _listPanel.verticalNormalizedPosition = 1f;
        }

        private void AddLink(List<WebBrowserLinkRow> rows, Transform parent, string title, string target,
            Func<string, bool> isVisited)
        {
            var row = Instantiate(_linkTemplate, parent, false);
            row.Bind(title, target, GetLinkColor(target, isVisited), () => LinkSelected?.Invoke(target));
            ActivateRow(rows, row);
        }

        private static Color GetLinkColor(string target, Func<string, bool> isVisited) =>
            isVisited(target) ? VisitedLinkColor : LinkColor;

        private static void ActivateRow(List<WebBrowserLinkRow> rows, WebBrowserLinkRow row)
        {
            rows.Add(row);
            row.gameObject.SetActive(true);
        }

        private static void ClearRows(List<WebBrowserLinkRow> rows)
        {
            foreach (var row in rows)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            rows.Clear();
        }
    }
}
