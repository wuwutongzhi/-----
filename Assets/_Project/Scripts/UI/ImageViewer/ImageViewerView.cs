using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DesktopGame
{
    public readonly struct GalleryImageItem
    {
        public readonly string FileId;
        public readonly string FileName;
        public readonly string FolderName;
        public readonly string Subtitle;
        public readonly Sprite Sprite;

        public GalleryImageItem(string fileId, string fileName, string folderName, string subtitle, Sprite sprite)
        {
            FileId = fileId;
            FileName = fileName;
            FolderName = folderName;
            Subtitle = subtitle;
            Sprite = sprite;
        }
    }

    /// <summary>
    /// Clean, sidebar-free DreamOS-inspired Photo Gallery + Multi-Image Viewer window.
    /// Library mode shows tightly left-aligned "全部" and "指定文件夹..." scope buttons;
    /// Viewer mode provides floating < / > arrows, scrollable bottom multi-image thumbnail filmstrip,
    /// mouse-wheel zoom, double-click zoom reset, and keyboard navigation.
    /// </summary>
    public sealed class ImageViewerView : DesktopWindowView
    {
        private sealed class ViewportZoomHandler : MonoBehaviour, IScrollHandler, IPointerClickHandler
        {
            public ImageViewerView Owner;

            public void OnScroll(PointerEventData eventData)
            {
                Owner?.AdjustZoom(eventData.scrollDelta.y * 0.14f);
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left && eventData.clickCount >= 2)
                    Owner?.ResetZoom();
            }
        }

        private static readonly Color HeaderBg = new(0.102f, 0.125f, 0.169f, 1f);
        private static readonly Color CanvasBg = new(0.063f, 0.082f, 0.114f, 1f);
        private static readonly Color FilmstripBg = new(0.078f, 0.098f, 0.133f, 1f);
        private static readonly Color CardBg = new(0.102f, 0.129f, 0.173f, 1f);
        private static readonly Color CardHoverBg = new(0.141f, 0.180f, 0.243f, 1f);
        private static readonly Color CardActiveBg = new(0.155f, 0.245f, 0.370f, 1f);
        private static readonly Color AccentBlue = new(0.212f, 0.518f, 0.855f, 1f);
        private static readonly Color AccentBlueHover = new(0.275f, 0.580f, 0.910f, 1f);
        private static readonly Color PillIdleBg = new(0.145f, 0.180f, 0.239f, 1f);
        private static readonly Color PillHoverBg = new(0.196f, 0.243f, 0.318f, 1f);
        private static readonly Color TextLight = new(0.945f, 0.965f, 0.990f, 1f);
        private static readonly Color TextMuted = new(0.600f, 0.675f, 0.770f, 1f);
        private static readonly Color SubtleDivider = new(1f, 1f, 1f, 0.06f);
        private static readonly Color FolderTagBg = new(0.05f, 0.07f, 0.11f, 0.84f);

        private const float HeaderHeight = 56f;
        private const float FilmstripHeight = 82f;

        [SerializeField] private TMP_Text _title;
        [SerializeField] private RectTransform _viewport;
        [SerializeField] private Image _previewImage;

        private readonly List<GameObject> _spawnedCards = new();
        private readonly List<GameObject> _spawnedThumbnails = new();
        private readonly Dictionary<string, Image> _thumbnailBorders = new(StringComparer.Ordinal);

        private DesktopThemeConfig _theme;
        private TMP_FontAsset _font;
        private bool _uiBuilt;
        private float _zoom = 1f;
        private bool _inViewerMode;
        private string _lastLibrarySignature;
        private string _lastFilmstripSignature;

        // Library header (no sidebar: ONLY 全部 + 指定文件夹...)
        private GameObject _libraryHeaderGroup;
        private Button _scopeAllBtn;
        private Image _scopeAllBg;
        private TMP_Text _scopeAllLabel;
        private Button _scopeFolderBtn;
        private Image _scopeFolderBg;
        private TMP_Text _scopeFolderLabel;

        // Viewer header (Back + Two-line title/subtitle + counter + zoom)
        private GameObject _viewerHeaderGroup;
        private Button _backToLibraryBtn;
        private TMP_Text _viewerTitleText;
        private TMP_Text _viewerSubtitleText;
        private TMP_Text _viewerCounterText;
        private Button _zoomResetBtn;
        private TMP_Text _zoomLabel;

        // Main panes
        private GameObject _libraryPane;
        private RectTransform _libraryGridContent;
        private TMP_Text _emptyHintText;

        private GameObject _viewerPane;
        private RectTransform _viewerStageRect;
        private Button _prevSideBtn;
        private Button _nextSideBtn;
        private RectTransform _filmstripContent;

        public event Action BackToLibraryClicked;
        public event Action AllScopeClicked;
        public event Action PickFolderClicked;
        public event Action PrevClicked;
        public event Action NextClicked;
        public event Action<string> LibraryItemClicked;

        public bool IsInViewerMode => _inViewerMode;

        public override void OnInitializeView()
        {
            base.OnInitializeView();
            EnsureGalleryUi();
        }

        public void SetTheme(DesktopThemeConfig theme) => _theme = theme;

        public void EnsureGalleryUi()
        {
            if (_uiBuilt || _viewport == null)
                return;
            _uiBuilt = true;

            if (_title != null)
                _font = _title.font;

            var vpBg = _viewport.GetComponent<Image>();
            if (vpBg != null)
                vpBg.color = CanvasBg;

            BuildHeaderBar();
            BuildLibraryPane();
            BuildViewerPane();
        }

        public void SetScopeBar(string selectedFolderName, bool isFolderScope, int folderCount, int allCount)
        {
            EnsureGalleryUi();

            if (_scopeAllBtn != null)
            {
                if (_scopeAllLabel != null)
                    _scopeAllLabel.text = $"全部 ({allCount})";
                ApplyPillState(_scopeAllBtn, _scopeAllBg, !isFolderScope);
            }

            if (_scopeFolderBtn != null)
            {
                if (_scopeFolderLabel != null)
                {
                    _scopeFolderLabel.text = isFolderScope && !string.IsNullOrEmpty(selectedFolderName)
                        ? $"指定文件夹：{selectedFolderName} ({folderCount})"
                        : "指定文件夹...";
                }
                ApplyPillState(_scopeFolderBtn, _scopeFolderBg, isFolderScope);
            }
        }

        public void ShowLibrary(IReadOnlyList<GalleryImageItem> items, string activeFileId, string emptyMessage)
        {
            EnsureGalleryUi();
            _inViewerMode = false;

            if (_title != null)
                _title.text = "图库";
            if (_libraryHeaderGroup != null) _libraryHeaderGroup.SetActive(true);
            if (_viewerHeaderGroup != null) _viewerHeaderGroup.SetActive(false);
            if (_libraryPane != null) _libraryPane.SetActive(true);
            if (_viewerPane != null) _viewerPane.SetActive(false);

            int count = items != null ? items.Count : 0;
            if (_emptyHintText != null)
            {
                _emptyHintText.gameObject.SetActive(count == 0);
                _emptyHintText.text = string.IsNullOrEmpty(emptyMessage)
                    ? "当前范围暂无图片文件，可切换「全部」或点击「指定文件夹」浏览其他目录。"
                    : emptyMessage;
            }

            string sig = BuildListSignature(items, activeFileId);
            if (string.Equals(_lastLibrarySignature, sig, StringComparison.Ordinal))
                return;

            _lastLibrarySignature = sig;
            ClearLibraryCards();
            if (_libraryGridContent == null)
                return;

            for (int i = 0; i < count; i++)
                SpawnGalleryCard(items[i], string.Equals(items[i].FileId, activeFileId, StringComparison.Ordinal));

            LayoutRebuilder.ForceRebuildLayoutImmediate(_libraryGridContent);
        }

        public void ShowViewer(IReadOnlyList<GalleryImageItem> allScopeItems, int activeIndex)
        {
            EnsureGalleryUi();
            if (allScopeItems == null || activeIndex < 0 || activeIndex >= allScopeItems.Count)
                return;

            var item = allScopeItems[activeIndex];
            _inViewerMode = true;

            if (_title != null)
                _title.text = string.IsNullOrEmpty(item.FileName) ? "图库" : item.FileName;
            if (_libraryHeaderGroup != null) _libraryHeaderGroup.SetActive(false);
            if (_viewerHeaderGroup != null) _viewerHeaderGroup.SetActive(true);
            if (_libraryPane != null) _libraryPane.SetActive(false);
            if (_viewerPane != null) _viewerPane.SetActive(true);

            if (_viewerTitleText != null)
                _viewerTitleText.text = item.FileName ?? string.Empty;
            if (_viewerSubtitleText != null)
            {
                string folder = string.IsNullOrEmpty(item.FolderName) ? "我的电脑" : item.FolderName;
                _viewerSubtitleText.text = string.IsNullOrWhiteSpace(item.Subtitle)
                    ? $"目录：{folder}  ·  滚轮缩放 · 双击还原 · 方向键切图"
                    : $"{folder}  ·  {item.Subtitle}";
            }

            if (_previewImage != null)
            {
                _previewImage.sprite = item.Sprite;
                _previewImage.preserveAspect = true;
                _previewImage.color = item.Sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.14f);
            }

            bool canNavigate = allScopeItems.Count > 1;
            if (_prevSideBtn != null) _prevSideBtn.interactable = canNavigate;
            if (_nextSideBtn != null) _nextSideBtn.interactable = canNavigate;
            if (_viewerCounterText != null)
                _viewerCounterText.text = $"{activeIndex + 1} / {allScopeItems.Count}";

            RebuildFilmstripIfNeeded(allScopeItems, item.FileId);
            ResetZoom();
        }

        public void AdjustZoom(float delta)
        {
            _zoom = Mathf.Clamp(_zoom + delta, 1f, 3.5f);
            if (_previewImage != null)
                _previewImage.rectTransform.localScale = Vector3.one * _zoom;
            UpdateZoomLabel();
        }

        public void ResetZoom()
        {
            _zoom = 1f;
            if (_previewImage != null)
                _previewImage.rectTransform.localScale = Vector3.one;
            UpdateZoomLabel();
        }

        public void ClearDynamicItems()
        {
            _lastLibrarySignature = null;
            _lastFilmstripSignature = null;
            ClearLibraryCards();
            ClearFilmstrip();
        }

        private void ClearLibraryCards()
        {
            for (int i = 0; i < _spawnedCards.Count; i++)
            {
                if (_spawnedCards[i] != null)
                {
                    _spawnedCards[i].SetActive(false);
                    _spawnedCards[i].transform.SetParent(null, false);
                    Destroy(_spawnedCards[i]);
                }
            }
            _spawnedCards.Clear();
        }

        private void ClearFilmstrip()
        {
            _thumbnailBorders.Clear();
            for (int i = 0; i < _spawnedThumbnails.Count; i++)
            {
                if (_spawnedThumbnails[i] != null)
                {
                    _spawnedThumbnails[i].SetActive(false);
                    _spawnedThumbnails[i].transform.SetParent(null, false);
                    Destroy(_spawnedThumbnails[i]);
                }
            }
            _spawnedThumbnails.Clear();
        }

        private void Update()
        {
            if (!_inViewerMode || !gameObject.activeInHierarchy)
                return;

            var kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.leftArrowKey.wasPressedThisFrame)
                PrevClicked?.Invoke();
            else if (kb.rightArrowKey.wasPressedThisFrame)
                NextClicked?.Invoke();
            else if (kb.escapeKey.wasPressedThisFrame)
                BackToLibraryClicked?.Invoke();
        }

        private void UpdateZoomLabel()
        {
            if (_zoomLabel != null)
                _zoomLabel.text = $"{Mathf.RoundToInt(_zoom * 100f)}%";
        }

        private void BuildHeaderBar()
        {
            var barGo = new GameObject("DreamHeaderBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(_viewport, false);
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.offsetMin = new Vector2(0f, -HeaderHeight);
            barRect.offsetMax = Vector2.zero;
            barGo.GetComponent<Image>().color = HeaderBg;

            var dividerGo = new GameObject("BottomLine", typeof(RectTransform), typeof(Image));
            dividerGo.transform.SetParent(barGo.transform, false);
            var dRect = dividerGo.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0f, 0f);
            dRect.anchorMax = new Vector2(1f, 0f);
            dRect.pivot = new Vector2(0.5f, 0f);
            dRect.sizeDelta = new Vector2(0f, 1f);
            var dImg = dividerGo.GetComponent<Image>();
            dImg.color = SubtleDivider;
            dImg.raycastTarget = false;

            // Library Header: ONLY 全部 + 指定文件夹... tightly left-aligned!
            _libraryHeaderGroup = new GameObject("LibraryHeaderGroup", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            _libraryHeaderGroup.transform.SetParent(barGo.transform, false);
            var lhRect = _libraryHeaderGroup.GetComponent<RectTransform>();
            lhRect.anchorMin = Vector2.zero;
            lhRect.anchorMax = Vector2.one;
            lhRect.offsetMin = new Vector2(16f, 11f);
            lhRect.offsetMax = new Vector2(-16f, -11f);

            var lhHlg = _libraryHeaderGroup.GetComponent<HorizontalLayoutGroup>();
            lhHlg.spacing = 10f;
            lhHlg.childAlignment = TextAnchor.MiddleLeft;
            lhHlg.childControlWidth = true;
            lhHlg.childControlHeight = true;
            lhHlg.childForceExpandWidth = false;
            lhHlg.childForceExpandHeight = false;

            _scopeAllBtn = CreateAutoPillButton(_libraryHeaderGroup.transform, "ScopeAllBtn", "全部 (0)", 98f, AccentBlue, out _scopeAllBg, out _scopeAllLabel);
            _scopeAllBtn.onClick.AddListener(() => AllScopeClicked?.Invoke());

            _scopeFolderBtn = CreateAutoPillButton(_libraryHeaderGroup.transform, "ScopeFolderBtn", "指定文件夹...", 172f, PillIdleBg, out _scopeFolderBg, out _scopeFolderLabel);
            _scopeFolderBtn.onClick.AddListener(() => PickFolderClicked?.Invoke());

            // Viewer Header: Back button + DreamOS two-line title/subtitle + counter & zoom
            _viewerHeaderGroup = new GameObject("ViewerHeaderGroup", typeof(RectTransform));
            _viewerHeaderGroup.transform.SetParent(barGo.transform, false);
            StretchFill(_viewerHeaderGroup.GetComponent<RectTransform>());

            _backToLibraryBtn = CreateFixedPillButton(_viewerHeaderGroup.transform, "BackBtn", "◀ 图库", new Vector2(14f, 0f), new Vector2(78f, 32f), PillIdleBg, out _, out _);
            _backToLibraryBtn.onClick.AddListener(() => BackToLibraryClicked?.Invoke());

            var titleGo = new GameObject("PhotoTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(_viewerHeaderGroup.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 0.5f);
            tRect.anchorMax = new Vector2(0.74f, 1f);
            tRect.offsetMin = new Vector2(106f, 0f);
            tRect.offsetMax = new Vector2(-8f, -5f);
            _viewerTitleText = titleGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_viewerTitleText, 17f, TextLight, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _viewerTitleText.raycastTarget = false;

            var subGo = new GameObject("PhotoSubtitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            subGo.transform.SetParent(_viewerHeaderGroup.transform, false);
            var sRect = subGo.GetComponent<RectTransform>();
            sRect.anchorMin = new Vector2(0f, 0f);
            sRect.anchorMax = new Vector2(0.74f, 0.5f);
            sRect.offsetMin = new Vector2(106f, 5f);
            sRect.offsetMax = new Vector2(-8f, 0f);
            _viewerSubtitleText = subGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_viewerSubtitleText, 12.5f, TextMuted, TextAlignmentOptions.MidlineLeft);
            _viewerSubtitleText.raycastTarget = false;

            var rightGroup = new GameObject("ViewerRightTools", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            rightGroup.transform.SetParent(_viewerHeaderGroup.transform, false);
            var rRect = rightGroup.GetComponent<RectTransform>();
            rRect.anchorMin = new Vector2(0.72f, 0f);
            rRect.anchorMax = new Vector2(1f, 1f);
            rRect.offsetMin = new Vector2(0f, 12f);
            rRect.offsetMax = new Vector2(-14f, -12f);

            var rHlg = rightGroup.GetComponent<HorizontalLayoutGroup>();
            rHlg.spacing = 8f;
            rHlg.childAlignment = TextAnchor.MiddleRight;
            rHlg.childControlWidth = true;
            rHlg.childControlHeight = true;
            rHlg.childForceExpandWidth = false;
            rHlg.childForceExpandHeight = false;

            var cntGo = new GameObject("Counter", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            cntGo.transform.SetParent(rightGroup.transform, false);
            var cntLe = cntGo.GetComponent<LayoutElement>();
            cntLe.preferredWidth = 54f;
            cntLe.minWidth = 54f;
            cntLe.preferredHeight = 32f;
            _viewerCounterText = cntGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_viewerCounterText, 14f, TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            _viewerCounterText.raycastTarget = false;

            _zoomResetBtn = CreateAutoPillButton(rightGroup.transform, "ZoomBtn", "100%", 60f, PillIdleBg, out _, out _zoomLabel);
            _zoomResetBtn.onClick.AddListener(ResetZoom);

            _viewerHeaderGroup.SetActive(false);
        }

        private void BuildLibraryPane()
        {
            _libraryPane = new GameObject("GalleryLibraryPane", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            _libraryPane.transform.SetParent(_viewport, false);
            var paneRect = _libraryPane.GetComponent<RectTransform>();
            paneRect.anchorMin = Vector2.zero;
            paneRect.anchorMax = Vector2.one;
            paneRect.offsetMin = Vector2.zero;
            paneRect.offsetMax = new Vector2(0f, -HeaderHeight);
            _libraryPane.GetComponent<Image>().color = CanvasBg;

            var gridGo = new GameObject("GridContent", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            gridGo.transform.SetParent(_libraryPane.transform, false);
            _libraryGridContent = gridGo.GetComponent<RectTransform>();
            _libraryGridContent.anchorMin = new Vector2(0f, 1f);
            _libraryGridContent.anchorMax = new Vector2(1f, 1f);
            _libraryGridContent.pivot = new Vector2(0.5f, 1f);
            _libraryGridContent.anchoredPosition = Vector2.zero;
            _libraryGridContent.sizeDelta = Vector2.zero;

            var glg = gridGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(216f, 184f);
            glg.spacing = new Vector2(14f, 14f);
            glg.padding = new RectOffset(18, 18, 16, 20);
            glg.startCorner = GridLayoutGroup.Corner.UpperLeft;
            glg.startAxis = GridLayoutGroup.Axis.Horizontal;
            glg.childAlignment = TextAnchor.UpperLeft;
            glg.constraint = GridLayoutGroup.Constraint.Flexible;

            var csf = gridGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = _libraryPane.GetComponent<ScrollRect>();
            scroll.content = _libraryGridContent;
            scroll.viewport = paneRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform), typeof(TextMeshProUGUI));
            emptyGo.transform.SetParent(_libraryPane.transform, false);
            var eRect = emptyGo.GetComponent<RectTransform>();
            eRect.anchorMin = new Vector2(0.1f, 0.35f);
            eRect.anchorMax = new Vector2(0.9f, 0.65f);
            eRect.offsetMin = Vector2.zero;
            eRect.offsetMax = Vector2.zero;
            _emptyHintText = emptyGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_emptyHintText, 16f, TextMuted, TextAlignmentOptions.Center);
            _emptyHintText.textWrappingMode = TextWrappingModes.Normal;
            _emptyHintText.raycastTarget = false;
            emptyGo.SetActive(false);
        }

        private void BuildViewerPane()
        {
            _viewerPane = new GameObject("GalleryViewerPane", typeof(RectTransform));
            _viewerPane.transform.SetParent(_viewport, false);
            var paneRect = _viewerPane.GetComponent<RectTransform>();
            paneRect.anchorMin = Vector2.zero;
            paneRect.anchorMax = Vector2.one;
            paneRect.offsetMin = Vector2.zero;
            paneRect.offsetMax = new Vector2(0f, -HeaderHeight);

            var stageGo = new GameObject("ImageStage", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            stageGo.transform.SetParent(_viewerPane.transform, false);
            _viewerStageRect = stageGo.GetComponent<RectTransform>();
            _viewerStageRect.anchorMin = Vector2.zero;
            _viewerStageRect.anchorMax = Vector2.one;
            _viewerStageRect.offsetMin = new Vector2(0f, FilmstripHeight);
            _viewerStageRect.offsetMax = Vector2.zero;
            stageGo.GetComponent<Image>().color = CanvasBg;

            var zoomHandler = stageGo.GetComponent<ViewportZoomHandler>();
            if (zoomHandler == null)
                zoomHandler = stageGo.AddComponent<ViewportZoomHandler>();
            zoomHandler.Owner = this;

            if (_previewImage != null)
            {
                _previewImage.transform.SetParent(_viewerStageRect, false);
                var pRect = _previewImage.rectTransform;
                pRect.anchorMin = Vector2.zero;
                pRect.anchorMax = Vector2.one;
                pRect.offsetMin = new Vector2(68f, 14f);
                pRect.offsetMax = new Vector2(-68f, -14f);
                _previewImage.preserveAspect = true;
                _previewImage.raycastTarget = false;
            }

            _prevSideBtn = CreateSideArrowButton(_viewerStageRect, "SidePrevBtn", "<", isLeft: true);
            _prevSideBtn.onClick.AddListener(() => PrevClicked?.Invoke());

            _nextSideBtn = CreateSideArrowButton(_viewerStageRect, "SideNextBtn", ">", isLeft: false);
            _nextSideBtn.onClick.AddListener(() => NextClicked?.Invoke());

            // Bottom Multi-Image Thumbnail Filmstrip Bar
            var stripGo = new GameObject("ThumbnailFilmstrip", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            stripGo.transform.SetParent(_viewerPane.transform, false);
            var stRect = stripGo.GetComponent<RectTransform>();
            stRect.anchorMin = new Vector2(0f, 0f);
            stRect.anchorMax = new Vector2(1f, 0f);
            stRect.pivot = new Vector2(0.5f, 0f);
            stRect.sizeDelta = new Vector2(0f, FilmstripHeight);
            stripGo.GetComponent<Image>().color = FilmstripBg;

            var topLine = new GameObject("TopLine", typeof(RectTransform), typeof(Image));
            topLine.transform.SetParent(stripGo.transform, false);
            var tlRect = topLine.GetComponent<RectTransform>();
            tlRect.anchorMin = new Vector2(0f, 1f);
            tlRect.anchorMax = new Vector2(1f, 1f);
            tlRect.pivot = new Vector2(0.5f, 1f);
            tlRect.sizeDelta = new Vector2(0f, 1f);
            var tlImg = topLine.GetComponent<Image>();
            tlImg.color = SubtleDivider;
            tlImg.raycastTarget = false;

            var contentGo = new GameObject("StripContent", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(stripGo.transform, false);
            _filmstripContent = contentGo.GetComponent<RectTransform>();
            _filmstripContent.anchorMin = new Vector2(0f, 0.5f);
            _filmstripContent.anchorMax = new Vector2(0f, 0.5f);
            _filmstripContent.pivot = new Vector2(0f, 0.5f);
            _filmstripContent.anchoredPosition = Vector2.zero;
            _filmstripContent.sizeDelta = new Vector2(0f, FilmstripHeight);

            var hlg = contentGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 10, 10);
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            var scroll = stripGo.GetComponent<ScrollRect>();
            scroll.content = _filmstripContent;
            scroll.viewport = stRect;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;

            _viewerPane.SetActive(false);
        }

        private void RebuildFilmstripIfNeeded(IReadOnlyList<GalleryImageItem> items, string activeFileId)
        {
            if (_filmstripContent == null)
                return;

            string listSig = BuildListSignature(items, string.Empty);
            if (!string.Equals(_lastFilmstripSignature, listSig, StringComparison.Ordinal))
            {
                _lastFilmstripSignature = listSig;
                ClearFilmstrip();

                for (int i = 0; i < items.Count; i++)
                    SpawnFilmstripThumb(items[i]);

                LayoutRebuilder.ForceRebuildLayoutImmediate(_filmstripContent);
            }

            foreach (var kv in _thumbnailBorders)
            {
                if (kv.Value != null)
                {
                    bool active = string.Equals(kv.Key, activeFileId, StringComparison.Ordinal);
                    kv.Value.color = active ? AccentBlue : new Color(1f, 1f, 1f, 0.14f);
                }
            }
        }

        private void SpawnFilmstripThumb(GalleryImageItem item)
        {
            var go = new GameObject($"Thumb_{item.FileId}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(_filmstripContent, false);

            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 92f;
            le.minWidth = 92f;
            le.preferredHeight = 60f;

            var borderImg = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(borderImg, new Color(1f, 1f, 1f, 0.14f), _theme.ButtonCornerMultiplier);
            else
                borderImg.color = new Color(1f, 1f, 1f, 0.14f);
            _thumbnailBorders[item.FileId] = borderImg;

            var innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            innerGo.transform.SetParent(go.transform, false);
            var inRect = innerGo.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(2.5f, 2.5f);
            inRect.offsetMax = new Vector2(-2.5f, -2.5f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.color = new Color(0.05f, 0.07f, 0.10f, 1f);
            inImg.raycastTarget = false;

            var picGo = new GameObject("Pic", typeof(RectTransform), typeof(Image));
            picGo.transform.SetParent(innerGo.transform, false);
            StretchFill(picGo.GetComponent<RectTransform>());
            var picImg = picGo.GetComponent<Image>();
            picImg.sprite = item.Sprite;
            picImg.preserveAspect = true;
            picImg.color = item.Sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.16f);
            picImg.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = borderImg;
            btn.transition = Selectable.Transition.None;
            string capturedId = item.FileId;
            btn.onClick.AddListener(() => LibraryItemClicked?.Invoke(capturedId));

            _spawnedThumbnails.Add(go);
        }

        private void SpawnGalleryCard(GalleryImageItem item, bool isActive)
        {
            var cardGo = new GameObject($"PhotoCard_{item.FileId}", typeof(RectTransform), typeof(Image), typeof(Button));
            cardGo.transform.SetParent(_libraryGridContent, false);

            var bgImg = cardGo.GetComponent<Image>();
            Color baseCol = isActive ? CardActiveBg : CardBg;
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImg, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImg.color = Color.white;

            var btn = cardGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.colors = new ColorBlock
            {
                normalColor = baseCol,
                highlightedColor = isActive ? CardActiveBg : CardHoverBg,
                pressedColor = CardActiveBg,
                selectedColor = CardHoverBg,
                disabledColor = CardBg,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            string capturedId = item.FileId;
            btn.onClick.AddListener(() => LibraryItemClicked?.Invoke(capturedId));

            var thumbFrame = new GameObject("ThumbFrame", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            thumbFrame.transform.SetParent(cardGo.transform, false);
            var tfRect = thumbFrame.GetComponent<RectTransform>();
            tfRect.anchorMin = Vector2.zero;
            tfRect.anchorMax = Vector2.one;
            tfRect.offsetMin = new Vector2(8f, 42f);
            tfRect.offsetMax = new Vector2(-8f, -8f);
            var tfImg = thumbFrame.GetComponent<Image>();
            tfImg.color = new Color(0.04f, 0.055f, 0.082f, 1f);
            tfImg.raycastTarget = false;

            var thumbGo = new GameObject("Thumb", typeof(RectTransform), typeof(Image));
            thumbGo.transform.SetParent(thumbFrame.transform, false);
            StretchFill(thumbGo.GetComponent<RectTransform>());
            var thumbImg = thumbGo.GetComponent<Image>();
            thumbImg.sprite = item.Sprite;
            thumbImg.preserveAspect = true;
            thumbImg.color = item.Sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.14f);
            thumbImg.raycastTarget = false;

            var tagGo = new GameObject("FolderTag", typeof(RectTransform), typeof(Image));
            tagGo.transform.SetParent(thumbFrame.transform, false);
            var tagRect = tagGo.GetComponent<RectTransform>();
            tagRect.anchorMin = new Vector2(1f, 1f);
            tagRect.anchorMax = new Vector2(1f, 1f);
            tagRect.pivot = new Vector2(1f, 1f);
            tagRect.anchoredPosition = new Vector2(-6f, -6f);
            tagRect.sizeDelta = new Vector2(64f, 20f);
            var tagImg = tagGo.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(tagImg, FolderTagBg, _theme.BadgeCornerMultiplier);
            else
                tagImg.color = FolderTagBg;
            tagImg.raycastTarget = false;

            var tagTxtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            tagTxtGo.transform.SetParent(tagGo.transform, false);
            StretchFill(tagTxtGo.GetComponent<RectTransform>());
            var tagTmp = tagTxtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tagTmp, 11.5f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
            tagTmp.text = string.IsNullOrEmpty(item.FolderName) ? "电脑" : item.FolderName;
            tagTmp.raycastTarget = false;

            var labelGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(cardGo.transform, false);
            var lRect = labelGo.GetComponent<RectTransform>();
            lRect.anchorMin = new Vector2(0f, 0f);
            lRect.anchorMax = new Vector2(1f, 0f);
            lRect.pivot = new Vector2(0.5f, 0f);
            lRect.anchoredPosition = new Vector2(0f, 8f);
            lRect.sizeDelta = new Vector2(-16f, 26f);
            var lTmp = labelGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(lTmp, 14.5f, TextLight, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            lTmp.text = item.FileName ?? string.Empty;
            lTmp.raycastTarget = false;

            _spawnedCards.Add(cardGo);
        }

        private Button CreateAutoPillButton(Transform parent, string name, string label, float width, Color bgColor, out Image bgImage, out TMP_Text labelTmp)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            le.preferredHeight = 32f;

            bgImage = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImage, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImage.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            ApplyPillState(btn, bgImage, bgColor == AccentBlue);

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var tRect = txtGo.GetComponent<RectTransform>();
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.offsetMin = new Vector2(8f, 0f);
            tRect.offsetMax = new Vector2(-8f, 0f);
            labelTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelTmp, 13.5f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
            labelTmp.text = label;
            labelTmp.raycastTarget = false;

            return btn;
        }

        private Button CreateFixedPillButton(Transform parent, string name, string label, Vector2 anchoredPos, Vector2 size, Color bgColor, out Image bgImage, out TMP_Text labelTmp)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = new Vector2(0f, 0.5f);
            r.anchorMax = new Vector2(0f, 0.5f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = anchoredPos;
            r.sizeDelta = size;

            bgImage = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImage, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImage.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            ApplyPillState(btn, bgImage, bgColor == AccentBlue);

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            labelTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelTmp, 13.5f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
            labelTmp.text = label;
            labelTmp.raycastTarget = false;

            return btn;
        }

        private Button CreateSideArrowButton(Transform parent, string name, string glyph, bool isLeft)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(isLeft ? 0f : 1f, 0.5f);
            rect.anchorMax = new Vector2(isLeft ? 0f : 1f, 0.5f);
            rect.pivot = new Vector2(isLeft ? 0f : 1f, 0.5f);
            rect.anchoredPosition = new Vector2(isLeft ? 18f : -18f, 0f);
            rect.sizeDelta = new Vector2(38f, 38f);

            var img = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(img, Color.white, _theme.ButtonCornerMultiplier);
            else
                img.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = new Color(0.145f, 0.180f, 0.235f, 0.85f),
                highlightedColor = AccentBlue,
                pressedColor = AccentBlueHover,
                selectedColor = AccentBlue,
                disabledColor = new Color(0.12f, 0.15f, 0.20f, 0.28f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            var txtGo = new GameObject("Glyph", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tmp, 20f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
            tmp.text = glyph;
            tmp.raycastTarget = false;

            return btn;
        }

        private static void ApplyPillState(Button btn, Image bg, bool active)
        {
            if (btn == null)
                return;

            btn.colors = new ColorBlock
            {
                normalColor = active ? AccentBlue : PillIdleBg,
                highlightedColor = active ? AccentBlueHover : PillHoverBg,
                pressedColor = AccentBlue,
                selectedColor = active ? AccentBlueHover : PillHoverBg,
                disabledColor = new Color(0.12f, 0.14f, 0.18f, 0.45f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            if (bg != null)
                bg.color = Color.white;
        }

        private static string BuildListSignature(IReadOnlyList<GalleryImageItem> items, string activeId)
        {
            var sb = new StringBuilder();
            sb.Append(activeId ?? string.Empty).Append('|');
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(items[i].FileId).Append(':')
                      .Append(items[i].FileName).Append(':')
                      .Append(items[i].FolderName).Append(';');
                }
            }
            return sb.ToString();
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
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.richText = false;
        }

        private static void StretchFill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
