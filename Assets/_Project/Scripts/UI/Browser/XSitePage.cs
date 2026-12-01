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
        public const string FollowingAddress = HomeAddress + "/following";

        private static readonly Color NavSelected = new Color32(225, 235, 234, 255);
        private static readonly Color NavRest = new Color32(244, 242, 237, 255);

        [SerializeField] private XSiteCatalog _catalog;
        [SerializeField] private CanvasGroup _input;
        [SerializeField] private RectTransform _nav;
        [SerializeField] private RectTransform _feed;
        [SerializeField] private RectTransform _searchPanel;
        [SerializeField] private Button _homeButton;
        [SerializeField] private Button _followingButton;
        [SerializeField] private GameObject _feedHeader;
        [SerializeField] private TMP_Text _feedHeading;
        [SerializeField] private GameObject _followingEmpty;
        [SerializeField] private GameObject _profileHeader;
        [SerializeField] private Image _profileCover;
        [SerializeField] private AspectRatioFitter _coverAspect;
        [SerializeField] private Image _profileAvatar;
        [SerializeField] private TMP_Text _profileName;
        [SerializeField] private TMP_Text _profileHandle;
        [SerializeField] private TMP_Text _profileBio;
        [SerializeField] private Button _followButton;
        [SerializeField] private TMP_Text _followLabel;
        [SerializeField] private XPostCard _postTemplate;
        [SerializeField] private RectTransform _posts;
        [SerializeField] private TMP_InputField _search;
        [SerializeField] private TMP_Text _searchStatus;
        [SerializeField] private XSiteProfileRow _searchResult;

        [Inject] private XSiteLikeStore _likes;
        [Inject] private XSiteFollowStore _follows;

        private readonly List<XPostCard> _cards = new();
        private readonly List<(XSiteProfile Profile, XSiteProfileRow Row)> _followingRows = new();
        private WebPageContext _context;
        private XSiteProfile _profile;
        private XSiteProfile _match;

        public override bool FillViewport => true;
        public override bool AllowOuterScroll => false;

        public override void OnPageEnter(WebPageContext context)
        {
            _context = context;
            _input.interactable = false;
            var address = context.Entry.Address;
            _profile = address.StartsWith(ProfilePath, StringComparison.OrdinalIgnoreCase)
                ? _catalog.FindProfile(address.Substring(ProfilePath.Length))
                : null;
            bool showFollowing = string.Equals(address, FollowingAddress, StringComparison.OrdinalIgnoreCase);

            _homeButton.onClick.AddListener(() => Navigate(HomeAddress));
            _followingButton.onClick.AddListener(() => Navigate(FollowingAddress));
            _homeButton.targetGraphic.color = _profile == null && !showFollowing ? NavSelected : NavRest;
            _followingButton.targetGraphic.color = showFollowing ? NavSelected : NavRest;

            _feedHeader.SetActive(_profile == null);
            _feedHeading.text = showFollowing ? "关注列表" : "主页";
            _profileHeader.SetActive(_profile != null);
            if (_profile != null)
                BindProfile(_profile);

            if (showFollowing)
            {
                BindFollowing();
            }
            else
            {
                BindPosts(_profile);
                _likes.Changed += RefreshLikes;
                RefreshLikes();
            }

            _search.onValueChanged.AddListener(UpdateSearch);
            _search.onSubmit.AddListener(_ => OpenSearchResult());
            _searchResult.Button.onClick.AddListener(OpenSearchResult);
            UpdateSearch(_search.text);
        }

        public override void OnPageActiveChanged(bool active) => _input.interactable = active;

        public override void OnPageExit()
        {
            _likes.Changed -= RefreshLikes;
            _follows.Changed -= RefreshFollowButton;
            _follows.Changed -= RefreshFollowing;
            _context = null;
        }

        private void BindPosts(XSiteProfile profile)
        {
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

            bool canFollow = profile != _catalog.LocalProfile;
            _followButton.gameObject.SetActive(canFollow);
            if (canFollow)
            {
                _followButton.onClick.AddListener(ToggleFollow);
                _follows.Changed += RefreshFollowButton;
                RefreshFollowButton();
            }
        }

        private void BindFollowing()
        {
            var local = _catalog.LocalProfile;
            foreach (var profile in _catalog.Profiles)
            {
                if (profile == local)
                    continue;

                var row = Instantiate(_searchResult, _posts);
                row.name = "FollowingAccount";
                row.ShowProfile(profile);
                row.Button.onClick.AddListener(() => OpenProfile(profile));
                _followingRows.Add((profile, row));
            }

            _follows.Changed += RefreshFollowing;
            RefreshFollowing();
        }

        private void RefreshFollowing()
        {
            bool hasFollowing = false;
            foreach (var (profile, row) in _followingRows)
            {
                bool following = _follows.IsFollowing(profile.Id);
                row.gameObject.SetActive(following);
                hasFollowing |= following;
            }

            _followingEmpty.SetActive(!hasFollowing);
        }

        private void RefreshFollowButton()
        {
            bool following = _follows.IsFollowing(_profile.Id);
            _followLabel.text = following ? "正在关注" : "关注";
            _followButton.targetGraphic.color = following ? NavRest : NavSelected;
        }

        private void ToggleFollow()
        {
            if (_context?.IsActive == true)
                _follows.ToggleAsync(_profile.Id).Forget();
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
                _searchResult.ShowProfile(_match);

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
        }
    }
}
