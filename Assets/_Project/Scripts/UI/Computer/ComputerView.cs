using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    internal enum ComputerFileShortcut { Copy, Cut, Paste, Rename }

    [Serializable]
    public struct ComputerImageBinding
    {
        public string Key;
        public Sprite Sprite;
    }

    public sealed class ComputerView : DesktopWindowView
    {
        private const float TileIconSize = 58f;
        private const float BreadcrumbFontSize = 18f;

        [SerializeField] private Button _home;
        [SerializeField] private Button _documents;
        [SerializeField] private Button _downloads;
        [SerializeField] private Button _startupMessage;
        [SerializeField] private Button _note;
        [SerializeField] private Button _petReadme;
        [SerializeField] private GameObject _rootPage;
        [SerializeField] private GameObject _documentsPage;
        [SerializeField] private GameObject _downloadsPage;
        [SerializeField] private GameObject _filePage;
        [SerializeField] private TMP_Text _path;
        [SerializeField] private TMP_Text _fileName;
        [SerializeField] private TMP_Text _fileText;

        [Header("Image Viewer Assets")]
        [SerializeField] private ComputerImageBinding[] _imageCatalog;

        private static Color TextPrimary => AeroTheme.TextPrimary;
        private static Color TextCrumbLink => AeroTheme.TextPrimary;
        private static Color TextMuted => AeroTheme.TextSecondary;
        private static Color TileDropHover => AeroTheme.AccentSoft;
        private static Color CrumbHover => AeroTheme.HoverBg;
        private static Color CrumbPressed => AeroTheme.PressedBg;
        private static Color SidebarNormal => AeroTheme.PanelBg;
        private static Color BorderColor => AeroTheme.Divider;
        private static Color Accent => AeroTheme.Accent;
        private static Color ImageMatteBg => AeroTheme.MediaStage;
        private static readonly Color CorruptedPanelBg = new(0.996f, 0.953f, 0.953f, 1f);
        private static readonly Color CorruptedBorder = new(0.902f, 0.635f, 0.635f, 1f);
        private static readonly Color CorruptedIconTint = new(0.96f, 0.62f, 0.62f, 1f);
        private static readonly Color ArchiveIconTint = new(1.0f, 0.92f, 0.70f, 1f);

        private readonly List<GameObject> _spawnedBreadcrumbs = new();
        private readonly List<GameObject> _spawnedTiles = new();

        private bool _dynamicUiReady;
        private DesktopThemeConfig _theme;
        private TMP_FontAsset _font;
        private Sprite _folderSprite;
        private Sprite _fileSprite;
        private (string Id, bool IsFile) _selectedItem;
        private DesktopIconHighlight _selectedTile;

        private RectTransform _breadcrumbContent;
        private ScrollRect _breadcrumbScroll;
        private GameObject _dynamicGridRoot;
        private RectTransform _gridContent;
        private TMP_Text _emptyHint;
        private EmptyAreaRightClickHandler _emptyAreaHandler;
        private FolderDropTarget _windowDropTarget;
        private Button _sidebarDesktopButton;

        // Multi-mode extension file viewer
        private GameObject _viewerRoot;
        private TMP_Text _viewerTitle;
        private Image _viewerKindBadgeBg;
        private TMP_Text _viewerKindBadgeLabel;
        private Button _viewerSaveBtn;
        private TMP_Text _viewerSaveBtnLabel;
        private Button _viewerRenameBtn;
        private Action<string> _activeTextSaveCallback;
        private Action _activeRenameCallback;

        private GameObject _textViewerPane;
        private TMP_InputField _textEditorInput;

        private GameObject _storyViewerPane;
        private Image _storyBannerImage;
        private GameObject _storyBannerFrame;
        private TMP_Text _storyBodyText;

        private GameObject _imageViewerPane;
        private Image _imagePreview;
        private TMP_Text _imageSubtitle;

        private GameObject _corruptedViewerPane;
        private TMP_Text _corruptedHeadline;
        private TMP_Text _corruptedDetail;
        private Button _corruptedRenameBtn;

        public Button Home => _home;
        public Button SidebarDesktop
        {
            get
            {
                EnsureDynamicUi();
                return _sidebarDesktopButton;
            }
        }
        public TMP_FontAsset Font
        {
            get
            {
                EnsureDynamicUi();
                return _font;
            }
        }
        public Sprite FolderSprite
        {
            get
            {
                EnsureDynamicUi();
                return _folderSprite;
            }
        }
        public Sprite FileSprite
        {
            get
            {
                EnsureDynamicUi();
                return _fileSprite;
            }
        }

        public event Action EmptySpaceLeftClicked;
        public event Action<Vector2> EmptySpaceRightClicked;
        internal event Action<ComputerFileShortcut> FileShortcutRequested;

        internal string SelectedFileId => _selectedItem.IsFile ? _selectedItem.Id : null;
        internal string SelectedFolderId => _selectedItem.IsFile ? null : _selectedItem.Id;

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || _dynamicGridRoot == null || !_dynamicGridRoot.activeInHierarchy || !IsForegroundWindow)
                return;

            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && selected.TryGetComponent<TMP_InputField>(out var input) && input.isFocused)
                return;

            if (keyboard.ctrlKey.isPressed)
            {
                if (keyboard.cKey.wasPressedThisFrame)
                    FileShortcutRequested?.Invoke(ComputerFileShortcut.Copy);
                else if (keyboard.xKey.wasPressedThisFrame)
                    FileShortcutRequested?.Invoke(ComputerFileShortcut.Cut);
                else if (keyboard.vKey.wasPressedThisFrame)
                    FileShortcutRequested?.Invoke(ComputerFileShortcut.Paste);
            }
            else if (keyboard.f2Key.wasPressedThisFrame)
            {
                FileShortcutRequested?.Invoke(ComputerFileShortcut.Rename);
            }
        }

        public void SetTheme(DesktopThemeConfig theme) => _theme = theme;

        public static Color GetExtensionBadgeColor(ComputerFileKind kind) => kind switch
        {
            ComputerFileKind.Text => new Color(0.169f, 0.424f, 0.690f, 0.95f),       // Blue
            ComputerFileKind.Story => new Color(0.451f, 0.298f, 0.729f, 0.95f),      // Purple
            ComputerFileKind.Image => new Color(0.067f, 0.494f, 0.467f, 0.95f),      // Teal
            ComputerFileKind.Video => new Color(0.745f, 0.247f, 0.365f, 0.95f),      // Crimson / MP4
            ComputerFileKind.Archive => new Color(0.804f, 0.502f, 0.086f, 0.95f),    // Amber / ZIP
            ComputerFileKind.Model => new Color(0.322f, 0.341f, 0.788f, 0.95f),      // Indigo / FBX
            ComputerFileKind.Action => new Color(0.824f, 0.255f, 0.486f, 0.95f),     // Rose / ACT
            _ => new Color(0.765f, 0.196f, 0.196f, 0.95f)                            // Red
        };

        public void EnsureDynamicUi()
        {
            if (_dynamicUiReady)
                return;
            _dynamicUiReady = true;

            CacheVisualTemplates();

            if (_rootPage != null) _rootPage.SetActive(false);
            if (_documentsPage != null) _documentsPage.SetActive(false);
            if (_downloadsPage != null) _downloadsPage.SetActive(false);
            if (_filePage != null) _filePage.SetActive(false);

            Transform contentParent = _path != null ? _path.transform.parent : (_filePage != null ? _filePage.transform.parent : transform);

            BuildSidebarShortcuts();
            BuildBreadcrumbBar(contentParent);
            BuildIconGridArea(contentParent);
            BuildMultiModeFileViewer(contentParent);
        }

        public void ShowDirectory(
            string currentFolderId,
            IReadOnlyList<ComputerBreadcrumbSegment> breadcrumbs,
            IReadOnlyList<ComputerFolderEntry> folders,
            IReadOnlyList<ComputerFileEntry> files,
            Action<string> onBreadcrumbClicked,
            Action<string> onFolderDoubleClicked,
            Action<ComputerFolderEntry, Vector2> onFolderRightClicked,
            Action<ComputerFolderEntry, Sprite, PointerEventData> onFolderDragBegin,
            Action<PointerEventData> onFolderDrag,
            Action<PointerEventData> onFolderDragEnd,
            Action<string> onFileDoubleClicked,
            Action<ComputerFileEntry, Vector2> onFileRightClicked,
            Action<ComputerFileEntry, Sprite, PointerEventData> onFileDragBegin,
            Action<PointerEventData> onFileDrag,
            Action<PointerEventData> onFileDragEnd,
            Func<ComputerFileEntry, DesktopFileVisualStyle> resolveFileVisualStyle = null)
        {
            EnsureDynamicUi();
            ClearSelection();

            if (_filePage != null) _filePage.SetActive(false);
            if (_viewerRoot != null) _viewerRoot.SetActive(false);
            if (_dynamicGridRoot != null) _dynamicGridRoot.SetActive(true);
            if (_windowDropTarget != null)
                _windowDropTarget.Configure(FolderDropKind.WindowBackground, currentFolderId);

            PopulateBreadcrumbs(breadcrumbs, onBreadcrumbClicked);
            PopulateGridTiles(
                folders,
                files,
                onFolderDoubleClicked,
                onFolderRightClicked,
                onFolderDragBegin,
                onFolderDrag,
                onFolderDragEnd,
                onFileDoubleClicked,
                onFileRightClicked,
                onFileDragBegin,
                onFileDrag,
                onFileDragEnd,
                resolveFileVisualStyle);
        }

        public void ShowFileByKind(
            IReadOnlyList<ComputerBreadcrumbSegment> breadcrumbs,
            ComputerFileEntry file,
            Action<string> onBreadcrumbClicked,
            Action<string> onSaveTextClicked,
            Action onRenameRequested,
            Func<string, Sprite> externalImageResolver = null)
        {
            EnsureDynamicUi();
            ClearSelection();

            if (_dynamicGridRoot != null) _dynamicGridRoot.SetActive(false);
            if (_filePage != null) _filePage.SetActive(false);
            if (_windowDropTarget != null)
                _windowDropTarget.Configure(FolderDropKind.WindowBackground, null);

            _activeTextSaveCallback = onSaveTextClicked;
            _activeRenameCallback = onRenameRequested;

            if (_viewerRoot != null)
                _viewerRoot.SetActive(true);

            if (_viewerTitle != null)
                _viewerTitle.text = file.Name;
            if (_viewerKindBadgeBg != null)
                _viewerKindBadgeBg.color = GetExtensionBadgeColor(file.Kind);
            if (_viewerKindBadgeLabel != null)
                _viewerKindBadgeLabel.text = $"{ComputerFileExtensions.GetKindDisplayName(file.Kind)} ({file.Extension})";

            bool isText = file.Kind == ComputerFileKind.Text;
            bool isStory = file.Kind == ComputerFileKind.Story;
            bool isImage = file.Kind == ComputerFileKind.Image;
            bool isCorrupted = file.Kind == ComputerFileKind.Corrupted;

            if (_viewerSaveBtn != null)
            {
                _viewerSaveBtn.gameObject.SetActive(isText);
                if (_viewerSaveBtnLabel != null)
                    _viewerSaveBtnLabel.text = "保存修改";
            }

            if (_textViewerPane != null) _textViewerPane.SetActive(isText);
            if (_storyViewerPane != null) _storyViewerPane.SetActive(isStory);
            if (_imageViewerPane != null) _imageViewerPane.SetActive(isImage);
            if (_corruptedViewerPane != null) _corruptedViewerPane.SetActive(isCorrupted);

            if (isText && _textEditorInput != null)
            {
                _textEditorInput.SetTextWithoutNotify(file.Content ?? string.Empty);
            }
            else if (isStory)
            {
                Sprite banner = externalImageResolver?.Invoke(file.ImageKey) ?? ResolveImageSprite(file.ImageKey);
                if (_storyBannerFrame != null)
                    _storyBannerFrame.SetActive(banner != null);
                if (_storyBannerImage != null)
                    _storyBannerImage.sprite = banner;
                if (_storyBodyText != null)
                    _storyBodyText.text = string.IsNullOrWhiteSpace(file.Content) ? "（这是一张空白的故事卡片，可改为 .txt 后编辑文字内容）" : file.Content;
            }
            else if (isImage)
            {
                Sprite img = externalImageResolver?.Invoke(file.ImageKey) ?? ResolveImageSprite(file.ImageKey);
                if (_imagePreview != null)
                {
                    _imagePreview.sprite = img;
                    _imagePreview.color = img != null ? Color.white : new Color(1f, 1f, 1f, 0.15f);
                }
                if (_imageSubtitle != null)
                    _imageSubtitle.text = string.IsNullOrWhiteSpace(file.Subtitle) ? file.Name : file.Subtitle;
            }
            else if (isCorrupted)
            {
                if (_corruptedHeadline != null)
                    _corruptedHeadline.text = $"无法以「{file.Extension}」格式打开「{file.Name}」";
                if (_corruptedDetail != null)
                {
                    _corruptedDetail.text =
                        "文件头与当前后缀名不匹配，或该后缀暂不受支持。\n\n" +
                        "提示：尝试点击下方按钮（或右键该文件）修改后缀名为 .txt、.story 或 .img，\n" +
                        "系统会自动匹配或无损还原该文件隐藏的正确形态！";
                }
            }

            PopulateBreadcrumbs(breadcrumbs, onBreadcrumbClicked);
        }

        public void ShowSaveConfirmedFeedback()
        {
            if (_viewerSaveBtnLabel != null)
                _viewerSaveBtnLabel.text = "已保存 ✓";
        }

        public void ClearSelection()
        {
            SetSelectedItem(default, null);
        }

        public void ClearDynamicContent()
        {
            ClearSelection();
            _activeTextSaveCallback = null;
            _activeRenameCallback = null;
            ClearList(_spawnedBreadcrumbs);
            ClearList(_spawnedTiles);
        }

        public Sprite ResolveImageSprite(string key)
        {
            if (string.IsNullOrEmpty(key) || _imageCatalog == null)
                return null;

            for (int i = 0; i < _imageCatalog.Length; i++)
            {
                if (string.Equals(_imageCatalog[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return _imageCatalog[i].Sprite;
            }
            return null;
        }

        private void SetSelectedItem((string Id, bool IsFile) item, DesktopIconHighlight tile)
        {
            if (_selectedTile != null && _selectedTile != tile)
                _selectedTile.SetSelected(false);

            _selectedItem = item;
            _selectedTile = tile;

            if (tile != null)
            {
                tile.SetSelected(true);
                GetComponent<UIWindowFocus>()?.Focus();
            }
        }

        private void CacheVisualTemplates()
        {
            if (_path != null)
                _font = _path.font;
            else if (_fileName != null)
                _font = _fileName.font;

            _folderSprite = ExtractIconSprite(_documents) ?? ExtractIconSprite(_downloads);
            _fileSprite = ExtractIconSprite(_startupMessage) ?? ExtractIconSprite(_note) ?? ExtractIconSprite(_petReadme);
        }

        private static Sprite ExtractIconSprite(Button templateButton)
        {
            if (templateButton == null)
                return null;
            var iconTransform = templateButton.transform.Find("Icon");
            if (iconTransform == null)
                return null;
            var image = iconTransform.GetComponent<Image>();
            return image != null ? image.sprite : null;
        }

        private void BuildSidebarShortcuts()
        {
            if (_home == null)
                return;

            if (_home.transform.Find("Icon") is RectTransform homeIcon)
                homeIcon.sizeDelta = new Vector2(30f, 30f);

            var homeImg = _home.GetComponent<Image>();
            var homeDrop = _home.gameObject.GetComponent<FolderDropTarget>() ?? _home.gameObject.AddComponent<FolderDropTarget>();
            homeDrop.Configure(FolderDropKind.Folder, ComputerFileSystemStore.RootId, homeImg, SidebarNormal, TileDropHover);

            var sidebarParent = _home.transform.parent;
            if (sidebarParent == null)
                return;

            var desktopClone = Instantiate(_home.gameObject, sidebarParent);
            desktopClone.name = "DesktopShortcut";
            var rect = desktopClone.GetComponent<RectTransform>();
            var homeRect = _home.GetComponent<RectTransform>();
            rect.anchoredPosition = new Vector2(homeRect.anchoredPosition.x, homeRect.anchoredPosition.y - 40f);
            rect.sizeDelta = homeRect.sizeDelta;

            var label = desktopClone.transform.Find("Label")?.GetComponent<TMP_Text>();
            if (label != null)
                label.text = "桌面";

            var icon = desktopClone.transform.Find("Icon")?.GetComponent<Image>();
            if (icon != null && _folderSprite != null)
                icon.sprite = _folderSprite;

            var desktopImg = desktopClone.GetComponent<Image>();
            var desktopDrop = desktopClone.GetComponent<FolderDropTarget>() ?? desktopClone.AddComponent<FolderDropTarget>();
            desktopDrop.Configure(FolderDropKind.Folder, ComputerFileSystemStore.DesktopId, desktopImg, SidebarNormal, TileDropHover);

            _sidebarDesktopButton = desktopClone.GetComponent<Button>();
            if (_sidebarDesktopButton != null)
                _sidebarDesktopButton.onClick.RemoveAllListeners();
        }

        private void BuildBreadcrumbBar(Transform contentParent)
        {
            if (_path != null)
                _path.gameObject.SetActive(false);

            var barGo = new GameObject("BreadcrumbBar", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            barGo.transform.SetParent(contentParent, false);
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.offsetMin = new Vector2(16f, -50f);
            barRect.offsetMax = new Vector2(-16f, -14f);
            barGo.GetComponent<Image>().color = AeroTheme.PanelBg;

            var contentGo = new GameObject("BreadcrumbContent", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(barGo.transform, false);
            _breadcrumbContent = contentGo.GetComponent<RectTransform>();
            _breadcrumbContent.anchorMin = new Vector2(0f, 0.5f);
            _breadcrumbContent.anchorMax = new Vector2(0f, 0.5f);
            _breadcrumbContent.pivot = new Vector2(0f, 0.5f);
            _breadcrumbContent.anchoredPosition = Vector2.zero;
            _breadcrumbContent.sizeDelta = new Vector2(0f, 36f);

            var hlg = contentGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 0, 0);
            hlg.spacing = 2f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            var iconGo = new GameObject("LocationIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(_breadcrumbContent, false);
            var locationIcon = iconGo.GetComponent<Image>();
            locationIcon.sprite = ExtractIconSprite(_home) ?? _folderSprite;
            locationIcon.preserveAspect = true;
            locationIcon.raycastTarget = false;
            var iconLayout = iconGo.GetComponent<LayoutElement>();
            iconLayout.preferredWidth = 18f;
            iconLayout.preferredHeight = 18f;

            _breadcrumbScroll = barGo.GetComponent<ScrollRect>();
            _breadcrumbScroll.content = _breadcrumbContent;
            _breadcrumbScroll.viewport = barRect;
            _breadcrumbScroll.horizontal = true;
            _breadcrumbScroll.vertical = false;
            _breadcrumbScroll.movementType = ScrollRect.MovementType.Clamped;
            _breadcrumbScroll.scrollSensitivity = 24f;
        }

        private void BuildIconGridArea(Transform contentParent)
        {
            var scrollGo = new GameObject(
                "DynamicFolderGrid",
                typeof(RectTransform),
                typeof(Image),
                typeof(RectMask2D),
                typeof(ScrollRect),
                typeof(EmptyAreaRightClickHandler),
                typeof(FolderDropTarget));
            scrollGo.transform.SetParent(contentParent, false);
            _dynamicGridRoot = scrollGo;

            var scrollRectTransform = scrollGo.GetComponent<RectTransform>();
            SetContentBelowPath(scrollRectTransform);

            var scrollBg = scrollGo.GetComponent<Image>();
            scrollBg.color = new Color(1f, 1f, 1f, 0f);
            scrollBg.raycastTarget = true;

            _emptyAreaHandler = scrollGo.GetComponent<EmptyAreaRightClickHandler>();
            _emptyAreaHandler.LeftClicked += () =>
            {
                ClearSelection();
                EmptySpaceLeftClicked?.Invoke();
            };
            _emptyAreaHandler.RightClicked += pos =>
            {
                ClearSelection();
                EmptySpaceRightClicked?.Invoke(pos);
            };

            _windowDropTarget = scrollGo.GetComponent<FolderDropTarget>();
            _windowDropTarget.Configure(FolderDropKind.WindowBackground, ComputerFileSystemStore.RootId);

            var gridContentGo = new GameObject("GridContent", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            gridContentGo.transform.SetParent(scrollGo.transform, false);
            _gridContent = gridContentGo.GetComponent<RectTransform>();
            _gridContent.anchorMin = new Vector2(0f, 1f);
            _gridContent.anchorMax = new Vector2(1f, 1f);
            _gridContent.pivot = new Vector2(0.5f, 1f);
            _gridContent.anchoredPosition = Vector2.zero;
            _gridContent.sizeDelta = new Vector2(0f, 0f);

            var glg = gridContentGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(182f, 76f);
            glg.spacing = new Vector2(8f, 8f);
            glg.padding = new RectOffset(2, 2, 4, 12);
            glg.startCorner = GridLayoutGroup.Corner.UpperLeft;
            glg.startAxis = GridLayoutGroup.Axis.Horizontal;
            glg.childAlignment = TextAnchor.UpperLeft;
            glg.constraint = GridLayoutGroup.Constraint.Flexible;

            var csf = gridContentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.content = _gridContent;
            scroll.viewport = scrollRectTransform;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform), typeof(TextMeshProUGUI));
            emptyGo.transform.SetParent(scrollGo.transform, false);
            var emptyRect = emptyGo.GetComponent<RectTransform>();
            emptyRect.anchorMin = new Vector2(0f, 1f);
            emptyRect.anchorMax = new Vector2(1f, 1f);
            emptyRect.pivot = new Vector2(0.5f, 1f);
            emptyRect.anchoredPosition = new Vector2(0f, -28f);
            emptyRect.sizeDelta = new Vector2(0f, 44f);

            _emptyHint = emptyGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_emptyHint, 20f, TextMuted, TextAlignmentOptions.MidlineLeft);
            _emptyHint.text = "此文件夹为空，右键空白处可新建文件夹或文本文档。";
            _emptyHint.raycastTarget = false;
            emptyGo.SetActive(false);
        }

        private void BuildMultiModeFileViewer(Transform contentParent)
        {
            _viewerRoot = new GameObject("DynamicFileViewer", typeof(RectTransform));
            _viewerRoot.transform.SetParent(contentParent, false);
            var rootRect = _viewerRoot.GetComponent<RectTransform>();
            SetContentBelowPath(rootRect);

            // Viewer top header (Title + Kind Badge + Save/Rename buttons)
            var header = new GameObject("ViewerHeader", typeof(RectTransform));
            header.transform.SetParent(_viewerRoot.transform, false);
            var hRect = header.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.anchoredPosition = Vector2.zero;
            hRect.sizeDelta = new Vector2(0f, 44f);

            var titleGo = new GameObject("ViewerTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(header.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 0f);
            tRect.anchorMax = new Vector2(0f, 1f);
            tRect.pivot = new Vector2(0f, 0.5f);
            tRect.anchoredPosition = Vector2.zero;
            tRect.sizeDelta = new Vector2(270f, 0f);
            _viewerTitle = titleGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_viewerTitle, 24f, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _viewerTitle.overflowMode = TextOverflowModes.Ellipsis;

            var badgeGo = new GameObject("KindBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(header.transform, false);
            var bRect = badgeGo.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0f, 0.5f);
            bRect.anchorMax = new Vector2(0f, 0.5f);
            bRect.pivot = new Vector2(0f, 0.5f);
            bRect.anchoredPosition = new Vector2(278f, 0f);
            bRect.sizeDelta = new Vector2(166f, 28f);
            _viewerKindBadgeBg = badgeGo.GetComponent<Image>();

            var badgeTxtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            badgeTxtGo.transform.SetParent(badgeGo.transform, false);
            var btRect = badgeTxtGo.GetComponent<RectTransform>();
            btRect.anchorMin = Vector2.zero;
            btRect.anchorMax = Vector2.one;
            btRect.offsetMin = Vector2.zero;
            btRect.offsetMax = Vector2.zero;
            _viewerKindBadgeLabel = badgeTxtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_viewerKindBadgeLabel, 15f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);

            _viewerSaveBtn = CreateViewerActionButton(header.transform, "SaveTextBtn", "保存修改", Color.white, Accent, AeroTheme.AccentHover, out _viewerSaveBtnLabel);
            var saveRect = _viewerSaveBtn.GetComponent<RectTransform>();
            saveRect.anchorMin = new Vector2(1f, 0.5f);
            saveRect.anchorMax = new Vector2(1f, 0.5f);
            saveRect.pivot = new Vector2(1f, 0.5f);
            saveRect.anchoredPosition = new Vector2(-130f, 0f);
            saveRect.sizeDelta = new Vector2(104f, 34f);
            _viewerSaveBtn.onClick.AddListener(() =>
            {
                if (_textEditorInput != null)
                {
                    _activeTextSaveCallback?.Invoke(_textEditorInput.text);
                    ShowSaveConfirmedFeedback();
                }
            });

            _viewerRenameBtn = CreateViewerActionButton(header.transform, "RenameExtBtn", "改名 / 后缀", TextPrimary, CrumbHover, CrumbPressed, out _);
            var renRect = _viewerRenameBtn.GetComponent<RectTransform>();
            renRect.anchorMin = new Vector2(1f, 0.5f);
            renRect.anchorMax = new Vector2(1f, 0.5f);
            renRect.pivot = new Vector2(1f, 0.5f);
            renRect.anchoredPosition = Vector2.zero;
            renRect.sizeDelta = new Vector2(120f, 34f);
            _viewerRenameBtn.onClick.AddListener(() => _activeRenameCallback?.Invoke());

            // Viewer body container (y = -54, height = 380)
            var body = new GameObject("ViewerBody", typeof(RectTransform));
            body.transform.SetParent(_viewerRoot.transform, false);
            var bodyRect = body.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0f, 0f);
            bodyRect.anchorMax = new Vector2(1f, 1f);
            bodyRect.offsetMin = Vector2.zero;
            bodyRect.offsetMax = new Vector2(0f, -54f);

            BuildTextViewerPane(body.transform);
            BuildStoryViewerPane(body.transform);
            BuildImageViewerPane(body.transform);
            BuildCorruptedViewerPane(body.transform);

            _viewerRoot.SetActive(false);
        }

        private static void SetContentBelowPath(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(16f, 12f);
            rect.offsetMax = new Vector2(-16f, -60f);
        }

        private void BuildTextViewerPane(Transform bodyParent)
        {
            _textViewerPane = new GameObject("TextViewerPane", typeof(RectTransform), typeof(Image));
            _textViewerPane.transform.SetParent(bodyParent, false);
            StretchFill(_textViewerPane.GetComponent<RectTransform>());
            _textViewerPane.GetComponent<Image>().color = BorderColor;

            var inputGo = new GameObject("TextEditorInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inputGo.transform.SetParent(_textViewerPane.transform, false);
            var inRect = inputGo.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(1.5f, 1.5f);
            inRect.offsetMax = new Vector2(-1.5f, -1.5f);
            var bg = inputGo.GetComponent<Image>();
            bg.color = Color.white;

            var vpGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            vpGo.transform.SetParent(inputGo.transform, false);
            var vpRect = vpGo.GetComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = new Vector2(16f, 14f);
            vpRect.offsetMax = new Vector2(-16f, -14f);

            var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(TextMeshProUGUI));
            phGo.transform.SetParent(vpGo.transform, false);
            StretchFill(phGo.GetComponent<RectTransform>());
            var phTmp = phGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(phTmp, 21f, TextMuted, TextAlignmentOptions.TopLeft);
            phTmp.textWrappingMode = TextWrappingModes.Normal;
            phTmp.text = "在这里输入文字内容，点击右上角「保存修改」写入存档…";

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(vpGo.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            var txtTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(txtTmp, 21f, TextPrimary, TextAlignmentOptions.TopLeft);
            txtTmp.textWrappingMode = TextWrappingModes.Normal;

            _textEditorInput = inputGo.GetComponent<TMP_InputField>();
            inputGo.AddComponent<DesktopTextInput>();
            _textEditorInput.targetGraphic = bg;
            _textEditorInput.textViewport = vpRect;
            _textEditorInput.textComponent = txtTmp;
            _textEditorInput.placeholder = phTmp;
            if (_font != null)
                _textEditorInput.fontAsset = _font;
            _textEditorInput.lineType = TMP_InputField.LineType.MultiLineNewline;
            _textEditorInput.caretColor = TextPrimary;
            _textEditorInput.customCaretColor = true;
            _textEditorInput.selectionColor = AeroTheme.WithAlpha(AeroTheme.Accent, 0.28f);
            _textEditorInput.onValueChanged.AddListener(_ =>
            {
                if (_viewerSaveBtnLabel != null)
                    _viewerSaveBtnLabel.text = "保存修改 *";
            });
        }

        private void BuildStoryViewerPane(Transform bodyParent)
        {
            _storyViewerPane = new GameObject("StoryViewerPane", typeof(RectTransform), typeof(Image));
            _storyViewerPane.transform.SetParent(bodyParent, false);
            StretchFill(_storyViewerPane.GetComponent<RectTransform>());
            _storyViewerPane.GetComponent<Image>().color = BorderColor;

            var inner = new GameObject("StoryCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            inner.transform.SetParent(_storyViewerPane.transform, false);
            var inRect = inner.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(2f, 2f);
            inRect.offsetMax = new Vector2(-2f, -2f);
            inner.GetComponent<Image>().color = AeroTheme.WindowBody;

            var vlg = inner.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 18, 22);
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _storyBannerFrame = new GameObject("BannerFrame", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            _storyBannerFrame.transform.SetParent(inner.transform, false);
            _storyBannerFrame.GetComponent<Image>().color = ImageMatteBg;
            var bannerLe = _storyBannerFrame.GetComponent<LayoutElement>();
            bannerLe.preferredHeight = 178f;
            bannerLe.minHeight = 178f;

            var bannerImgGo = new GameObject("BannerImage", typeof(RectTransform), typeof(Image));
            bannerImgGo.transform.SetParent(_storyBannerFrame.transform, false);
            var biRect = bannerImgGo.GetComponent<RectTransform>();
            biRect.anchorMin = Vector2.zero;
            biRect.anchorMax = Vector2.one;
            biRect.offsetMin = new Vector2(8f, 8f);
            biRect.offsetMax = new Vector2(-8f, -8f);
            _storyBannerImage = bannerImgGo.GetComponent<Image>();
            _storyBannerImage.preserveAspect = true;

            var bodyGo = new GameObject("StoryText", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            bodyGo.transform.SetParent(inner.transform, false);
            var textLe = bodyGo.GetComponent<LayoutElement>();
            textLe.flexibleHeight = 1f;
            _storyBodyText = bodyGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_storyBodyText, 22f, TextPrimary, TextAlignmentOptions.Center);
            _storyBodyText.textWrappingMode = TextWrappingModes.Normal;
            _storyBodyText.lineSpacing = 8f;
        }

        private void BuildImageViewerPane(Transform bodyParent)
        {
            _imageViewerPane = new GameObject("ImageViewerPane", typeof(RectTransform), typeof(Image));
            _imageViewerPane.transform.SetParent(bodyParent, false);
            StretchFill(_imageViewerPane.GetComponent<RectTransform>());
            _imageViewerPane.GetComponent<Image>().color = ImageMatteBg;

            var imgGo = new GameObject("PreviewImage", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(_imageViewerPane.transform, false);
            var iRect = imgGo.GetComponent<RectTransform>();
            iRect.anchorMin = Vector2.zero;
            iRect.anchorMax = Vector2.one;
            iRect.offsetMin = new Vector2(18f, 54f);
            iRect.offsetMax = new Vector2(-18f, -14f);
            _imagePreview = imgGo.GetComponent<Image>();
            _imagePreview.preserveAspect = true;

            var capBar = new GameObject("CaptionBar", typeof(RectTransform), typeof(Image));
            capBar.transform.SetParent(_imageViewerPane.transform, false);
            var cRect = capBar.GetComponent<RectTransform>();
            cRect.anchorMin = new Vector2(0f, 0f);
            cRect.anchorMax = new Vector2(1f, 0f);
            cRect.pivot = new Vector2(0.5f, 0f);
            cRect.anchoredPosition = Vector2.zero;
            cRect.sizeDelta = new Vector2(0f, 44f);
            capBar.GetComponent<Image>().color = AeroTheme.WithAlpha(ImageMatteBg, 0.9f);

            var capTxtGo = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
            capTxtGo.transform.SetParent(capBar.transform, false);
            var ctRect = capTxtGo.GetComponent<RectTransform>();
            ctRect.anchorMin = Vector2.zero;
            ctRect.anchorMax = Vector2.one;
            ctRect.offsetMin = new Vector2(16f, 0f);
            ctRect.offsetMax = new Vector2(-16f, 0f);
            _imageSubtitle = capTxtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_imageSubtitle, 18f, Color.white, TextAlignmentOptions.Center);
            _imageSubtitle.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void BuildCorruptedViewerPane(Transform bodyParent)
        {
            _corruptedViewerPane = new GameObject("CorruptedViewerPane", typeof(RectTransform), typeof(Image));
            _corruptedViewerPane.transform.SetParent(bodyParent, false);
            StretchFill(_corruptedViewerPane.GetComponent<RectTransform>());
            _corruptedViewerPane.GetComponent<Image>().color = CorruptedBorder;

            var inner = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(_corruptedViewerPane.transform, false);
            var inRect = inner.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(2f, 2f);
            inRect.offsetMax = new Vector2(-2f, -2f);
            inner.GetComponent<Image>().color = CorruptedPanelBg;

            var badgeGo = new GameObject("ErrorBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(inner.transform, false);
            var bRect = badgeGo.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0.5f, 1f);
            bRect.anchorMax = new Vector2(0.5f, 1f);
            bRect.pivot = new Vector2(0.5f, 1f);
            bRect.anchoredPosition = new Vector2(0f, -38f);
            bRect.sizeDelta = new Vector2(68f, 68f);
            badgeGo.GetComponent<Image>().color = GetExtensionBadgeColor(ComputerFileKind.Corrupted);

            var bangGo = new GameObject("Bang", typeof(RectTransform), typeof(TextMeshProUGUI));
            bangGo.transform.SetParent(badgeGo.transform, false);
            StretchFill(bangGo.GetComponent<RectTransform>());
            var bangTmp = bangGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(bangTmp, 38f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            bangTmp.text = "!";

            var headGo = new GameObject("Headline", typeof(RectTransform), typeof(TextMeshProUGUI));
            headGo.transform.SetParent(inner.transform, false);
            var hRect = headGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.anchoredPosition = new Vector2(0f, -122f);
            hRect.sizeDelta = new Vector2(-48f, 40f);
            _corruptedHeadline = headGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_corruptedHeadline, 23f, new Color(0.58f, 0.14f, 0.14f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);

            var detailGo = new GameObject("Detail", typeof(RectTransform), typeof(TextMeshProUGUI));
            detailGo.transform.SetParent(inner.transform, false);
            var dRect = detailGo.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0f, 1f);
            dRect.anchorMax = new Vector2(1f, 1f);
            dRect.pivot = new Vector2(0.5f, 1f);
            dRect.anchoredPosition = new Vector2(0f, -172f);
            dRect.sizeDelta = new Vector2(-64f, 112f);
            _corruptedDetail = detailGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_corruptedDetail, 19f, TextPrimary, TextAlignmentOptions.Top);
            _corruptedDetail.textWrappingMode = TextWrappingModes.Normal;
            _corruptedDetail.lineSpacing = 6f;

            _corruptedRenameBtn = CreateViewerActionButton(inner.transform, "CorruptedRenameBtn", "重命名 / 修改后缀", Color.white, Accent, AeroTheme.AccentHover, out _);
            var rRect = _corruptedRenameBtn.GetComponent<RectTransform>();
            rRect.anchorMin = new Vector2(0.5f, 0f);
            rRect.anchorMax = new Vector2(0.5f, 0f);
            rRect.pivot = new Vector2(0.5f, 0f);
            rRect.anchoredPosition = new Vector2(0f, 34f);
            rRect.sizeDelta = new Vector2(210f, 42f);
            _corruptedRenameBtn.onClick.AddListener(() => _activeRenameCallback?.Invoke());
        }

        private Button CreateViewerActionButton(Transform parent, string name, string text, Color textColor, Color normalBg, Color hoverBg, out TMP_Text labelRef)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(img, Color.white, _theme.ButtonCornerMultiplier);
            else
                img.color = Color.white;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = normalBg,
                highlightedColor = hoverBg,
                pressedColor = hoverBg,
                selectedColor = hoverBg,
                disabledColor = normalBg,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            labelRef = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelRef, 17f, textColor, TextAlignmentOptions.Center);
            labelRef.text = text;
            labelRef.raycastTarget = false;
            return btn;
        }

        private static void StretchFill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void PopulateBreadcrumbs(IReadOnlyList<ComputerBreadcrumbSegment> segments, Action<string> onBreadcrumbClicked)
        {
            ClearList(_spawnedBreadcrumbs);
            if (_breadcrumbContent == null || segments == null)
                return;

            for (int i = 0; i < segments.Count; i++)
            {
                var sepGo = new GameObject($"Sep_{i}", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                sepGo.transform.SetParent(_breadcrumbContent, false);
                var sepTmp = sepGo.GetComponent<TextMeshProUGUI>();
                ApplyFont(sepTmp, BreadcrumbFontSize, TextMuted, TextAlignmentOptions.Center);
                sepTmp.text = "›";
                sepTmp.raycastTarget = false;
                var sepLayout = sepGo.GetComponent<LayoutElement>();
                sepLayout.preferredWidth = 10f;
                sepLayout.preferredHeight = 30f;
                _spawnedBreadcrumbs.Add(sepGo);

                var seg = segments[i];
                if (seg.IsClickable && !string.IsNullOrEmpty(seg.Id))
                {
                    var btn = CreateCrumbButton($"Crumb_{i}_{seg.Id}", seg.Label, out var bgImg);
                    string capturedId = seg.Id;
                    btn.onClick.AddListener(() => onBreadcrumbClicked?.Invoke(capturedId));

                    var dropTarget = btn.gameObject.AddComponent<FolderDropTarget>();
                    dropTarget.Configure(FolderDropKind.BreadcrumbFolder, capturedId, bgImg, Color.white, TileDropHover);

                    _spawnedBreadcrumbs.Add(btn.gameObject);
                }
                else
                {
                    var curGo = new GameObject($"CrumbCurrent_{i}", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                    curGo.transform.SetParent(_breadcrumbContent, false);
                    var curImg = curGo.GetComponent<Image>();
                    curImg.color = new Color(1f, 1f, 1f, 0f);
                    curImg.raycastTarget = !string.IsNullOrEmpty(seg.Id);

                    if (!string.IsNullOrEmpty(seg.Id))
                    {
                        var dropTarget = curGo.AddComponent<FolderDropTarget>();
                        dropTarget.Configure(FolderDropKind.BreadcrumbFolder, seg.Id, curImg, new Color(1f, 1f, 1f, 0f), TileDropHover);
                    }

                    var hlg = curGo.GetComponent<HorizontalLayoutGroup>();
                    hlg.padding = new RectOffset(3, 3, 2, 2);
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                    hlg.childControlWidth = true;
                    hlg.childControlHeight = true;
                    var layout = curGo.GetComponent<LayoutElement>();
                    layout.preferredHeight = 30f;

                    var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                    labelGo.transform.SetParent(curGo.transform, false);
                    var tmp = labelGo.GetComponent<TextMeshProUGUI>();
                    ApplyFont(tmp, BreadcrumbFontSize, TextPrimary, TextAlignmentOptions.MidlineLeft);
                    tmp.text = seg.Label;
                    tmp.raycastTarget = false;

                    _spawnedBreadcrumbs.Add(curGo);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_breadcrumbContent);
            if (_breadcrumbScroll != null)
            {
                _breadcrumbScroll.StopMovement();
                _breadcrumbScroll.horizontalNormalizedPosition = 1f;
            }
        }

        private Button CreateCrumbButton(string name, string text, out Image bgImage)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(_breadcrumbContent, false);

            bgImage = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImage, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImage.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            btn.colors = new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0f),
                highlightedColor = CrumbHover,
                pressedColor = CrumbPressed,
                selectedColor = CrumbHover,
                disabledColor = new Color(1f, 1f, 1f, 0f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(3, 3, 2, 2);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var layout = go.GetComponent<LayoutElement>();
            layout.preferredHeight = 30f;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(go.transform, false);
            var tmp = labelGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tmp, BreadcrumbFontSize, TextCrumbLink, TextAlignmentOptions.Center);
            tmp.text = text;
            tmp.raycastTarget = false;
            layout.preferredWidth = Mathf.Ceil(tmp.GetPreferredValues(text).x) + hlg.padding.horizontal;

            return btn;
        }

        private void PopulateGridTiles(
            IReadOnlyList<ComputerFolderEntry> folders,
            IReadOnlyList<ComputerFileEntry> files,
            Action<string> onFolderDoubleClicked,
            Action<ComputerFolderEntry, Vector2> onFolderRightClicked,
            Action<ComputerFolderEntry, Sprite, PointerEventData> onFolderDragBegin,
            Action<PointerEventData> onFolderDrag,
            Action<PointerEventData> onFolderDragEnd,
            Action<string> onFileDoubleClicked,
            Action<ComputerFileEntry, Vector2> onFileRightClicked,
            Action<ComputerFileEntry, Sprite, PointerEventData> onFileDragBegin,
            Action<PointerEventData> onFileDrag,
            Action<PointerEventData> onFileDragEnd,
            Func<ComputerFileEntry, DesktopFileVisualStyle> resolveFileVisualStyle = null)
        {
            ClearList(_spawnedTiles);
            if (_gridContent == null)
                return;

            int count = 0;

            if (folders != null)
            {
                for (int i = 0; i < folders.Count; i++)
                {
                    SpawnFolderTile(folders[i], onFolderDoubleClicked, onFolderRightClicked, onFolderDragBegin, onFolderDrag, onFolderDragEnd);
                    count++;
                }
            }

            if (files != null)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    SpawnFileTile(files[i], onFileDoubleClicked, onFileRightClicked, onFileDragBegin, onFileDrag, onFileDragEnd, resolveFileVisualStyle);
                    count++;
                }
            }

            if (_emptyHint != null)
                _emptyHint.gameObject.SetActive(count == 0);
        }

        private void SpawnFolderTile(
            ComputerFolderEntry folder,
            Action<string> onDoubleClicked,
            Action<ComputerFolderEntry, Vector2> onRightClicked,
            Action<ComputerFolderEntry, Sprite, PointerEventData> onDragBegin,
            Action<PointerEventData> onDrag,
            Action<PointerEventData> onDragEnd)
        {
            var key = (folder.Id, IsFile: false);
            var tileGo = CreateIconTileBase($"FolderTile_{folder.Id}", folder.Name, _folderSprite, Color.white, null, Color.clear, out var highlight, out var pointer);

            var captured = folder;
            pointer.CanDrag = !folder.IsBuiltIn;
            pointer.LeftClicked += () => SetSelectedItem(key, highlight);
            pointer.DoubleClicked += () => onDoubleClicked?.Invoke(captured.Id);
            pointer.RightClicked += pos =>
            {
                SetSelectedItem(key, highlight);
                onRightClicked?.Invoke(captured, pos);
            };
            pointer.DragStarted += evt =>
            {
                SetSelectedItem(key, highlight);
                onDragBegin?.Invoke(captured, _folderSprite, evt);
            };
            pointer.Dragged += evt => onDrag?.Invoke(evt);
            pointer.DragEnded += evt => onDragEnd?.Invoke(evt);

            var dropTarget = tileGo.AddComponent<FolderDropTarget>();
            dropTarget.Configure(FolderDropKind.Folder, folder.Id, iconHighlight: highlight);

            _spawnedTiles.Add(tileGo);
        }

        private void SpawnFileTile(
            ComputerFileEntry file,
            Action<string> onDoubleClicked,
            Action<ComputerFileEntry, Vector2> onRightClicked,
            Action<ComputerFileEntry, Sprite, PointerEventData> onDragBegin,
            Action<PointerEventData> onDrag,
            Action<PointerEventData> onDragEnd,
            Func<ComputerFileEntry, DesktopFileVisualStyle> resolveFileVisualStyle = null)
        {
            var key = (file.Id, IsFile: true);
            Color iconTint = file.Kind == ComputerFileKind.Corrupted
                ? CorruptedIconTint
                : (file.Kind == ComputerFileKind.Archive ? ArchiveIconTint : Color.white);
            string badgeText = ComputerFileExtensions.GetBadgeText(file.Extension);
            Color badgeColor = GetExtensionBadgeColor(file.Kind);
            Sprite resolvedSprite = _fileSprite;
            bool enableGlow = false;
            Color glowColor = Color.clear;

            if (resolveFileVisualStyle != null)
            {
                var style = resolveFileVisualStyle(file);
                if (style.HasSpecialVisual)
                {
                    if (style.CustomIconSprite != null)
                        resolvedSprite = style.CustomIconSprite;
                    iconTint = style.IconTintColor;
                    if (style.HasCustomBadgeColor)
                        badgeColor = style.BadgeColor;
                    if (!string.IsNullOrWhiteSpace(style.BadgeText))
                        badgeText = style.BadgeText;
                    enableGlow = style.EnableGlowOutline;
                    glowColor = style.GlowOutlineColor;
                }
            }

            var tileGo = CreateIconTileBase(
                $"FileTile_{file.Id}",
                file.Name,
                resolvedSprite,
                iconTint,
                badgeText,
                badgeColor,
                out var highlight,
                out var pointer,
                enableGlow,
                glowColor);
            var captured = file;
            pointer.CanDrag = true;
            pointer.LeftClicked += () => SetSelectedItem(key, highlight);
            pointer.DoubleClicked += () => onDoubleClicked?.Invoke(captured.Id);
            pointer.RightClicked += pos =>
            {
                SetSelectedItem(key, highlight);
                onRightClicked?.Invoke(captured, pos);
            };
            pointer.DragStarted += evt =>
            {
                SetSelectedItem(key, highlight);
                onDragBegin?.Invoke(captured, _fileSprite, evt);
            };
            pointer.Dragged += evt => onDrag?.Invoke(evt);
            pointer.DragEnded += evt => onDragEnd?.Invoke(evt);

            _spawnedTiles.Add(tileGo);
        }

        private GameObject CreateIconTileBase(
            string name,
            string labelText,
            Sprite iconSprite,
            Color iconTint,
            string badgeText,
            Color badgeBgColor,
            out DesktopIconHighlight highlight,
            out FolderIconPointerHandler pointer,
            bool enableGlowOutline = false,
            Color glowOutlineColor = default)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(FolderIconPointerHandler), typeof(DesktopIconHighlight));
            go.transform.SetParent(_gridContent, false);

            var bgImg = go.GetComponent<Image>();
            bgImg.raycastTarget = true;
            highlight = go.GetComponent<DesktopIconHighlight>();
            highlight.Configure(bgImg, onLightSurface: true);

            pointer = go.GetComponent<FolderIconPointerHandler>();

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = iconRect.anchorMin;
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(8f, 2f);
            iconRect.sizeDelta = new Vector2(TileIconSize, TileIconSize);

            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            iconImg.color = iconSprite != null ? iconTint : CrumbPressed;

            if (enableGlowOutline)
            {
                var haloGo = new GameObject("GlowHalo", typeof(RectTransform), typeof(Image));
                haloGo.transform.SetParent(go.transform, false);
                haloGo.transform.SetSiblingIndex(0);
                var hRect = haloGo.GetComponent<RectTransform>();
                hRect.anchorMin = iconRect.anchorMin;
                hRect.anchorMax = iconRect.anchorMax;
                hRect.pivot = iconRect.pivot;
                hRect.anchoredPosition = new Vector2(5f, 2f);
                hRect.sizeDelta = new Vector2(TileIconSize + 6f, TileIconSize + 6f);
                var hImg = haloGo.GetComponent<Image>();
                hImg.color = new Color(glowOutlineColor.r, glowOutlineColor.g, glowOutlineColor.b, 0.24f);
                hImg.raycastTarget = false;
                var hOutline = haloGo.AddComponent<Outline>();
                hOutline.effectColor = glowOutlineColor;
                hOutline.effectDistance = new Vector2(2f, -2f);

                var iconOutline = iconGo.AddComponent<Outline>();
                iconOutline.effectColor = glowOutlineColor;
                iconOutline.effectDistance = new Vector2(2f, -2f);
            }

            if (!string.IsNullOrEmpty(badgeText))
            {
                var badgeGo = new GameObject("ExtBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(iconGo.transform, false);
                var bRect = badgeGo.GetComponent<RectTransform>();
                bRect.anchorMin = new Vector2(1f, 0f);
                bRect.anchorMax = new Vector2(1f, 0f);
                bRect.pivot = new Vector2(1f, 0f);
                bRect.anchoredPosition = new Vector2(3f, -2f);
                bRect.sizeDelta = new Vector2(34f, 15f);
                var bImg = badgeGo.GetComponent<Image>();
                bImg.color = badgeBgColor;
                bImg.raycastTarget = false;

                var bTxtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                bTxtGo.transform.SetParent(badgeGo.transform, false);
                StretchFill(bTxtGo.GetComponent<RectTransform>());
                var bTmp = bTxtGo.GetComponent<TextMeshProUGUI>();
                ApplyFont(bTmp, 11f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
                bTmp.text = badgeText;
                bTmp.raycastTarget = false;
            }

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(go.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(TileIconSize + 16f, 4f);
            labelRect.offsetMax = new Vector2(-6f, -4f);

            var label = labelGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(label, 16f, TextPrimary, TextAlignmentOptions.MidlineLeft);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.maxVisibleLines = 2;
            label.text = labelText;
            label.raycastTarget = false;

            return go;
        }

        private void ApplyFont(TMP_Text tmp, float size, Color color, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
        {
            if (_font != null)
                tmp.font = _font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.richText = false;
        }

        private static void ClearList(List<GameObject> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null)
                {
                    list[i].SetActive(false);
                    Destroy(list[i]);
                }
            }
            list.Clear();
        }
    }
}
