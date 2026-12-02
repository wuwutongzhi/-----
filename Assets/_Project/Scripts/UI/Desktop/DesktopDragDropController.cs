using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    public enum DraggedItemKind
    {
        Folder,
        File
    }

    /// <summary>
    /// Handles cross-window drag-and-drop ghosts, drop-target hit testing (Desktop, My Computer, folders, breadcrumbs),
    /// and desktop pet feeding hover/drop interactions.
    /// </summary>
    internal sealed class DesktopDragDropController : IDisposable
    {
        private static readonly Color TextPrimary = AeroTheme.TextPrimary;

        private readonly ComputerFileSystemStore _fileSystem;
        private readonly DesktopPackService _packService;
        private readonly DesktopThemeConfig _theme;
        private readonly Func<TMP_FontAsset> _fontProvider;
        private readonly Func<Sprite> _folderSpriteProvider;
        private readonly Func<Sprite> _fileSpriteProvider;
        private readonly Func<bool> _ensureOverlayBuilt;
        private readonly Func<RectTransform> _overlayRootProvider;
        private readonly Func<Vector2, Vector2> _screenToLocal;
        private readonly Action _hideContextMenu;
        private readonly List<RaycastResult> _raycastBuffer = new();

        private Func<Vector2, (int col, int row, int maxCols, int maxRows)> _desktopGridMapper;
        private Func<Vector2, bool> _petHitTester;
        private Func<bool> _isPetSummonedProvider;
        private Action<string> _onArchiveFedToPet;
        private Action<string, DraggedItemKind> _onNonArchiveRejectedByPet;

        private GameObject _dragGhost;
        private RectTransform _dragGhostRect;
        private Image _dragGhostBg;
        private Image _dragGhostIcon;
        private TMP_Text _dragGhostLabel;
        private GameObject _dragGhostHintPill;
        private Image _dragGhostHintBg;
        private TMP_Text _dragGhostHintText;
        private string _draggingItemId;
        private DraggedItemKind _draggingKind;
        private ComputerFileKind _draggingFileKind;
        private FolderDropTarget _hoveredDropTarget;

        public bool IsPetSummoned => _isPetSummonedProvider != null && _isPetSummonedProvider();

        public DesktopDragDropController(
            ComputerFileSystemStore fileSystem,
            DesktopPackService packService,
            DesktopThemeConfig theme,
            Func<TMP_FontAsset> fontProvider,
            Func<Sprite> folderSpriteProvider,
            Func<Sprite> fileSpriteProvider,
            Func<bool> ensureOverlayBuilt,
            Func<RectTransform> overlayRootProvider,
            Func<Vector2, Vector2> screenToLocal,
            Action hideContextMenu)
        {
            _fileSystem = fileSystem;
            _packService = packService;
            _theme = theme;
            _fontProvider = fontProvider;
            _folderSpriteProvider = folderSpriteProvider;
            _fileSpriteProvider = fileSpriteProvider;
            _ensureOverlayBuilt = ensureOverlayBuilt;
            _overlayRootProvider = overlayRootProvider;
            _screenToLocal = screenToLocal;
            _hideContextMenu = hideContextMenu;
        }

        public void RegisterDesktopGridMapper(Func<Vector2, (int col, int row, int maxCols, int maxRows)> mapper)
        {
            _desktopGridMapper = mapper;
        }

        public void RegisterPetFeedHandlers(
            Func<bool> isPetSummonedProvider,
            Func<Vector2, bool> petHitTester,
            Action<string> onArchiveFedToPet,
            Action<string, DraggedItemKind> onNonArchiveRejectedByPet)
        {
            _isPetSummonedProvider = isPetSummonedProvider;
            _petHitTester = petHitTester;
            _onArchiveFedToPet = onArchiveFedToPet;
            _onNonArchiveRejectedByPet = onNonArchiveRejectedByPet;
        }

        public void FeedArchiveById(string fileId)
        {
            if (!string.IsNullOrEmpty(fileId))
                _onArchiveFedToPet?.Invoke(fileId);
        }

        public void BeginFolderDrag(string folderId, string displayName, Sprite iconSprite, PointerEventData eventData)
            => BeginItemDrag(DraggedItemKind.Folder, ComputerFileKind.Text, folderId, displayName, iconSprite, eventData);

        public void BeginFileDrag(
            string fileId,
            string displayName,
            Sprite iconSprite,
            PointerEventData eventData,
            ComputerFileKind fileKind = ComputerFileKind.Text)
        {
            if (fileKind == ComputerFileKind.Archive && _fileSystem != null && _fileSystem.TryGetFile(fileId, out var file))
                iconSprite = _packService?.FindArchiveItem(file.ItemId)?.Icon ?? iconSprite;
            BeginItemDrag(DraggedItemKind.File, fileKind, fileId, displayName, iconSprite, eventData);
        }

        public void UpdateDrag(PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(_draggingItemId) || _dragGhostRect == null || eventData == null)
                return;

            _dragGhostRect.anchoredPosition = _screenToLocal(eventData.position);
            bool overPet = IsPointerOverDesktopPet(eventData);
            SetDragGhostPetHover(overPet);
            if (overPet)
                ClearHoveredTarget();
            else
                UpdateHoveredDropTarget(eventData);
        }

        public void EndDrag(PointerEventData eventData)
        {
            string itemId = _draggingItemId;
            DraggedItemKind kind = _draggingKind;
            ComputerFileKind fileKind = _draggingFileKind;
            _draggingItemId = null;

            SetDragGhostPetHover(overPet: false);
            if (_dragGhost != null)
                _dragGhost.SetActive(false);

            ClearHoveredTarget();

            if (string.IsNullOrEmpty(itemId) || eventData == null || _fileSystem == null)
                return;

            if (IsPointerOverDesktopPet(eventData))
            {
                if (kind == DraggedItemKind.File && fileKind == ComputerFileKind.Archive)
                    _onArchiveFedToPet?.Invoke(itemId);
                else
                    _onNonArchiveRejectedByPet?.Invoke(itemId, kind);
                return;
            }

            ResolveDropAndMove(kind, itemId, eventData);
        }

        public void BuildUi(RectTransform overlayRoot)
        {
            var font = _fontProvider?.Invoke();
            _dragGhost = new GameObject("FolderDragGhost", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            _dragGhost.transform.SetParent(overlayRoot, false);
            _dragGhostRect = _dragGhost.GetComponent<RectTransform>();
            _dragGhostRect.anchorMin = new Vector2(0.5f, 0.5f);
            _dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
            _dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
            _dragGhostRect.sizeDelta = new Vector2(118f, 102f);

            var cg = _dragGhost.GetComponent<CanvasGroup>();
            cg.alpha = 0.90f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var bg = _dragGhost.GetComponent<Image>();
            _dragGhostBg = bg;
            if (_theme != null)
            {
                _theme.ApplyRoundedFill(bg, new Color(0.88f, 0.94f, 0.99f, 0.78f), _theme.ButtonCornerMultiplier);
                _theme.AttachSoftShadow(_dragGhost.transform, spread: 12f, offset: new Vector2(0f, -3f), rounded: true, alphaScale: 0.7f);
            }
            else
            {
                bg.color = new Color(0.88f, 0.94f, 0.99f, 0.72f);
            }
            bg.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(_dragGhost.transform, false);
            var iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 1f);
            iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.anchoredPosition = new Vector2(0f, -8f);
            iconRect.sizeDelta = new Vector2(56f, 56f);
            _dragGhostIcon = iconGo.GetComponent<Image>();
            _dragGhostIcon.preserveAspect = true;
            _dragGhostIcon.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(_dragGhost.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(0.5f, 0f);
            labelRect.anchoredPosition = new Vector2(0f, 6f);
            labelRect.sizeDelta = new Vector2(-8f, 28f);
            _dragGhostLabel = labelGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, _dragGhostLabel, 19f, TextPrimary, TextAlignmentOptions.Center);
            _dragGhostLabel.overflowMode = TextOverflowModes.Ellipsis;
            _dragGhostLabel.raycastTarget = false;

            _dragGhostHintPill = new GameObject("PetFeedHintPill", typeof(RectTransform), typeof(Image));
            _dragGhostHintPill.transform.SetParent(_dragGhost.transform, false);
            var pillRect = _dragGhostHintPill.GetComponent<RectTransform>();
            pillRect.anchorMin = new Vector2(0.5f, 0f);
            pillRect.anchorMax = new Vector2(0.5f, 0f);
            pillRect.pivot = new Vector2(0.5f, 1f);
            pillRect.anchoredPosition = new Vector2(0f, -6f);
            pillRect.sizeDelta = new Vector2(158f, 28f);
            _dragGhostHintBg = _dragGhostHintPill.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(_dragGhostHintBg, new Color(0.14f, 0.56f, 0.34f, 0.95f), _theme.BadgeCornerMultiplier);
            else
                _dragGhostHintBg.color = new Color(0.14f, 0.56f, 0.34f, 0.95f);
            _dragGhostHintBg.raycastTarget = false;

            var pillTxtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            pillTxtGo.transform.SetParent(_dragGhostHintPill.transform, false);
            var ptRect = pillTxtGo.GetComponent<RectTransform>();
            ptRect.anchorMin = Vector2.zero;
            ptRect.anchorMax = Vector2.one;
            ptRect.offsetMin = Vector2.zero;
            ptRect.offsetMax = Vector2.zero;
            _dragGhostHintText = pillTxtGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, _dragGhostHintText, 15f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            _dragGhostHintText.raycastTarget = false;
            _dragGhostHintPill.SetActive(false);

            _dragGhost.SetActive(false);
        }

        public void Dispose()
        {
            ClearHoveredTarget();
            DesktopCursorService.Current?.ClearCursor(this);
            _draggingItemId = null;
            _desktopGridMapper = null;
            _petHitTester = null;
            _isPetSummonedProvider = null;
            _onArchiveFedToPet = null;
            _onNonArchiveRejectedByPet = null;
        }

        private void BeginItemDrag(
            DraggedItemKind kind,
            ComputerFileKind fileKind,
            string itemId,
            string displayName,
            Sprite iconSprite,
            PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(itemId) || !_ensureOverlayBuilt())
                return;

            _hideContextMenu?.Invoke();
            _draggingKind = kind;
            _draggingFileKind = fileKind;
            _draggingItemId = itemId;

            if (_dragGhostIcon != null)
            {
                Sprite resolved = iconSprite != null
                    ? iconSprite
                    : (kind == DraggedItemKind.Folder ? _folderSpriteProvider?.Invoke() : _fileSpriteProvider?.Invoke());
                _dragGhostIcon.sprite = resolved;
                Color tint = resolved != null
                    ? (kind == DraggedItemKind.File && fileKind == ComputerFileKind.Archive
                        ? new Color(1.0f, 0.92f, 0.70f, 0.92f)
                        : new Color(1f, 1f, 1f, 0.88f))
                    : new Color(0.65f, 0.82f, 0.95f, 0.88f);
                _dragGhostIcon.color = tint;
            }
            if (_dragGhostLabel != null)
                _dragGhostLabel.text = displayName ?? string.Empty;
            SetDragGhostPetHover(overPet: false);

            var overlayRoot = _overlayRootProvider?.Invoke();
            if (overlayRoot != null)
                overlayRoot.SetAsLastSibling();
            _dragGhost.SetActive(true);
            UpdateDrag(eventData);
        }

        private bool IsPointerOverDesktopPet(PointerEventData eventData)
        {
            if (eventData == null || !IsPetSummoned || _petHitTester == null)
                return false;

            if (!_petHitTester(eventData.position))
                return false;

            var eventSystem = EventSystem.current;
            if (eventSystem == null)
                return false;

            _raycastBuffer.Clear();
            eventSystem.RaycastAll(eventData, _raycastBuffer);
            // Use the same frontmost hit as pointer input so covering UI also blocks feeding.
            foreach (var hit in _raycastBuffer)
            {
                if (hit.gameObject != null)
                    return hit.gameObject.TryGetComponent<PetRaycastImage>(out _);
            }
            return false;
        }

        private void SetDragGhostPetHover(bool overPet)
        {
            if (_dragGhostBg != null)
            {
                if (!overPet)
                    _dragGhostBg.color = new Color(0.88f, 0.94f, 0.99f, 0.72f);
                else if (_draggingKind == DraggedItemKind.File && _draggingFileKind == ComputerFileKind.Archive)
                    _dragGhostBg.color = new Color(0.98f, 0.92f, 0.72f, 0.88f);
                else
                    _dragGhostBg.color = new Color(0.98f, 0.84f, 0.84f, 0.84f);
            }

            if (_dragGhostHintPill != null)
                _dragGhostHintPill.SetActive(overPet);

            if (overPet && _dragGhostHintBg != null && _dragGhostHintText != null)
            {
                bool isArchive = _draggingKind == DraggedItemKind.File && _draggingFileKind == ComputerFileKind.Archive;
                _dragGhostHintBg.color = isArchive
                    ? new Color(0.14f, 0.56f, 0.34f, 0.95f)
                    : new Color(0.75f, 0.22f, 0.22f, 0.95f);
                _dragGhostHintText.text = isArchive ? "松手喂给薇薇安" : "仅支持压缩包 (.zip)";

                if (isArchive)
                    DesktopCursorService.Current?.SetCursor(this, DesktopCursorKind.PetFeed, DesktopCursorService.PriorityActiveDrag + 10);
                else
                    DesktopCursorService.Current?.ClearCursor(this);
            }
            else
            {
                DesktopCursorService.Current?.ClearCursor(this);
            }
        }

        private void UpdateHoveredDropTarget(PointerEventData eventData)
        {
            var candidate = FindBestDropTarget(eventData, _draggingKind, _draggingItemId, highlightOnlyFolders: true);
            if (ReferenceEquals(candidate, _hoveredDropTarget))
                return;

            ClearHoveredTarget();
            _hoveredDropTarget = candidate;
            if (_hoveredDropTarget != null)
                _hoveredDropTarget.SetDropHighlight(true);
        }

        private void ClearHoveredTarget()
        {
            if (_hoveredDropTarget != null)
            {
                _hoveredDropTarget.SetDropHighlight(false);
                _hoveredDropTarget = null;
            }
        }

        private bool CanMoveItemTo(DraggedItemKind kind, string itemId, string targetFolderId)
        {
            if (_fileSystem == null || string.IsNullOrEmpty(targetFolderId))
                return false;

            return kind == DraggedItemKind.Folder
                ? _fileSystem.CanMoveFolder(itemId, targetFolderId)
                : _fileSystem.CanMoveFile(itemId, targetFolderId);
        }

        private void ResolveDropAndMove(DraggedItemKind kind, string itemId, PointerEventData eventData)
        {
            var target = FindBestDropTarget(eventData, kind, itemId, highlightOnlyFolders: false);
            if (target != null && (target.Kind == FolderDropKind.Folder || target.Kind == FolderDropKind.BreadcrumbFolder))
            {
                if (CanMoveItemTo(kind, itemId, target.TargetFolderId))
                {
                    if (kind == DraggedItemKind.Folder)
                        _fileSystem.MoveFolderAsync(itemId, target.TargetFolderId).Forget();
                    else
                        _fileSystem.MoveFileAsync(itemId, target.TargetFolderId).Forget();
                }
                return;
            }

            if (target != null && target.Kind == FolderDropKind.WindowBackground)
            {
                if (CanMoveItemTo(kind, itemId, target.TargetFolderId))
                {
                    if (target.TargetFolderId == ComputerFileSystemStore.DesktopId)
                    {
                        if (kind == DraggedItemKind.Folder)
                            _fileSystem.MoveFolderAsync(itemId, ComputerFileSystemStore.DesktopId, 1, 0, 12, 7).Forget();
                        else
                            _fileSystem.MoveFileAsync(itemId, ComputerFileSystemStore.DesktopId, 1, 0, 12, 7).Forget();
                    }
                    else
                    {
                        if (kind == DraggedItemKind.Folder)
                            _fileSystem.MoveFolderAsync(itemId, target.TargetFolderId).Forget();
                        else
                            _fileSystem.MoveFileAsync(itemId, target.TargetFolderId).Forget();
                    }
                }
                return;
            }

            // Dropped outside My Computer window -> move onto Desktop at snapped grid cell
            int col = 1;
            int row = 0;
            int maxCols = 12;
            int maxRows = 7;
            if (_desktopGridMapper != null)
                (col, row, maxCols, maxRows) = _desktopGridMapper(eventData.position);

            if (kind == DraggedItemKind.Folder)
                _fileSystem.MoveFolderAsync(itemId, ComputerFileSystemStore.DesktopId, col, row, maxCols, maxRows).Forget();
            else
                _fileSystem.MoveFileAsync(itemId, ComputerFileSystemStore.DesktopId, col, row, maxCols, maxRows).Forget();
        }

        private FolderDropTarget FindBestDropTarget(
            PointerEventData eventData,
            DraggedItemKind kind,
            string draggingItemId,
            bool highlightOnlyFolders)
        {
            if (EventSystem.current == null)
                return null;

            _raycastBuffer.Clear();
            EventSystem.current.RaycastAll(eventData, _raycastBuffer);

            FolderDropTarget windowBg = null;
            for (int i = 0; i < _raycastBuffer.Count; i++)
            {
                var go = _raycastBuffer[i].gameObject;
                if (go == null)
                    continue;

                var target = go.GetComponentInParent<FolderDropTarget>();
                if (target == null)
                    continue;

                if (target.Kind == FolderDropKind.Folder || target.Kind == FolderDropKind.BreadcrumbFolder)
                {
                    if (kind == DraggedItemKind.Folder && string.Equals(target.TargetFolderId, draggingItemId, StringComparison.Ordinal))
                        continue;

                    if (CanMoveItemTo(kind, draggingItemId, target.TargetFolderId))
                        return target;
                }
                else if (!highlightOnlyFolders && target.Kind == FolderDropKind.WindowBackground)
                {
                    windowBg ??= target;
                    break;
                }
            }

            return windowBg;
        }
    }
}
