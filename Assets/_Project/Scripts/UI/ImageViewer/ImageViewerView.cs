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
        public readonly Sprite Sprite;

        public GalleryImageItem(string fileId, string fileName, string folderName, Sprite sprite)
        {
            FileId = fileId;
            FileName = fileName;
            FolderName = folderName;
            Sprite = sprite;
        }
    }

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

        private sealed class HoverControls : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public GameObject Controls;

            public void OnPointerEnter(PointerEventData eventData) => Controls.SetActive(true);
            public void OnPointerExit(PointerEventData eventData) => Controls.SetActive(false);
            private void OnDisable()
            {
                if (Controls != null)
                    Controls.SetActive(false);
            }
        }

        private static Color ViewerBg => AeroTheme.MediaStage;
        private static Color LibraryBg => AeroTheme.WindowBody;
        private static Color CardBg => AeroTheme.WindowBody;
        private static Color CardHoverBg => AeroTheme.HoverBg;
        private static Color TextLight => AeroTheme.TextPrimary;
        private static Color SubtleDivider => AeroTheme.Divider;
        private static Color FolderTagBg => AeroTheme.WithAlpha(AeroTheme.TextPrimary, 0.72f);

        private const float HeaderHeight = 46f;
        private const float EdgeHoverWidth = 72f;

        [SerializeField] private TMP_Text _title;
        [SerializeField] private RectTransform _viewport;
        [SerializeField] private Image _previewImage;
        [SerializeField] private Sprite _previousArrow;
        [SerializeField] private Sprite _nextArrow;

        private readonly List<GameObject> _spawnedCards = new();

        private TMP_FontAsset _font;
        private bool _uiBuilt;
        private float _zoom = 1f;
        private bool _inViewerMode;
        private string _lastLibrarySignature;
        private string _viewerFileId;

        private GameObject _libraryToolbar;
        private Button _scopeAllBtn;
        private TMP_Text _scopeAllLabel;
        private Button _scopeFolderBtn;
        private TMP_Text _scopeFolderLabel;

        private TMP_Text _viewerCounterText;
        private TMP_Text _zoomLabel;
        private GameObject _libraryPane;
        private RectTransform _libraryGridContent;
        private TMP_Text _emptyHintText;

        private GameObject _viewerPane;
        private GameObject _previousEdge;
        private GameObject _nextEdge;

        public event Action PreviewCloseRequested;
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

        public void EnsureGalleryUi()
        {
            if (_uiBuilt || _viewport == null)
                return;
            _uiBuilt = true;

            if (_title != null)
                _font = _title.font;

            BuildLibraryToolbar();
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
                AeroTheme.StyleButton(_scopeAllBtn, !isFolderScope);
            }

            if (_scopeFolderBtn != null)
            {
                if (_scopeFolderLabel != null)
                {
                    _scopeFolderLabel.text = isFolderScope && !string.IsNullOrEmpty(selectedFolderName)
                        ? $"指定文件夹：{selectedFolderName} ({folderCount})"
                        : "指定文件夹...";
                }
                AeroTheme.StyleButton(_scopeFolderBtn, isFolderScope);
            }
        }

        public void ShowLibrary(IReadOnlyList<GalleryImageItem> items, string emptyMessage)
        {
            EnsureGalleryUi();
            SetViewerMode(false);

            if (_title != null)
                _title.text = "图库";

            int count = items != null ? items.Count : 0;
            if (_emptyHintText != null)
            {
                _emptyHintText.gameObject.SetActive(count == 0);
                _emptyHintText.text = string.IsNullOrEmpty(emptyMessage)
                    ? "当前范围暂无图片文件，可切换「全部」或点击「指定文件夹」浏览其他目录。"
                    : emptyMessage;
            }

            string sig = BuildListSignature(items);
            if (string.Equals(_lastLibrarySignature, sig, StringComparison.Ordinal))
                return;

            _lastLibrarySignature = sig;
            ClearLibraryCards();
            if (_libraryGridContent == null)
                return;

            for (int i = 0; i < count; i++)
                SpawnGalleryCard(items[i]);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_libraryGridContent);
        }

        public void ShowViewer(IReadOnlyList<GalleryImageItem> allScopeItems, int activeIndex)
        {
            EnsureGalleryUi();
            if (allScopeItems == null || activeIndex < 0 || activeIndex >= allScopeItems.Count)
                return;

            var item = allScopeItems[activeIndex];
            SetViewerMode(true);
            if (_title != null)
                _title.text = item.FileName;

            if (_previewImage != null)
            {
                _previewImage.sprite = item.Sprite;
                _previewImage.preserveAspect = true;
                _previewImage.color = item.Sprite != null ? Color.white : Color.clear;
            }

            bool canNavigate = allScopeItems.Count > 1;
            _previousEdge.SetActive(canNavigate);
            _nextEdge.SetActive(canNavigate);
            if (_viewerCounterText != null)
                _viewerCounterText.text = $"{activeIndex + 1} / {allScopeItems.Count}";

            if (!string.Equals(_viewerFileId, item.FileId, StringComparison.Ordinal))
            {
                _viewerFileId = item.FileId;
                ResetZoom();
            }
        }

        private void SetViewerMode(bool viewing)
        {
            if (_inViewerMode == viewing)
                return;
            _inViewerMode = viewing;

            _libraryToolbar.SetActive(!viewing);
            _libraryPane.SetActive(!viewing);
            _viewerPane.SetActive(viewing);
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
            _viewerFileId = null;
            if (_previewImage != null)
                _previewImage.sprite = null;
            ClearLibraryCards();
            SetViewerMode(false);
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

        private void Update()
        {
            if (!_inViewerMode || !_viewerPane.activeInHierarchy || !IsForegroundWindow)
                return;

            var kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.leftArrowKey.wasPressedThisFrame)
                PrevClicked?.Invoke();
            else if (kb.rightArrowKey.wasPressedThisFrame)
                NextClicked?.Invoke();
            else if (kb.escapeKey.wasPressedThisFrame)
                PreviewCloseRequested?.Invoke();
        }

        private void UpdateZoomLabel()
        {
            if (_zoomLabel != null)
                _zoomLabel.text = $"{Mathf.RoundToInt(_zoom * 100f)}%";
        }

        private void BuildLibraryToolbar()
        {
            _libraryToolbar = new GameObject("LibraryToolbar", typeof(RectTransform), typeof(Image));
            _libraryToolbar.transform.SetParent(_viewport, false);
            var barRect = (RectTransform)_libraryToolbar.transform;
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = Vector2.one;
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.offsetMin = new Vector2(0f, -HeaderHeight);
            barRect.offsetMax = Vector2.zero;
            _libraryToolbar.GetComponent<Image>().color = AeroTheme.PanelBg;
            CreateBottomDivider(_libraryToolbar.transform);

            var row = new GameObject("LibraryActions", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(_libraryToolbar.transform, false);
            StretchFill((RectTransform)row.transform);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            _scopeAllBtn = CreateToolbarButton(row.transform, "ScopeAllBtn", "全部 (0)", 92f, out _scopeAllLabel);
            _scopeAllBtn.onClick.AddListener(() => AllScopeClicked?.Invoke());

            _scopeFolderBtn = CreateToolbarButton(row.transform, "ScopeFolderBtn", "指定文件夹...", 168f, out _scopeFolderLabel);
            _scopeFolderBtn.onClick.AddListener(() => PickFolderClicked?.Invoke());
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
            _libraryPane.GetComponent<Image>().color = LibraryBg;

            var gridGo = new GameObject("GridContent", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            gridGo.transform.SetParent(_libraryPane.transform, false);
            _libraryGridContent = gridGo.GetComponent<RectTransform>();
            _libraryGridContent.anchorMin = new Vector2(0f, 1f);
            _libraryGridContent.anchorMax = new Vector2(1f, 1f);
            _libraryGridContent.pivot = new Vector2(0.5f, 1f);
            _libraryGridContent.anchoredPosition = Vector2.zero;
            _libraryGridContent.sizeDelta = Vector2.zero;

            var glg = gridGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(188f, 164f);
            glg.spacing = new Vector2(12f, 12f);
            glg.padding = new RectOffset(16, 16, 14, 18);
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
            ApplyFont(_emptyHintText, 14.5f, AeroTheme.TextMuted, TextAlignmentOptions.Center);
            _emptyHintText.textWrappingMode = TextWrappingModes.Normal;
            _emptyHintText.raycastTarget = false;
            emptyGo.SetActive(false);
        }

        private void BuildViewerPane()
        {
            _viewerPane = new GameObject("GalleryViewerPane", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            _viewerPane.transform.SetParent(_viewport, false);
            var pane = (RectTransform)_viewerPane.transform;
            StretchFill(pane);
            _viewerPane.GetComponent<Image>().color = ViewerBg;
            _viewerPane.AddComponent<ViewportZoomHandler>().Owner = this;

            if (_previewImage != null)
            {
                _previewImage.transform.SetParent(pane, false);
                var preview = _previewImage.rectTransform;
                StretchFill(preview);
                preview.offsetMin = new Vector2(16f, 12f);
                preview.offsetMax = -preview.offsetMin;
                _previewImage.preserveAspect = true;
                _previewImage.raycastTarget = false;
            }

            _previousEdge = CreateSideArrow(pane, "PreviousEdge", _previousArrow, true, () => PrevClicked?.Invoke());
            _nextEdge = CreateSideArrow(pane, "NextEdge", _nextArrow, false, () => NextClicked?.Invoke());
            BuildViewerControls(pane);
            _viewerPane.SetActive(false);
        }

        private static GameObject CreateSideArrow(
            RectTransform parent, string name, Sprite sprite, bool left, UnityEngine.Events.UnityAction clicked)
        {
            var edge = CreateHoverZone(parent, name);
            float x = left ? 0f : 1f;
            edge.anchorMin = new Vector2(x, 0f);
            edge.anchorMax = new Vector2(x, 1f);
            edge.pivot = new Vector2(x, 0.5f);
            edge.anchoredPosition = Vector2.zero;
            edge.sizeDelta = new Vector2(EdgeHoverWidth, 0f);

            var buttonObject = new GameObject("ArrowButton", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(edge, false);
            CenterRect((RectTransform)buttonObject.transform, new Vector2(56f, 92f));
            MakeTransparentHitArea(buttonObject.GetComponent<Image>());

            var icon = new GameObject("ArrowIcon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(buttonObject.transform, false);
            CenterRect((RectTransform)icon.transform, new Vector2(34f, 34f));
            var graphic = icon.GetComponent<Image>();
            graphic.sprite = sprite;
            graphic.preserveAspect = true;
            graphic.raycastTarget = false;

            var button = buttonObject.GetComponent<Button>();
            button.targetGraphic = graphic;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0.78f),
                highlightedColor = Color.white,
                pressedColor = new Color(1f, 1f, 1f, 0.65f),
                selectedColor = new Color(1f, 1f, 1f, 0.78f),
                disabledColor = Color.clear,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            button.onClick.AddListener(clicked);

            RegisterHoverControls(edge, buttonObject);
            return edge.gameObject;
        }

        private void BuildViewerControls(RectTransform parent)
        {
            var hoverZone = CreateHoverZone(parent, "BottomControlsHover");
            hoverZone.anchorMin = new Vector2(0.5f, 0f);
            hoverZone.anchorMax = hoverZone.anchorMin;
            hoverZone.pivot = new Vector2(0.5f, 0f);
            hoverZone.anchoredPosition = Vector2.zero;
            hoverZone.sizeDelta = new Vector2(236f, 52f);

            var bar = new GameObject("ViewerControls", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            bar.transform.SetParent(hoverZone, false);
            var barRect = (RectTransform)bar.transform;
            StretchFill(barRect);
            barRect.offsetMax = new Vector2(0f, -6f);
            var surface = bar.GetComponent<Image>();
            surface.color = new Color(0.08f, 0.08f, 0.08f, 0.94f);
            surface.raycastTarget = false;
            var layout = bar.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var counter = new GameObject("Counter", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            counter.transform.SetParent(bar.transform, false);
            counter.GetComponent<LayoutElement>().preferredWidth = 50f;
            _viewerCounterText = counter.GetComponent<TextMeshProUGUI>();
            ApplyFont(_viewerCounterText, 13f, Color.white, TextAlignmentOptions.Center);
            _viewerCounterText.raycastTarget = false;

            var zoomOut = CreateToolbarButton(bar.transform, "ZoomOutBtn", "缩小", 46f, out _, dark: true);
            zoomOut.onClick.AddListener(() => AdjustZoom(-0.25f));

            var zoomReset = CreateToolbarButton(bar.transform, "ZoomBtn", "100%", 54f, out _zoomLabel, dark: true);
            zoomReset.onClick.AddListener(ResetZoom);

            var zoomIn = CreateToolbarButton(bar.transform, "ZoomInBtn", "放大", 46f, out _, dark: true);
            zoomIn.onClick.AddListener(() => AdjustZoom(0.25f));

            RegisterHoverControls(hoverZone, bar);
        }

        private static RectTransform CreateHoverZone(Transform parent, string name)
        {
            var zone = new GameObject(name, typeof(RectTransform), typeof(Image));
            zone.transform.SetParent(parent, false);
            MakeTransparentHitArea(zone.GetComponent<Image>());
            return (RectTransform)zone.transform;
        }

        private static void MakeTransparentHitArea(Image image)
        {
            image.color = Color.clear;
            image.canvasRenderer.cullTransparentMesh = false;
        }

        private static void RegisterHoverControls(RectTransform zone, GameObject controls)
        {
            zone.gameObject.AddComponent<HoverControls>().Controls = controls;
            controls.SetActive(false);
        }

        private static void CreateBottomDivider(Transform parent)
        {
            var line = new GameObject("BottomLine", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(parent, false);
            var rect = (RectTransform)line.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.right;
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(0f, 1f);
            var image = line.GetComponent<Image>();
            image.color = SubtleDivider;
            image.raycastTarget = false;
        }

        private void SpawnGalleryCard(GalleryImageItem item)
        {
            var cardGo = new GameObject($"PhotoCard_{item.FileId}", typeof(RectTransform), typeof(Image), typeof(Button));
            cardGo.transform.SetParent(_libraryGridContent, false);

            var bgImg = cardGo.GetComponent<Image>();

            var btn = cardGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.colors = new ColorBlock
            {
                normalColor = CardBg,
                highlightedColor = CardHoverBg,
                pressedColor = AeroTheme.SelectionBg,
                selectedColor = CardBg,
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
            tfRect.offsetMin = new Vector2(7f, 34f);
            tfRect.offsetMax = new Vector2(-7f, -7f);
            var tfImg = thumbFrame.GetComponent<Image>();
            tfImg.color = AeroTheme.MediaThumbBg;
            tfImg.raycastTarget = false;

            var thumbGo = new GameObject("Thumb", typeof(RectTransform), typeof(Image));
            thumbGo.transform.SetParent(thumbFrame.transform, false);
            StretchFill(thumbGo.GetComponent<RectTransform>());
            var thumbImg = thumbGo.GetComponent<Image>();
            thumbImg.sprite = item.Sprite;
            thumbImg.preserveAspect = true;
            thumbImg.color = item.Sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            thumbImg.raycastTarget = false;

            var tagGo = new GameObject("FolderTag", typeof(RectTransform), typeof(Image));
            tagGo.transform.SetParent(thumbFrame.transform, false);
            var tagRect = tagGo.GetComponent<RectTransform>();
            tagRect.anchorMin = new Vector2(1f, 1f);
            tagRect.anchorMax = new Vector2(1f, 1f);
            tagRect.pivot = new Vector2(1f, 1f);
            tagRect.anchoredPosition = new Vector2(-5f, -5f);
            tagRect.sizeDelta = new Vector2(60f, 18f);
            var tagImg = tagGo.GetComponent<Image>();
            tagImg.color = FolderTagBg;
            tagImg.raycastTarget = false;

            var tagTxtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            tagTxtGo.transform.SetParent(tagGo.transform, false);
            StretchFill(tagTxtGo.GetComponent<RectTransform>());
            var tagTmp = tagTxtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tagTmp, 10.5f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            tagTmp.text = string.IsNullOrEmpty(item.FolderName) ? "电脑" : item.FolderName;
            tagTmp.raycastTarget = false;

            var labelGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(cardGo.transform, false);
            var lRect = labelGo.GetComponent<RectTransform>();
            lRect.anchorMin = new Vector2(0f, 0f);
            lRect.anchorMax = new Vector2(1f, 0f);
            lRect.pivot = new Vector2(0.5f, 0f);
            lRect.anchoredPosition = new Vector2(0f, 6f);
            lRect.sizeDelta = new Vector2(-14f, 24f);
            var lTmp = labelGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(lTmp, 13f, TextLight, TextAlignmentOptions.Center);
            lTmp.text = item.FileName ?? string.Empty;
            lTmp.overflowMode = TextOverflowModes.Ellipsis;
            lTmp.raycastTarget = false;

            _spawnedCards.Add(cardGo);
        }

        private Button CreateToolbarButton(
            Transform parent, string name, string label, float width, out TMP_Text labelText, bool dark = false)
        {
            var buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.transform.SetParent(parent, false);
            var layout = buttonObject.GetComponent<LayoutElement>();
            layout.preferredWidth = layout.minWidth = width;
            layout.preferredHeight = 28f;
            var button = buttonObject.GetComponent<Button>();
            button.targetGraphic = buttonObject.GetComponent<Image>();

            var textObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(buttonObject.transform, false);
            var rect = (RectTransform)textObject.transform;
            StretchFill(rect);
            rect.offsetMin = new Vector2(6f, 0f);
            rect.offsetMax = new Vector2(-6f, 0f);
            labelText = textObject.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelText, 13f, dark ? Color.white : TextLight, TextAlignmentOptions.Center);
            labelText.text = label;
            labelText.raycastTarget = false;

            if (dark)
            {
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.colors = new ColorBlock
                {
                    normalColor = new Color(1f, 1f, 1f, 0.06f),
                    highlightedColor = new Color(1f, 1f, 1f, 0.18f),
                    pressedColor = new Color(1f, 1f, 1f, 0.1f),
                    selectedColor = new Color(1f, 1f, 1f, 0.06f),
                    disabledColor = Color.clear,
                    colorMultiplier = 1f,
                    fadeDuration = 0.08f
                };
            }
            else
            {
                AeroTheme.StyleButton(button);
            }
            return button;
        }

        private static string BuildListSignature(IReadOnlyList<GalleryImageItem> items)
        {
            var sb = new StringBuilder();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(items[i].FileId).Append(':')
                      .Append(items[i].FileName).Append(':')
                      .Append(items[i].FolderName).Append(':')
                      .Append(items[i].Sprite != null ? items[i].Sprite.GetInstanceID() : 0).Append(';');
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

        private static void CenterRect(RectTransform rect, Vector2 size)
        {
            var center = new Vector2(0.5f, 0.5f);
            rect.anchorMin = center;
            rect.anchorMax = center;
            rect.pivot = center;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }
    }
}
