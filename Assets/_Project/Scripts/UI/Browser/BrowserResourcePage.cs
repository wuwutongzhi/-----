using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;
using VContainer;
using WWWeb;

namespace DesktopGame
{
    public sealed class BrowserResourcePage : WebPageView
    {
        private static readonly ComputerFileKind?[] Categories =
        {
            null, ComputerFileKind.Image, ComputerFileKind.Video, ComputerFileKind.Material,
            ComputerFileKind.Action, ComputerFileKind.Text, ComputerFileKind.Archive
        };

        [SerializeField] private BrowserResourceCatalog _catalog;
        [SerializeField] private CanvasGroup _interaction;
        [SerializeField] private CanvasGroup _browse;
        [SerializeField] private Button _folder;
        [SerializeField] private GameObject _categoryTree;
        [SerializeField] private RectTransform _folderArrow;
        [SerializeField] private Button[] _categoryButtons;
        [SerializeField] private Button _signIn;
        [SerializeField] private TMP_Text _signInLabel;
        [SerializeField] private Button _favorites;
        [SerializeField] private Button _upload;
        [SerializeField] private TMP_InputField _search;
        [SerializeField] private Button _clearSearch;
        [SerializeField] private Button _format;
        [SerializeField] private TMP_Text _formatLabel;
        [SerializeField] private GameObject _formatMenu;
        [SerializeField] private Button _formatOption;
        [SerializeField] private Button _sort;
        [SerializeField] private GameObject _sortMenu;
        [SerializeField] private Button _newest;
        [SerializeField] private Button _oldest;
        [SerializeField] private ScrollRect _results;
        [SerializeField] private GridLayoutGroup _grid;
        [SerializeField] private BrowserResourceRow _cardTemplate;
        [SerializeField] private TMP_Text _empty;
        [SerializeField] private TMP_Text _status;
        [SerializeField] private Sprite _actionThumbnail;
        [SerializeField] private Sprite _materialThumbnail;
        [SerializeField] private Sprite _archiveThumbnail;

        [SerializeField] private GameObject _detail;
        [SerializeField] private TMP_Text _detailTitle;
        [SerializeField] private TMP_Text _detailMetadata;
        [SerializeField] private Image _detailImage;
        [SerializeField] private GameObject _detailTextPanel;
        [SerializeField] private TMP_Text _detailText;
        [SerializeField] private GameObject _videoViewport;
        [SerializeField] private RawImage _previewVideo;
        [SerializeField] private AspectRatioFitter _videoAspect;
        [SerializeField] private Button _play;
        [SerializeField] private TMP_Text _playLabel;
        [SerializeField] private Button _closeDetail;
        [SerializeField] private Button _download;
        [SerializeField] private TMP_Text _downloadLabel;
        [SerializeField] private Button _saveFavorite;
        [SerializeField] private TMP_Text _favoriteLabel;
        [SerializeField] private VideoPlayer _player;

        [SerializeField] private GameObject _account;
        [SerializeField] private TMP_Text _accountText;
        [SerializeField] private Button _accountConfirm;
        [SerializeField] private TMP_Text _accountConfirmLabel;
        [SerializeField] private Button _accountCancel;
        [SerializeField] private GameObject _uploadPicker;
        [SerializeField] private RectTransform _uploadRows;
        [SerializeField] private Button _uploadOption;
        [SerializeField] private Button _closeUpload;
        [SerializeField] private TMP_Text _uploadEmpty;

        [Inject] private BrowserResourceStore _store;
        [Inject] private ComputerFileSystemStore _files;
        [Inject] private DesktopMediaCatalog _media;

        private readonly List<BrowserResourceRow> _cards = new();
        private readonly List<Button> _formatOptions = new();
        private readonly List<Button> _fileOptions = new();
        private readonly Dictionary<Selectable, Navigation> _browseNavigation = new();
        private WebPageContext _context;
        private BrowserResource _selected;
        private GameObject _visibleOverlay;
        private GameObject _previousSelection;
        private ComputerFileKind? _category;
        private string _extension;
        private bool _favoritesOnly;
        private bool _newestFirst = true;
        private bool _publishing;
        private bool _playRequested;
        private float _gridWidth = -1;

        public override bool FillViewport => true;
        public override bool AllowOuterScroll => false;

        private string SiteId => _catalog.SiteId;

        public override void OnPageEnter(WebPageContext context)
        {
            _context = context;
            var address = context.Entry.Address;
            int slash = address.IndexOf('/');
            var path = slash >= 0 ? address.Substring(slash) : string.Empty;
            _category = path switch
            {
                "/picture" => ComputerFileKind.Image,
                "/media" => ComputerFileKind.Video,
                "/config" => ComputerFileKind.Text,
                "/material" => ComputerFileKind.Material,
                "/action" => ComputerFileKind.Action,
                "/zip" => ComputerFileKind.Archive,
                _ => null
            };

            _interaction.interactable = false;
            _folder.onClick.AddListener(ToggleFolder);
            for (int i = 0; i < _categoryButtons.Length; i++)
            {
                var category = Categories[i];
                _categoryButtons[i].onClick.AddListener(() => SelectCategory(category));
            }

            _search.onValueChanged.AddListener(_ => RefreshFromStart());
            _clearSearch.onClick.AddListener(() => _search.text = string.Empty);
            _format.onClick.AddListener(ToggleFormatMenu);
            _sort.onClick.AddListener(ToggleSortMenu);
            _newest.onClick.AddListener(() => SetOrder(true));
            _oldest.onClick.AddListener(() => SetOrder(false));
            _favorites.onClick.AddListener(ShowFavorites);
            _signIn.onClick.AddListener(ShowAccount);
            _accountConfirm.onClick.AddListener(() => ChangeSignInAsync().Forget());
            _accountCancel.onClick.AddListener(HideAccount);
            _upload.onClick.AddListener(RequestUpload);
            _closeUpload.onClick.AddListener(HideUpload);
            _closeDetail.onClick.AddListener(CloseDetail);
            _download.onClick.AddListener(() => DownloadAsync().Forget());
            _saveFavorite.onClick.AddListener(() => ToggleFavoriteAsync().Forget());
            _play.onClick.AddListener(TogglePlayback);
            _player.prepareCompleted += OnVideoPrepared;
            _player.loopPointReached += OnVideoEnded;
            _store.Changed += Refresh;
            _files.Changed += RefreshFileState;
            Refresh();
        }

        public override void OnPageActiveChanged(bool active)
        {
            _interaction.interactable = active;
            if (!active)
                PauseVideo();
        }

        public override void OnPageExit()
        {
            _store.Changed -= Refresh;
            _files.Changed -= RefreshFileState;
            _player.prepareCompleted -= OnVideoPrepared;
            _player.loopPointReached -= OnVideoEnded;
            if (_visibleOverlay != null)
                CloseOverlay(_visibleOverlay);
            CloseDetail();
            _context = null;
        }

        private void LateUpdate()
        {
            float width = _results.viewport.rect.width;
            if (width <= 0 || Mathf.Approximately(width, _gridWidth))
                return;

            _gridWidth = width;
            float usableWidth = width - _grid.padding.horizontal;
            int columns = Mathf.Clamp(Mathf.FloorToInt((usableWidth + _grid.spacing.x) / 176), 1, 3);
            float cardWidth = (usableWidth - (columns - 1) * _grid.spacing.x) / columns;
            _grid.constraintCount = columns;
            _grid.cellSize = new Vector2(cardWidth, cardWidth * 0.65f + 24f);
        }

        private IEnumerable<BrowserResource> SiteResources() =>
            _store.Published.Where(resource => BrowserResourceStore.SiteOf(resource) == SiteId).Concat(_catalog.Resources);

        internal static bool MatchesExactName(BrowserResource resource, string search) =>
            search.Length == 0 || string.Equals(resource.FullName, search, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(resource.FileName, search, StringComparison.OrdinalIgnoreCase);

        private void Refresh()
        {
            bool signedIn = _store.IsSignedIn(SiteId);
            _signInLabel.text = signedIn ? "已登录 · 我" : "登录";
            string search = _search.text.Trim();
            _clearSearch.gameObject.SetActive(search.Length != 0);
            _formatLabel.text = string.IsNullOrEmpty(_extension) ? "文件格式" : _extension.ToUpperInvariant();
            SetSelected(_favorites, _favoritesOnly, transparent: true);
            for (int i = 0; i < _categoryButtons.Length; i++)
                SetSelected(_categoryButtons[i], !_favoritesOnly && _category == Categories[i], transparent: true);
            SetSelected(_newest, _newestFirst);
            SetSelected(_oldest, !_newestFirst);

            ClearInstances(_cards);
            var matching = SiteResources().Where(resource =>
                (!_category.HasValue || resource.Kind == _category.Value) &&
                (!_favoritesOnly || _store.IsFavorite(SiteId, resource)) &&
                (string.IsNullOrEmpty(_extension) || resource.Extension == _extension) &&
                MatchesExactName(resource, search));
            var ordered = _newestFirst
                ? matching.OrderByDescending(resource => resource.UploadedAt)
                : matching.OrderBy(resource => resource.UploadedAt);

            foreach (var resource in ordered)
            {
                var card = Instantiate(_cardTemplate, _grid.transform);
                var cover = CoverFor(resource);
                string text = resource.Kind == ComputerFileKind.Text ? resource.Text : resource.Extension.ToUpperInvariant();
                bool fillThumbnail = resource.Kind is ComputerFileKind.Image or ComputerFileKind.Video;
                card.Bind(resource.FullName, cover, text, fillThumbnail, () => ShowDetail(resource));
                card.gameObject.SetActive(true);
                _cards.Add(card);
            }

            _empty.text = search.Length > 0 ? "本站没有这个名字的素材。" :
                _favoritesOnly ? "还没有收藏的素材。" : "这个分类暂时没有资源。";
            _empty.gameObject.SetActive(_cards.Count == 0);
            if (_visibleOverlay != null)
                LockBrowseNavigation();
            RefreshFileState();
        }

        private void RefreshFromStart()
        {
            Refresh();
            _results.StopMovement();
            _results.verticalNormalizedPosition = 1;
        }

        private void RefreshFileState()
        {
            if (_selected == null)
                return;
            bool downloaded = _store.IsDownloaded(SiteId, _selected);
            _download.interactable = !downloaded;
            _downloadLabel.text = downloaded ? "已下载" : "下载";
            _favoriteLabel.text = _store.IsFavorite(SiteId, _selected) ? "已收藏" : "收藏";
            _detailMetadata.text = $"上传者  {_selected.Uploader}    |    下载次数  {_store.DownloadsFor(SiteId, _selected)}";
        }

        private void SelectCategory(ComputerFileKind? category)
        {
            _category = category;
            _favoritesOnly = false;
            _extension = null;
            CloseMenus();
            RefreshFromStart();
        }

        private void ToggleFolder()
        {
            bool expanded = !_categoryTree.activeSelf;
            _categoryTree.SetActive(expanded);
            _folderArrow.localRotation = Quaternion.Euler(0, 0, expanded ? 0 : 90);
        }

        private void ShowFavorites()
        {
            _favoritesOnly = true;
            _category = null;
            _extension = null;
            _search.SetTextWithoutNotify(string.Empty);
            CloseMenus();
            RefreshFromStart();
        }

        private void ToggleFormatMenu()
        {
            bool opening = !_formatMenu.activeSelf;
            CloseMenus();
            if (!opening)
                return;
            ClearInstances(_formatOptions);
            AddFormatOption(null);
            foreach (var ext in SiteResources().Where(resource => !_category.HasValue || resource.Kind == _category)
                         .Select(resource => resource.Extension).Distinct().OrderBy(ext => ext, StringComparer.Ordinal))
                AddFormatOption(ext);
            _formatMenu.SetActive(true);
        }

        private void AddFormatOption(string ext)
        {
            var button = Instantiate(_formatOption, _formatOption.transform.parent);
            button.GetComponentInChildren<TMP_Text>(true).text = ext ?? "全部格式";
            SetSelected(button, _extension == ext);
            button.onClick.AddListener(() =>
            {
                _extension = ext;
                CloseMenus();
                RefreshFromStart();
            });
            button.gameObject.SetActive(true);
            _formatOptions.Add(button);
        }

        private void ToggleSortMenu()
        {
            bool opening = !_sortMenu.activeSelf;
            CloseMenus();
            _sortMenu.SetActive(opening);
        }

        private void SetOrder(bool newestFirst)
        {
            _newestFirst = newestFirst;
            CloseMenus();
            RefreshFromStart();
        }

        private void CloseMenus()
        {
            _formatMenu.SetActive(false);
            _sortMenu.SetActive(false);
        }

        private void ShowAccount()
        {
            CloseMenus();
            bool signedIn = _store.IsSignedIn(SiteId);
            _accountText.text = signedIn ? "当前以「我」登录此站点。" : "以当前游戏身份「我」登录素材港。";
            _accountConfirmLabel.text = signedIn ? "退出登录" : "登录";
            OpenOverlay(_account, _accountCancel);
        }

        private void HideAccount()
        {
            CloseOverlay(_account);
        }

        private async UniTask ChangeSignInAsync()
        {
            bool signedIn = _store.IsSignedIn(SiteId);
            HideAccount();
            await _store.SetSignedInAsync(SiteId, !signedIn);
        }

        private void RequestUpload()
        {
            CloseMenus();
            if (!_store.IsSignedIn(SiteId))
            {
                ShowAccount();
                _accountText.text = "登录后可以从「我的电脑」选择文件上传。";
                return;
            }

            FillUploadOptions();
            OpenOverlay(_uploadPicker, _closeUpload);
        }

        private void FillUploadOptions()
        {
            ClearInstances(_fileOptions);
            foreach (var kind in Categories)
            {
                if (!kind.HasValue)
                    continue;
                foreach (var file in _files.GetFilesByKind(kind.Value))
                {
                    if (file.Kind == ComputerFileKind.Image && _media.ResolveImage(file.ImageKey) == null)
                        continue;
                    if (file.Kind == ComputerFileKind.Video &&
                        (!_media.TryGetVideo(file.VideoKey, out var video) || video.Clip == null))
                        continue;
                    var option = Instantiate(_uploadOption, _uploadRows);
                    option.GetComponentInChildren<TMP_Text>(true).text = file.Name;
                    option.onClick.AddListener(() => UploadAsync(file.Id).Forget());
                    option.gameObject.SetActive(true);
                    _fileOptions.Add(option);
                }
            }
            _uploadEmpty.gameObject.SetActive(_fileOptions.Count == 0);
        }

        private void HideUpload()
        {
            CloseOverlay(_uploadPicker);
        }

        private async UniTask UploadAsync(string fileId)
        {
            if (_publishing || !_store.IsSignedIn(SiteId) || !_files.TryGetFile(fileId, out var file))
                return;
            _publishing = true;
            HideUpload();
            try
            {
                bool saved = await _store.PublishAsync(SiteId, file);
                if (_context != null)
                {
                    _search.SetTextWithoutNotify(string.Empty);
                    SelectCategory(file.Kind);
                    SetStatus(saved ? $"已上传「{file.Name}」。" : "资源已加入当前游戏，自动存档未完成。");
                }
            }
            finally
            {
                _publishing = false;
            }
        }

        private void ShowDetail(BrowserResource resource)
        {
            CloseMenus();
            CloseDetail();
            _selected = resource;
            _detailTitle.text = resource.FullName;
            _detailImage.sprite = CoverFor(resource);
            bool showText = resource.Kind is ComputerFileKind.Text or ComputerFileKind.Archive || _detailImage.sprite == null;
            _detailImage.gameObject.SetActive(!showText);
            _detailTextPanel.SetActive(showText);
            _detailText.text = resource.Kind switch
            {
                ComputerFileKind.Text => resource.Text,
                ComputerFileKind.Archive => resource.PackSummary,
                _ => resource.Description
            };

            _player.clip = _media.TryGetVideo(resource.VideoKey, out var video) ? video.Clip : null;
            _play.gameObject.SetActive(_player.clip != null);
            RefreshFileState();
            OpenOverlay(_detail, _closeDetail);
        }

        private void CloseDetail()
        {
            _playRequested = false;
            _player.Stop();
            _player.clip = null;
            _previewVideo.texture = null;
            _videoViewport.SetActive(false);
            _playLabel.text = "播放";
            CloseOverlay(_detail);
            _selected = null;
        }

        private void OpenOverlay(GameObject overlay, Selectable firstControl)
        {
            var events = EventSystem.current;
            _previousSelection = events != null ? events.currentSelectedGameObject : null;
            _visibleOverlay = overlay;
            _browse.blocksRaycasts = false;
            LockBrowseNavigation();
            overlay.SetActive(true);
            if (events != null)
                events.SetSelectedGameObject(firstControl.gameObject);
        }

        private void CloseOverlay(GameObject overlay)
        {
            if (_visibleOverlay != overlay)
                return;

            var events = EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            bool restoreFocus = selected == null || selected.transform.IsChildOf(overlay.transform);
            overlay.SetActive(false);
            _visibleOverlay = null;
            _browse.blocksRaycasts = true;
            foreach (var entry in _browseNavigation)
                if (entry.Key != null)
                    entry.Key.navigation = entry.Value;
            _browseNavigation.Clear();

            if (events != null && restoreFocus)
                events.SetSelectedGameObject(_context?.IsActive == true &&
                    _previousSelection != null && _previousSelection.activeInHierarchy ? _previousSelection : null);
            _previousSelection = null;
        }

        private void LockBrowseNavigation()
        {
            foreach (var selectable in _browse.GetComponentsInChildren<Selectable>())
            {
                var navigation = selectable.navigation;
                if (navigation.mode == Navigation.Mode.None)
                    continue;

                _browseNavigation.TryAdd(selectable, navigation);
                navigation.mode = Navigation.Mode.None;
                selectable.navigation = navigation;
            }
        }

        private async UniTask DownloadAsync()
        {
            var resource = _selected;
            if (resource == null || _store.IsDownloaded(SiteId, resource))
                return;
            bool saved = await _store.DownloadAsync(SiteId, resource);
            if (_context != null)
                SetStatus(saved ? $"已下载「{resource.FullName}」。" : "文件已加入当前游戏，自动存档未完成。");
        }

        private async UniTask ToggleFavoriteAsync()
        {
            if (_selected != null)
                await _store.ToggleFavoriteAsync(SiteId, _selected);
        }

        private void SetStatus(string message)
        {
            _status.text = message;
            _status.gameObject.SetActive(message.Length > 0);
        }

        private Sprite CoverFor(BrowserResource resource)
        {
            if (_media.TryGetVideo(resource.VideoKey, out var video) && video.CoverSprite != null)
                return video.CoverSprite;
            var image = _media.ResolveImage(resource.ImageKey);
            if (image != null)
                return image;
            return resource.Kind switch
            {
                ComputerFileKind.Action => _actionThumbnail,
                ComputerFileKind.Material => _materialThumbnail,
                ComputerFileKind.Archive => _archiveThumbnail,
                _ => null
            };
        }

        private void TogglePlayback()
        {
            if (_playRequested || _player.isPlaying)
            {
                PauseVideo();
                return;
            }

            _playRequested = true;
            _playLabel.text = "暂停";
            if (_player.isPrepared)
                StartVideo();
            else
                _player.Prepare();
        }

        private void OnVideoPrepared(VideoPlayer player)
        {
            if (_playRequested && _context != null && _context.IsActive)
                StartVideo();
        }

        private void OnVideoEnded(VideoPlayer player)
        {
            player.Stop();
            _previewVideo.texture = null;
            _videoViewport.SetActive(false);
            _detailImage.gameObject.SetActive(_detailImage.sprite != null);
            _playRequested = false;
            _playLabel.text = "播放";
        }

        private void StartVideo()
        {
            _previewVideo.texture = _player.texture;
            _videoAspect.aspectRatio = (float)_player.clip.width / _player.clip.height;
            _detailImage.gameObject.SetActive(false);
            _videoViewport.SetActive(true);
            _player.Play();
        }

        private void PauseVideo()
        {
            _playRequested = false;
            if (_player.isPlaying)
                _player.Pause();
            _playLabel.text = "播放";
        }

        private static void SetSelected(Button button, bool selected, bool transparent = false)
        {
            var colors = button.colors;
            colors.normalColor = selected ? new Color32(220, 233, 246, 255) :
                transparent ? new Color(1, 1, 1, 0) : Color.white;
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
        }

        private static void ClearInstances<T>(List<T> components) where T : Component
        {
            foreach (var component in components)
            {
                component.gameObject.SetActive(false);
                Destroy(component.gameObject);
            }
            components.Clear();
        }
    }
}
