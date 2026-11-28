using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class DesktopView : UIView
    {
        [SerializeField] private Button _background;
        [SerializeField] private Button _computer;
        [SerializeField] private Button _browser;
        [SerializeField] private Button _pet;
        [SerializeField] private Button _stage;
        [SerializeField] private Button _game;
        [SerializeField] private Button _chat;
        [SerializeField] private Button _gallery;
        [SerializeField] private Button _video;
        [SerializeField] private GameObject _chatUnreadBadge;
        [SerializeField] private TMP_Text _chatUnreadText;
        [SerializeField] private Button _start;
        [SerializeField] private Button _save;
        [SerializeField] private TMP_Text _saveLabel;
        [SerializeField] private Button _shutdown;
        [SerializeField] private Button _computerTask;
        [SerializeField] private Button _browserTask;
        [SerializeField] private Button _stageTask;
        [SerializeField] private Button _chatTask;
        [SerializeField] private Button _galleryTask;
        [SerializeField] private Button _videoTask;
        [SerializeField] private GameObject _startMenu;
        [SerializeField] private GameObject _petNotice;
        [SerializeField] private TMP_Text _petNoticeMessage;
        [SerializeField] private TMP_Text _clock;

        [Header("Desktop Dynamic Icons")]
        [SerializeField] private Sprite _folderIconSprite;
        [SerializeField] private Sprite _fileIconSprite;

        [Header("OS-Style Manual Save Slot Picker")]
        [SerializeField] private Button _saveSlotBackdrop;
        [SerializeField] private GameObject _saveSlotPanel;
        [SerializeField] private Button _saveSlotClose;
        [SerializeField] private TMP_Text _saveSlotModeHint;
        [SerializeField] private RectTransform _saveSlotListContent;
        [SerializeField] private GameObject _saveSlotItemTemplate;

        private const float GridOriginX = 27f;
        private const float GridOriginY = -28f;
        private const float IconWidth = 128f;
        private const float IconHeight = 114f;
        private const float GridStrideX = 138f;
        private const float GridStrideY = 118f;
        private const float TaskbarReserveHeight = 76f;

        private readonly List<GameObject> _spawnedSaveRows = new();
        private readonly List<GameObject> _spawnedDesktopItems = new();
        private readonly Dictionary<string, Image> _desktopItemBgs = new(StringComparer.Ordinal);

        private RectTransform _desktopItemsLayer;
        private DesktopThemeConfig _theme;
        private bool _desktopFolderUiInitialized;
        private string _selectedDesktopItemKey;
        private float _nextClockUpdate;
        private float _petNoticeUntil;

        private static readonly Color OsRowWhite = new(1f, 1f, 1f, 1f);
        private static readonly Color OsRowEmpty = new(0.965f, 0.978f, 0.990f, 1f);
        private static readonly Color DesktopIconNormal = new(1f, 1f, 1f, 0f);
        private static readonly Color DesktopIconSelected = new(0.78f, 0.89f, 0.98f, 0.42f);
        private static readonly Color DesktopIconDropHover = new(0.68f, 0.85f, 0.98f, 0.65f);
        private static readonly Color CorruptedIconTint = new(0.96f, 0.62f, 0.62f, 1f);
        private static readonly Color ArchiveIconTint = new(1.0f, 0.92f, 0.70f, 1f);

        public Button Background => _background;
        public Button Computer => _computer;
        public Button Browser => _browser;
        public Button Pet => _pet;
        public Button Stage => _stage;
        public Button Game => _game;
        public Button Chat => _chat;
        public Button Gallery => _gallery;
        public Button Video => _video;
        public Button Start => _start;
        public Button Save => _save;
        public Button Shutdown => _shutdown;
        public Button ComputerTask => _computerTask;
        public Button BrowserTask => _browserTask;
        public Button StageTask => _stageTask;
        public Button ChatTask => _chatTask;
        public Button GalleryTask => _galleryTask;
        public Button VideoTask => _videoTask;
        public Button SaveSlotBackdrop => _saveSlotBackdrop;
        public Button SaveSlotClose => _saveSlotClose;
        public bool IsSaveSlotPanelOpen => _saveSlotPanel != null && _saveSlotPanel.activeSelf;
        public Sprite FolderIconSprite => _folderIconSprite;
        public Sprite FileIconSprite => _fileIconSprite;

        public TMP_FontAsset PrimaryFont
        {
            get
            {
                var label = _computer != null ? _computer.transform.Find("Label")?.GetComponent<TMP_Text>() : null;
                return label != null ? label.font : (_clock != null ? _clock.font : null);
            }
        }

        public event Action DesktopBackgroundLeftClicked;
        public event Action<Vector2> DesktopBackgroundRightClicked;
        public event Action<Button, Vector2> BuiltInIconRightClicked;

        public void SetTheme(DesktopThemeConfig theme)
        {
            _theme = theme;
            if (_theme == null)
                return;

            var wallpaperTransform = transform.Find("Wallpaper");
            if (wallpaperTransform != null)
            {
                var rawImg = wallpaperTransform.GetComponent<RawImage>();
                var fitter = wallpaperTransform.GetComponent<AspectRatioFitter>();
                _theme.ApplyDesktopBackground(rawImg, fitter);
            }

            if (_startMenu != null)
                _theme.AttachSoftShadow(_startMenu.transform, spread: 16f, offset: new Vector2(0f, -3f), rounded: true, alphaScale: 0.9f);
            if (_saveSlotPanel != null)
                _theme.AttachSoftShadow(_saveSlotPanel.transform, spread: 18f, offset: new Vector2(0f, -5f), rounded: true, alphaScale: 0.95f);
        }

        public void EnsureDesktopFolderUi()
        {
            if (_desktopFolderUiInitialized)
                return;
            _desktopFolderUiInitialized = true;

            if (_background != null)
            {
                var bgHandler = _background.gameObject.GetComponent<EmptyAreaRightClickHandler>()
                    ?? _background.gameObject.AddComponent<EmptyAreaRightClickHandler>();
                bgHandler.LeftClicked += () =>
                {
                    ClearDesktopItemSelection();
                    DesktopBackgroundLeftClicked?.Invoke();
                };
                bgHandler.RightClicked += pos =>
                {
                    ClearDesktopItemSelection();
                    DesktopBackgroundRightClicked?.Invoke(pos);
                };

                var bgDrop = _background.gameObject.GetComponent<FolderDropTarget>()
                    ?? _background.gameObject.AddComponent<FolderDropTarget>();
                bgDrop.Configure(FolderDropKind.DesktopBackground, ComputerFileSystemStore.DesktopId);
            }

            BindBuiltInRightClick(_computer);
            BindBuiltInRightClick(_pet);
            BindBuiltInRightClick(_browser);
            BindBuiltInRightClick(_stage);
            BindBuiltInRightClick(_game);
            BindBuiltInRightClick(_chat);
            BindBuiltInRightClick(_gallery);
            BindBuiltInRightClick(_video);

            var layerGo = new GameObject("DesktopItemsLayer", typeof(RectTransform));
            layerGo.transform.SetParent(transform, false);
            _desktopItemsLayer = layerGo.GetComponent<RectTransform>();
            _desktopItemsLayer.anchorMin = Vector2.zero;
            _desktopItemsLayer.anchorMax = Vector2.one;
            _desktopItemsLayer.offsetMin = Vector2.zero;
            _desktopItemsLayer.offsetMax = Vector2.zero;

            int insertIndex = transform.childCount - 1;
            var chrome = transform.Find("DesktopChrome");
            if (chrome != null)
                insertIndex = Mathf.Min(insertIndex, chrome.GetSiblingIndex());
            if (_saveSlotBackdrop != null)
                insertIndex = Mathf.Min(insertIndex, _saveSlotBackdrop.transform.GetSiblingIndex());
            if (_saveSlotPanel != null)
                insertIndex = Mathf.Min(insertIndex, _saveSlotPanel.transform.GetSiblingIndex());
            _desktopItemsLayer.SetSiblingIndex(Mathf.Max(0, insertIndex));
        }

        private void BindBuiltInRightClick(Button builtInBtn)
        {
            if (builtInBtn == null)
                return;

            var handler = builtInBtn.gameObject.GetComponent<EmptyAreaRightClickHandler>()
                ?? builtInBtn.gameObject.AddComponent<EmptyAreaRightClickHandler>();
            Button captured = builtInBtn;
            handler.RightClicked += pos => BuiltInIconRightClicked?.Invoke(captured, pos);
        }

        public (int col, int row, int maxCols, int maxRows) ScreenPointToDesktopGridCell(Vector2 screenPoint)
        {
            var canvas = GetComponentInParent<Canvas>()?.rootCanvas;
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

            Rect rect = RectTransform.rect;
            int maxCols = Mathf.Max(2, Mathf.FloorToInt((rect.width - GridOriginX * 2f) / GridStrideX));
            int maxRows = Mathf.Max(
                ComputerFileSystemStore.BuiltInDesktopIconCount + 1,
                Mathf.FloorToInt((rect.height - Mathf.Abs(GridOriginY) - TaskbarReserveHeight) / GridStrideY));

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(RectTransform, screenPoint, cam, out var localPoint))
                return (1, 0, maxCols, maxRows);

            float fromLeft = localPoint.x - rect.xMin;
            float fromTop = rect.yMax - localPoint.y;

            int col = Mathf.Clamp(Mathf.FloorToInt((fromLeft - GridOriginX) / GridStrideX), 0, maxCols - 1);
            int row = Mathf.Clamp(Mathf.FloorToInt((fromTop - Mathf.Abs(GridOriginY)) / GridStrideY), 0, maxRows - 1);
            return (col, row, maxCols, maxRows);
        }

        public void PopulateDesktopItems(
            IReadOnlyList<ComputerFolderEntry> folders,
            IReadOnlyList<ComputerFileEntry> files,
            Sprite fallbackFolderSprite,
            Sprite fallbackFileSprite,
            Action<string> onFolderDoubleClicked,
            Action<ComputerFolderEntry, Vector2> onFolderRightClicked,
            Action<ComputerFolderEntry, Sprite, PointerEventData> onFolderDragBegin,
            Action<string> onFileDoubleClicked,
            Action<ComputerFileEntry, Vector2> onFileRightClicked,
            Action<ComputerFileEntry, Sprite, PointerEventData> onFileDragBegin,
            Action<PointerEventData> onItemDrag,
            Action<PointerEventData> onItemDragEnd,
            Func<ComputerFileEntry, DesktopFileVisualStyle> resolveFileVisualStyle = null)
        {
            EnsureDesktopFolderUi();
            ClearDesktopItems();

            if (_desktopItemsLayer == null)
                return;

            Sprite folderSprite = _folderIconSprite != null ? _folderIconSprite : fallbackFolderSprite;
            Sprite fileSprite = _fileIconSprite != null ? _fileIconSprite : fallbackFileSprite;
            var templateLabel = _computer != null ? _computer.transform.Find("Label")?.GetComponent<TMP_Text>() : null;

            if (folders != null)
            {
                for (int i = 0; i < folders.Count; i++)
                {
                    var folder = folders[i];
                    int col = folder.DesktopColumn >= 0 ? folder.DesktopColumn : 1;
                    int row = folder.DesktopRow >= 0 ? folder.DesktopRow : i;
                    string key = "folder:" + folder.Id;

                    var itemGo = CreateDesktopItemVisual(
                        $"DesktopFolder_{folder.Id}",
                        folder.Name,
                        col,
                        row,
                        folderSprite,
                        Color.white,
                        null,
                        Color.clear,
                        templateLabel,
                        out var bgImg,
                        out var pointer);

                    _desktopItemBgs[key] = bgImg;
                    var captured = folder;
                    pointer.CanDrag = true;
                    pointer.LeftClicked += () => SetSelectedDesktopItem(key);
                    pointer.DoubleClicked += () => onFolderDoubleClicked?.Invoke(captured.Id);
                    pointer.RightClicked += pos =>
                    {
                        SetSelectedDesktopItem(key);
                        onFolderRightClicked?.Invoke(captured, pos);
                    };
                    pointer.DragStarted += evt =>
                    {
                        SetSelectedDesktopItem(key);
                        onFolderDragBegin?.Invoke(captured, folderSprite, evt);
                    };
                    pointer.Dragged += evt => onItemDrag?.Invoke(evt);
                    pointer.DragEnded += evt => onItemDragEnd?.Invoke(evt);

                    var dropTarget = itemGo.AddComponent<FolderDropTarget>();
                    dropTarget.Configure(FolderDropKind.Folder, folder.Id, bgImg, DesktopIconNormal, DesktopIconDropHover);

                    _spawnedDesktopItems.Add(itemGo);
                }
            }

            if (files != null)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    var file = files[i];
                    int col = file.DesktopColumn >= 0 ? file.DesktopColumn : 1;
                    int row = file.DesktopRow >= 0 ? file.DesktopRow : i;
                    string key = "file:" + file.Id;
                    Color iconTint = file.Kind == ComputerFileKind.Corrupted
                        ? CorruptedIconTint
                        : (file.Kind == ComputerFileKind.Archive ? ArchiveIconTint : Color.white);
                    string badgeText = ComputerFileExtensions.GetBadgeText(file.Extension);
                    Color badgeColor = ComputerView.GetExtensionBadgeColor(file.Kind);
                    Sprite resolvedSprite = fileSprite;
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

                    var itemGo = CreateDesktopItemVisual(
                        $"DesktopFile_{file.Id}",
                        file.Name,
                        col,
                        row,
                        resolvedSprite,
                        iconTint,
                        badgeText,
                        badgeColor,
                        templateLabel,
                        out var bgImg,
                        out var pointer,
                        enableGlow,
                        glowColor);

                    _desktopItemBgs[key] = bgImg;
                    var captured = file;
                    pointer.CanDrag = true;
                    pointer.LeftClicked += () => SetSelectedDesktopItem(key);
                    pointer.DoubleClicked += () => onFileDoubleClicked?.Invoke(captured.Id);
                    pointer.RightClicked += pos =>
                    {
                        SetSelectedDesktopItem(key);
                        onFileRightClicked?.Invoke(captured, pos);
                    };
                    pointer.DragStarted += evt =>
                    {
                        SetSelectedDesktopItem(key);
                        onFileDragBegin?.Invoke(captured, fileSprite, evt);
                    };
                    pointer.Dragged += evt => onItemDrag?.Invoke(evt);
                    pointer.DragEnded += evt => onItemDragEnd?.Invoke(evt);

                    _spawnedDesktopItems.Add(itemGo);
                }
            }
        }

        private GameObject CreateDesktopItemVisual(
            string goName,
            string labelText,
            int col,
            int row,
            Sprite iconSprite,
            Color iconTint,
            string badgeText,
            Color badgeColor,
            TMP_Text templateLabel,
            out Image bgImg,
            out FolderIconPointerHandler pointer,
            bool enableGlowOutline = false,
            Color glowOutlineColor = default)
        {
            var itemGo = new GameObject(goName, typeof(RectTransform), typeof(Image), typeof(FolderIconPointerHandler));
            itemGo.transform.SetParent(_desktopItemsLayer, false);

            var itemRect = itemGo.GetComponent<RectTransform>();
            itemRect.anchorMin = new Vector2(0f, 1f);
            itemRect.anchorMax = new Vector2(0f, 1f);
            itemRect.pivot = new Vector2(0f, 1f);
            itemRect.sizeDelta = new Vector2(IconWidth, IconHeight);
            itemRect.anchoredPosition = new Vector2(GridOriginX + col * GridStrideX, GridOriginY - row * GridStrideY);

            bgImg = itemGo.GetComponent<Image>();
            bgImg.color = DesktopIconNormal;
            bgImg.raycastTarget = true;

            pointer = itemGo.GetComponent<FolderIconPointerHandler>();

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(itemGo.transform, false);
            var iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 1f);
            iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.anchoredPosition = new Vector2(0f, -6f);
            iconRect.sizeDelta = new Vector2(61f, 61f);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            iconImg.color = iconSprite != null ? iconTint : new Color(0.95f, 0.80f, 0.35f, 1f);

            if (enableGlowOutline)
            {
                var haloGo = new GameObject("GlowHalo", typeof(RectTransform), typeof(Image));
                haloGo.transform.SetParent(itemGo.transform, false);
                haloGo.transform.SetSiblingIndex(0);
                var hRect = haloGo.GetComponent<RectTransform>();
                hRect.anchorMin = new Vector2(0.5f, 1f);
                hRect.anchorMax = new Vector2(0.5f, 1f);
                hRect.pivot = new Vector2(0.5f, 1f);
                hRect.anchoredPosition = new Vector2(0f, -2f);
                hRect.sizeDelta = new Vector2(69f, 69f);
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
                bRect.anchoredPosition = new Vector2(8f, 1f);
                bRect.sizeDelta = new Vector2(44f, 18f);
                var bImg = badgeGo.GetComponent<Image>();
                bImg.color = badgeColor;
                bImg.raycastTarget = false;

                var bTxtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                bTxtGo.transform.SetParent(badgeGo.transform, false);
                var btRect = bTxtGo.GetComponent<RectTransform>();
                btRect.anchorMin = Vector2.zero;
                btRect.anchorMax = Vector2.one;
                btRect.offsetMin = Vector2.zero;
                btRect.offsetMax = Vector2.zero;
                var bTmp = bTxtGo.GetComponent<TextMeshProUGUI>();
                if (PrimaryFont != null) bTmp.font = PrimaryFont;
                bTmp.fontSize = 11f;
                bTmp.fontStyle = FontStyles.Bold;
                bTmp.color = Color.white;
                bTmp.alignment = TextAlignmentOptions.Center;
                bTmp.text = badgeText;
                bTmp.raycastTarget = false;
            }

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(itemGo.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0.5f, 1f);
            labelRect.anchorMax = new Vector2(0.5f, 1f);
            labelRect.pivot = new Vector2(0.5f, 1f);
            labelRect.anchoredPosition = new Vector2(0f, -70f);
            labelRect.sizeDelta = new Vector2(IconWidth - 4f, 43f);

            var label = labelGo.GetComponent<TextMeshProUGUI>();
            if (templateLabel != null)
            {
                label.font = templateLabel.font;
                label.fontSharedMaterial = templateLabel.fontSharedMaterial;
                label.color = templateLabel.color;
                label.fontSize = Mathf.Min(templateLabel.fontSize, 20f);
                label.fontStyle = templateLabel.fontStyle;
            }
            else
            {
                if (PrimaryFont != null) label.font = PrimaryFont;
                label.color = Color.white;
                label.fontSize = 20f;
            }
            label.alignment = TextAlignmentOptions.Top;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.maxVisibleLines = 2;
            label.richText = false;
            label.raycastTarget = false;
            label.text = labelText;

            return itemGo;
        }

        public void ClearDesktopItems()
        {
            _selectedDesktopItemKey = null;
            _desktopItemBgs.Clear();
            for (int i = 0; i < _spawnedDesktopItems.Count; i++)
            {
                if (_spawnedDesktopItems[i] != null)
                    Destroy(_spawnedDesktopItems[i]);
            }
            _spawnedDesktopItems.Clear();
        }

        public void ClearDesktopItemSelection() => SetSelectedDesktopItem(null);

        private void SetSelectedDesktopItem(string key)
        {
            if (_selectedDesktopItemKey != null && _desktopItemBgs.TryGetValue(_selectedDesktopItemKey, out var prev) && prev != null)
                prev.color = DesktopIconNormal;

            _selectedDesktopItemKey = key;

            if (_selectedDesktopItemKey != null && _desktopItemBgs.TryGetValue(_selectedDesktopItemKey, out var next) && next != null)
                next.color = DesktopIconSelected;
        }

        public void ResetDesktop()
        {
            CloseMenu();
            HideSaveSlotPanel();
            if (_petNotice != null)
                _petNotice.SetActive(false);
            SetComputerOpen(false);
            SetBrowserOpen(false);
            SetStageOpen(false);
            SetChatOpen(false);
            SetGalleryOpen(false);
            SetVideoOpen(false);
            UpdateClock();
        }

        public void ToggleMenu()
        {
            if (_startMenu != null)
                _startMenu.SetActive(!_startMenu.activeSelf);
        }

        public void CloseMenu()
        {
            if (_startMenu != null)
                _startMenu.SetActive(false);
        }

        public void SetComputerOpen(bool open)
        {
            if (_computerTask != null)
                _computerTask.gameObject.SetActive(open);
        }

        public void SetBrowserOpen(bool open)
        {
            if (_browserTask != null)
                _browserTask.gameObject.SetActive(open);
        }
        public void SetStageOpen(bool open)
        {
            if (_stageTask != null)
                _stageTask.gameObject.SetActive(open);
        }

        public void SetChatOpen(bool open)
        {
            if (_chatTask != null)
                _chatTask.gameObject.SetActive(open);
        }

        public void SetGalleryOpen(bool open)
        {
            if (_galleryTask != null)
                _galleryTask.gameObject.SetActive(open);
        }

        public void SetVideoOpen(bool open)
        {
            if (_videoTask != null)
                _videoTask.gameObject.SetActive(open);
        }

        public void SetChatUnreadCount(int count)
        {
            if (_chatUnreadBadge != null)
                _chatUnreadBadge.SetActive(count > 0);
            if (_chatUnreadText != null)
                _chatUnreadText.text = count > 99 ? "99+" : count.ToString();
        }

        public void UpdateSaveButtonState(bool isAutoSave, bool hasUnsavedChanges)
        {
            if (_saveLabel == null)
                return;

            if (isAutoSave)
                _saveLabel.text = "存档";
            else
                _saveLabel.text = hasUnsavedChanges ? "存档 (未保存*)" : "存档";
        }

        public void ShowSaveSlotPanel(bool isAutoSave)
        {
            CloseMenu();
            if (_saveSlotBackdrop != null)
                _saveSlotBackdrop.gameObject.SetActive(true);
            if (_saveSlotModeHint != null)
            {
                _saveSlotModeHint.text = isAutoSave
                    ? "当前为自动存档模式，你也可以手动将进度额外备份到下方任意槽位。"
                    : "请选择要保存到的存档槽位（保存后即可在主菜单「读取」中加载）。";
            }
            if (_saveSlotPanel != null)
                _saveSlotPanel.SetActive(true);
        }

        public void HideSaveSlotPanel()
        {
            if (_saveSlotPanel != null)
                _saveSlotPanel.SetActive(false);
            if (_saveSlotBackdrop != null)
                _saveSlotBackdrop.gameObject.SetActive(false);
        }

        public void PopulateManualSaveSlots(IReadOnlyList<ManualSlotInfo> slots, Action<int> onSaveToSlotClicked)
        {
            ClearSaveSlotRows();
            if (_saveSlotItemTemplate == null || _saveSlotListContent == null || slots == null)
                return;

            _saveSlotItemTemplate.SetActive(false);

            for (int i = 0; i < slots.Count; i++)
            {
                var info = slots[i];
                int slotIdx = info.Index;

                var item = Instantiate(_saveSlotItemTemplate, _saveSlotListContent);
                item.name = "ManualSaveSlot_" + slotIdx;
                item.SetActive(true);

                var bg = item.GetComponent<Image>();
                if (bg != null)
                    bg.color = info.IsOccupied ? OsRowWhite : OsRowEmpty;

                var titleText = item.transform.Find("Title")?.GetComponent<TMP_Text>();
                var timeText = item.transform.Find("Time")?.GetComponent<TMP_Text>();
                var saveBtn = item.transform.Find("SaveButton")?.GetComponent<Button>();
                var saveBtnLabel = saveBtn != null ? saveBtn.GetComponentInChildren<TMP_Text>(true) : null;

                if (titleText != null)
                    titleText.text = info.Title;
                if (timeText != null)
                {
                    timeText.text = info.IsOccupied
                        ? $"上次保存：{info.SavedSlot.SavedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
                        : "空槽位";
                }
                if (saveBtnLabel != null)
                    saveBtnLabel.text = info.IsOccupied ? "覆盖保存" : "存入此槽";
                if (saveBtn != null)
                    saveBtn.onClick.AddListener(() => onSaveToSlotClicked?.Invoke(slotIdx));

                _spawnedSaveRows.Add(item);
            }
        }

        public void ClearSaveSlotRows()
        {
            for (int i = 0; i < _spawnedSaveRows.Count; i++)
            {
                if (_spawnedSaveRows[i] != null)
                    Destroy(_spawnedSaveRows[i]);
            }
            _spawnedSaveRows.Clear();
        }

        public void ShowToast(string message)
        {
            CloseMenu();
            if (_petNotice == null)
                return;
            if (_petNoticeMessage != null)
                _petNoticeMessage.text = message;
            _petNoticeUntil = Time.unscaledTime + 2.4f;
            _petNotice.SetActive(true);
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextClockUpdate)
                UpdateClock();

            if (_petNotice != null && _petNotice.activeSelf && Time.unscaledTime >= _petNoticeUntil)
                _petNotice.SetActive(false);
        }

        private void UpdateClock()
        {
            _clock.text = DateTime.Now.ToString("HH:mm");
            _nextClockUpdate = Time.unscaledTime + 0.5f;
        }
    }
}
