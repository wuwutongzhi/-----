using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using WWWeb;

namespace DesktopGame
{
    public sealed class XSitePage : WebPageView
    {
        public const string HomeAddress = "www.xdesk.com";
        public const string ProfilePath = HomeAddress + "/u/";

        private static readonly Color NavSelected = new Color32(225, 235, 234, 255);
        private static readonly Color NavRest = new Color32(244, 242, 237, 255);

        [SerializeField] private XSiteCatalog _catalog;
        [SerializeField] private CanvasGroup _input;
        [SerializeField] private RectTransform _nav;
        [SerializeField] private RectTransform _feed;
        [SerializeField] private RectTransform _searchPanel;
        [SerializeField] private Button _homeButton;
        [SerializeField] private Button _profileButton;
        [SerializeField] private Button _localAccount;
        [SerializeField] private Image _localAvatar;
        [SerializeField] private TMP_Text _localName;
        [SerializeField] private TMP_Text _localHandle;
        [SerializeField] private GameObject _feedHeader;
        [SerializeField] private GameObject _profileHeader;
        [SerializeField] private Image _profileCover;
        [SerializeField] private AspectRatioFitter _coverAspect;
        [SerializeField] private Image _profileAvatar;
        [SerializeField] private TMP_Text _profileName;
        [SerializeField] private TMP_Text _profileHandle;
        [SerializeField] private TMP_Text _profileBio;
        [SerializeField] private XPostCard _postTemplate;
        [SerializeField] private RectTransform _posts;
        [SerializeField] private TMP_InputField _search;
        [SerializeField] private TMP_Text _searchStatus;
        [SerializeField] private Button _searchResult;
        [SerializeField] private Image _resultAvatar;
        [SerializeField] private TMP_Text _resultName;
        [SerializeField] private TMP_Text _resultHandle;

        [Inject] private XSiteLikeStore _likes;

        private readonly List<XPostCard> _cards = new();
        private WebPageContext _context;
        private XSiteProfile _match;

        public override bool FillViewport => true;
        public override bool AllowOuterScroll => false;

        public override void OnPageEnter(WebPageContext context)
        {
            _context = context;
            _input.interactable = false;
            var local = _catalog.LocalProfile;
            var address = context.Entry.Address;
            var profile = address.StartsWith(ProfilePath, StringComparison.OrdinalIgnoreCase)
                ? _catalog.FindProfile(address.Substring(ProfilePath.Length))
                : null;

            _localAvatar.sprite = local.Avatar;
            _localName.text = local.Name;
            _localHandle.text = local.Handle;
            _localAccount.onClick.AddListener(() => OpenProfile(local));
            _profileButton.onClick.AddListener(() => OpenProfile(local));
            _homeButton.onClick.AddListener(() => Navigate(HomeAddress));
            _homeButton.targetGraphic.color = profile == null ? NavSelected : NavRest;
            _profileButton.targetGraphic.color = profile == local ? NavSelected : NavRest;

            _feedHeader.SetActive(profile == null);
            _profileHeader.SetActive(profile != null);
            if (profile != null)
                BindProfile(profile);

            foreach (var post in _catalog.Posts)
            {
                var author = _catalog.FindProfile(post.AuthorId);
                if (author == null || (profile != null && profile != author))
                    continue;

                var row = Instantiate(_postTemplate, _posts);
                row.Bind(post, author, () => OpenProfile(author), () => ToggleLike(post.Id));
                _cards.Add(row);
                row.gameObject.SetActive(true);
            }

            _likes.Changed += RefreshLikes;
            RefreshLikes();
            _search.onValueChanged.AddListener(UpdateSearch);
            _search.onSubmit.AddListener(_ => OpenSearchResult());
            _searchResult.onClick.AddListener(OpenSearchResult);
            UpdateSearch(_search.text);
        }

        public override void OnPageActiveChanged(bool active) => _input.interactable = active;

        public override void OnPageExit()
        {
            _likes.Changed -= RefreshLikes;
            _context = null;
        }

        private void BindProfile(XSiteProfile profile)
        {
            _profileAvatar.sprite = profile.Avatar;
            _profileCover.sprite = profile.Cover;
            if (profile.Cover != null)
            {
                var cover = profile.Cover.rect;
                _coverAspect.aspectRatio = cover.width / cover.height;
            }
            _profileName.text = profile.Name;
            _profileHandle.text = profile.Handle;
            _profileBio.text = profile.Bio;
        }

        private void RefreshLikes()
        {
            foreach (var card in _cards)
                card.ShowLike(_likes.IsLiked(card.PostId));
        }

        private void ToggleLike(string postId)
        {
            if (_context?.IsActive == true)
                _likes.ToggleAsync(postId).Forget();
        }

        private void UpdateSearch(string input)
        {
            _match = _catalog.FindProfile(input);
            _searchResult.gameObject.SetActive(_match != null);
            _searchStatus.text = string.IsNullOrWhiteSpace(input) ? string.Empty :
                _match != null ? "精确匹配" : "未找到此 ID";
            if (_match != null)
            {
                _resultAvatar.sprite = _match.Avatar;
                _resultName.text = _match.Name;
                _resultHandle.text = _match.Handle;
            }

            Reflow();
        }

        private void OpenSearchResult()
        {
            if (_match != null)
                OpenProfile(_match);
        }

        private void OpenProfile(XSiteProfile profile) => Navigate(ProfilePath + profile.Id.ToLowerInvariant());

        private void Navigate(string address)
        {
            if (_context?.IsActive == true && address != _context.Entry.Address)
                _context.Navigate(address);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_context != null)
                Reflow();
        }

        private void Reflow()
        {
            const float gutter = 12f;
            Rect bounds = ((RectTransform)transform).rect;
            float width = bounds.width;
            float shellWidth = Mathf.Min(width, 1250f);
            float inset = (width - shellWidth) * .5f + gutter;
            bool compact = width < 735f;
            float navWidth = compact ? 96f : Mathf.Clamp(shellWidth * .16f, 120f, 190f);
            float searchWidth = Mathf.Clamp(shellWidth * .255f, 196f, 292f);
            _nav.offsetMin = new Vector2(inset, gutter);
            _nav.offsetMax = new Vector2(inset + navWidth, -gutter);
            float bodyLeft = inset + navWidth + gutter;
            float searchHeight = compact
                ? _match != null ? 146f : string.IsNullOrEmpty(_searchStatus.text) ? 66f : 94f
                : Mathf.Clamp(bounds.height - 2f * gutter, 0f, 405f);
            _searchPanel.anchorMin = compact ? new Vector2(0f, 1f) : Vector2.one;
            float searchLeft = compact ? bodyLeft : -inset - searchWidth;
            _searchPanel.offsetMin = new Vector2(searchLeft, -gutter - searchHeight);
            _searchPanel.offsetMax = new Vector2(-inset, -gutter);
            _feed.offsetMin = new Vector2(bodyLeft, gutter);
            _feed.offsetMax = compact
                ? new Vector2(-inset, -gutter * 2f - searchHeight)
                : new Vector2(-inset - gutter - searchWidth, -gutter);
            _localHandle.gameObject.SetActive(!compact);
        }
    }
}
