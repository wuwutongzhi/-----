using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public enum DraggedItemKind
    {
        Folder,
        File
    }

    /// <summary>
    /// Scoped Desktop OS overlay coordinator for shared right-click context menus,
    /// rename dialogs (with DesktopExplorer-style pre-extension selection), and cross-window
    /// drag-and-drop for both folders and files between Desktop and My Computer.
    /// </summary>
    public sealed class DesktopOsOverlayHost : IDisposable
    {
        private sealed class EscapeWatcher : MonoBehaviour
        {
            public Action EscapePressed;

            private void Update()
            {
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                    EscapePressed?.Invoke();
            }
        }

        private static readonly Color TextPrimary = new(0.090f, 0.188f, 0.290f, 1f);
        private static readonly Color TextMuted = new(0.450f, 0.550f, 0.650f, 1f);
        private static readonly Color MenuHover = new(0.890f, 0.945f, 0.984f, 1f);
        private static readonly Color MenuPressed = new(0.800f, 0.894f, 0.957f, 1f);
        private static readonly Color DangerText = new(0.700f, 0.165f, 0.165f, 1f);
        private static readonly Color DangerHover = new(0.988f, 0.915f, 0.915f, 1f);
        private static readonly Color BorderColor = new(0.710f, 0.800f, 0.875f, 1f);
        private static readonly Color AccentBg = new(0.925f, 0.957f, 0.980f, 1f);
        private static readonly Color AccentHover = new(0.824f, 0.906f, 0.957f, 1f);
        private static readonly Color NavyBg = new(0.102f, 0.188f, 0.294f, 1f);

        private readonly ComputerFileSystemStore _fileSystem;
        private readonly List<RaycastResult> _raycastBuffer = new();
        private readonly List<GameObject> _menuButtons = new();

        private Canvas _rootCanvas;
        private RectTransform _overlayRoot;
        private TMP_FontAsset _font;
        private Sprite _folderSprite;
        private Sprite _fileSprite;
        private Func<Vector2, (int col, int row, int maxCols, int maxRows)> _desktopGridMapper;

        // Context menu
        private GameObject _contextBackdrop;
        private RectTransform _contextPanel;
        private RectTransform _contextContent;

        // Rename dialog
        private GameObject _renameBackdrop;
        private RectTransform _renameCardBorder;
        private TMP_Text _renameTitle;
        private TMP_Text _renameHint;
        private TMP_InputField _renameInput;
        private Action<string> _renameConfirmCallback;

        // Drag ghost
        private GameObject _dragGhost;
        private RectTransform _dragGhostRect;
        private Image _dragGhostIcon;
        private TMP_Text _dragGhostLabel;
        private string _draggingItemId;
        private DraggedItemKind _draggingKind;
        private FolderDropTarget _hoveredDropTarget;

        public Sprite FolderSprite => _folderSprite;
        public Sprite FileSprite => _fileSprite;
        public TMP_FontAsset Font => _font;

        public DesktopOsOverlayHost(ComputerFileSystemStore fileSystem)
        {
            _fileSystem = fileSystem;
        }

        public void SetVisualDefaults(TMP_FontAsset font, Sprite folderSprite, Transform canvasHint, Sprite fileSprite = null)
        {
            if (font != null)
                _font = font;
            if (folderSprite != null)
                _folderSprite = folderSprite;
            if (fileSprite != null)
                _fileSprite = fileSprite;
            if (_rootCanvas == null && canvasHint != null)
                _rootCanvas = canvasHint.GetComponentInParent<Canvas>()?.rootCanvas;
        }

        public void RegisterDesktopGridMapper(Func<Vector2, (int col, int row, int maxCols, int maxRows)> mapper)
        {
            _desktopGridMapper = mapper;
        }

        public void Dispose()
        {
            ClearHoveredTarget();
            _draggingItemId = null;
            if (_overlayRoot != null)
                UnityEngine.Object.Destroy(_overlayRoot.gameObject);
            _overlayRoot = null;
            _rootCanvas = null;
            _desktopGridMapper = null;
        }

        public void ShowContextMenu(Vector2 screenPosition, params OsContextMenuOption[] options)
        {
            if (options == null || options.Length == 0)
                return;

            if (!EnsureOverlayBuilt())
                return;

            HideRenameDialog();
            ClearMenuButtons();

            for (int i = 0; i < options.Length; i++)
            {
                var opt = options[i];
                var btn = CreateMenuButton(opt.Label, opt.IsDanger);
                var captured = opt.Callback;
                btn.onClick.AddListener(() =>
                {
                    HideContextMenu();
                    captured?.Invoke();
                });
                _menuButtons.Add(btn.gameObject);
            }

            _overlayRoot.SetAsLastSibling();
            _contextBackdrop.SetActive(true);
            _contextPanel.gameObject.SetActive(true);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_contextContent);
            float panelW = 196f;
            float panelH = options.Length * 38f + 12f;
            _contextPanel.sizeDelta = new Vector2(panelW, panelH);

            var localPos = ScreenToOverlayLocal(screenPosition);
            Rect bounds = _overlayRoot.rect;
            float clampedX = Mathf.Clamp(localPos.x, bounds.xMin + 8f, bounds.xMax - panelW - 8f);
            float clampedY = Mathf.Clamp(localPos.y, bounds.yMin + panelH + 8f, bounds.yMax - 8f);
            _contextPanel.anchoredPosition = new Vector2(clampedX, clampedY);
        }

        public void HideContextMenu()
        {
            if (_contextBackdrop != null)
                _contextBackdrop.SetActive(false);
            if (_contextPanel != null)
                _contextPanel.gameObject.SetActive(false);
        }

        public void ShowRenameDialog(
            string title,
            string currentName,
            Action<string> onConfirmed,
            bool selectBeforeExtension = false,
            string hintText = null)
        {
            if (!EnsureOverlayBuilt())
                return;

            HideContextMenu();
            _renameConfirmCallback = onConfirmed;
            if (_renameTitle != null)
                _renameTitle.text = string.IsNullOrEmpty(title) ? "重命名" : title;
            if (_renameInput != null)
                _renameInput.SetTextWithoutNotify(currentName ?? string.Empty);

            bool hasHint = !string.IsNullOrEmpty(hintText);
            if (_renameHint != null)
            {
                _renameHint.gameObject.SetActive(hasHint);
                _renameHint.text = hintText ?? string.Empty;
            }
            if (_renameCardBorder != null)
                _renameCardBorder.sizeDelta = new Vector2(468f, hasHint ? 222f : 190f);

            _overlayRoot.SetAsLastSibling();
            _renameBackdrop.SetActive(true);

            if (_renameInput != null)
                FocusRenameInputAsync(currentName ?? string.Empty, selectBeforeExtension).Forget();
        }

        private async UniTaskVoid FocusRenameInputAsync(string text, bool selectBeforeExtension)
        {
            await UniTask.Yield();
            if (_renameInput == null || _renameBackdrop == null || !_renameBackdrop.activeSelf)
                return;

            _renameInput.ActivateInputField();
            _renameInput.Select();

            if (selectBeforeExtension)
            {
                int dot = text.LastIndexOf('.');
                if (dot > 0)
                {
                    _renameInput.selectionAnchorPosition = 0;
                    _renameInput.selectionFocusPosition = dot;
                    _renameInput.caretPosition = dot;
                }
            }
        }

        public void HideRenameDialog()
        {
            _renameConfirmCallback = null;
            if (_renameBackdrop != null)
                _renameBackdrop.SetActive(false);
        }

        public void BeginFolderDrag(string folderId, string displayName, Sprite iconSprite, PointerEventData eventData)
            => BeginItemDrag(DraggedItemKind.Folder, folderId, displayName, iconSprite, eventData);

        public void BeginFileDrag(string fileId, string displayName, Sprite iconSprite, PointerEventData eventData)
            => BeginItemDrag(DraggedItemKind.File, fileId, displayName, iconSprite, eventData);

        private void BeginItemDrag(DraggedItemKind kind, string itemId, string displayName, Sprite iconSprite, PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(itemId) || !EnsureOverlayBuilt())
                return;

            HideContextMenu();
            _draggingKind = kind;
            _draggingItemId = itemId;

            if (_dragGhostIcon != null)
            {
                Sprite resolved = iconSprite != null
                    ? iconSprite
                    : (kind == DraggedItemKind.Folder ? _folderSprite : _fileSprite);
                _dragGhostIcon.sprite = resolved;
                _dragGhostIcon.color = resolved != null ? new Color(1f, 1f, 1f, 0.88f) : new Color(0.65f, 0.82f, 0.95f, 0.88f);
            }
            if (_dragGhostLabel != null)
                _dragGhostLabel.text = displayName ?? string.Empty;

            _overlayRoot.SetAsLastSibling();
            _dragGhost.SetActive(true);
            UpdateFolderDrag(eventData);
        }

        public void UpdateFolderDrag(PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(_draggingItemId) || _dragGhostRect == null || eventData == null)
                return;

            _dragGhostRect.anchoredPosition = ScreenToOverlayLocal(eventData.position);
            UpdateHoveredDropTarget(eventData);
        }

        public void EndFolderDrag(PointerEventData eventData)
        {
            string itemId = _draggingItemId;
            DraggedItemKind kind = _draggingKind;
            _draggingItemId = null;

            if (_dragGhost != null)
                _dragGhost.SetActive(false);

            ClearHoveredTarget();

            if (string.IsNullOrEmpty(itemId) || eventData == null || _fileSystem == null)
                return;

            ResolveDropAndMove(kind, itemId, eventData);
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

        private bool EnsureOverlayBuilt()
        {
            if (_overlayRoot != null)
                return true;

            if (_rootCanvas == null)
            {
                var uiRoot = UnityEngine.Object.FindFirstObjectByType<UIRoot>();
                if (uiRoot != null)
                    _rootCanvas = uiRoot.GetComponent<Canvas>();
                if (_rootCanvas == null)
                    _rootCanvas = UnityEngine.Object.FindFirstObjectByType<Canvas>()?.rootCanvas;
            }

            if (_rootCanvas == null)
                return false;

            var rootGo = new GameObject("[DesktopOsOverlay]", typeof(RectTransform), typeof(EscapeWatcher));
            rootGo.transform.SetParent(_rootCanvas.transform, false);
            _overlayRoot = rootGo.GetComponent<RectTransform>();
            _overlayRoot.anchorMin = Vector2.zero;
            _overlayRoot.anchorMax = Vector2.one;
            _overlayRoot.offsetMin = Vector2.zero;
            _overlayRoot.offsetMax = Vector2.zero;

            var watcher = rootGo.GetComponent<EscapeWatcher>();
            watcher.EscapePressed = () =>
            {
                HideContextMenu();
                HideRenameDialog();
            };

            BuildContextMenuUi();
            BuildRenameDialogUi();
            BuildDragGhostUi();
            return true;
        }

        private void BuildContextMenuUi()
        {
            _contextBackdrop = new GameObject("ContextMenuBackdrop", typeof(RectTransform), typeof(Image), typeof(EmptyAreaRightClickHandler));
            _contextBackdrop.transform.SetParent(_overlayRoot, false);
            var bdRect = _contextBackdrop.GetComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;

            var bdImg = _contextBackdrop.GetComponent<Image>();
            bdImg.color = new Color(0f, 0f, 0f, 0f);
            bdImg.raycastTarget = true;

            var bdHandler = _contextBackdrop.GetComponent<EmptyAreaRightClickHandler>();
            bdHandler.LeftClicked += HideContextMenu;
            bdHandler.RightClicked += _ => HideContextMenu();

            var panelGo = new GameObject("ContextMenuPanel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(_overlayRoot, false);
            _contextPanel = panelGo.GetComponent<RectTransform>();
            _contextPanel.anchorMin = new Vector2(0.5f, 0.5f);
            _contextPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _contextPanel.pivot = new Vector2(0f, 1f);
            panelGo.GetComponent<Image>().color = BorderColor;

            var innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            innerGo.transform.SetParent(panelGo.transform, false);
            _contextContent = innerGo.GetComponent<RectTransform>();
            _contextContent.anchorMin = Vector2.zero;
            _contextContent.anchorMax = Vector2.one;
            _contextContent.offsetMin = new Vector2(1.5f, 1.5f);
            _contextContent.offsetMax = new Vector2(-1.5f, -1.5f);
            innerGo.GetComponent<Image>().color = Color.white;

            var vlg = innerGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _contextBackdrop.SetActive(false);
            panelGo.SetActive(false);
        }

        private Button CreateMenuButton(string label, bool isDanger)
        {
            var go = new GameObject("MenuItem_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(_contextContent, false);

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 36f;
            le.preferredHeight = 36f;

            var img = go.GetComponent<Image>();
            img.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = isDanger ? DangerHover : MenuHover,
                pressedColor = isDanger ? DangerHover : MenuPressed,
                selectedColor = isDanger ? DangerHover : MenuHover,
                disabledColor = new Color(0.92f, 0.94f, 0.96f, 0.8f),
                colorMultiplier = 1f,
                fadeDuration = 0.06f
            };

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = new Vector2(14f, 0f);
            txtRect.offsetMax = new Vector2(-14f, 0f);

            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tmp, 19f, isDanger ? DangerText : TextPrimary, TextAlignmentOptions.MidlineLeft);
            tmp.text = label;
            tmp.raycastTarget = false;

            return btn;
        }

        private void ClearMenuButtons()
        {
            for (int i = 0; i < _menuButtons.Count; i++)
            {
                if (_menuButtons[i] != null)
                    UnityEngine.Object.Destroy(_menuButtons[i]);
            }
            _menuButtons.Clear();
        }

        private void BuildRenameDialogUi()
        {
            _renameBackdrop = new GameObject("RenameBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            _renameBackdrop.transform.SetParent(_overlayRoot, false);
            var bdRect = _renameBackdrop.GetComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;
            _renameBackdrop.GetComponent<Image>().color = new Color(0.06f, 0.12f, 0.19f, 0.34f);

            var bdBtn = _renameBackdrop.GetComponent<Button>();
            bdBtn.transition = Selectable.Transition.None;
            bdBtn.onClick.AddListener(HideRenameDialog);

            var cardBorder = new GameObject("RenameDialogBorder", typeof(RectTransform), typeof(Image));
            cardBorder.transform.SetParent(_renameBackdrop.transform, false);
            _renameCardBorder = cardBorder.GetComponent<RectTransform>();
            _renameCardBorder.anchorMin = new Vector2(0.5f, 0.5f);
            _renameCardBorder.anchorMax = new Vector2(0.5f, 0.5f);
            _renameCardBorder.pivot = new Vector2(0.5f, 0.5f);
            _renameCardBorder.anchoredPosition = Vector2.zero;
            _renameCardBorder.sizeDelta = new Vector2(468f, 190f);
            cardBorder.GetComponent<Image>().color = BorderColor;

            var card = new GameObject("RenameDialog", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(cardBorder.transform, false);
            var cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = Vector2.zero;
            cardRect.anchorMax = Vector2.one;
            cardRect.offsetMin = new Vector2(1.5f, 1.5f);
            cardRect.offsetMax = new Vector2(-1.5f, -1.5f);
            card.GetComponent<Image>().color = Color.white;

            var header = new GameObject("Header", typeof(RectTransform), typeof(Image));
            header.transform.SetParent(card.transform, false);
            var headerRect = header.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, 44f);
            header.GetComponent<Image>().color = AccentBg;

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(header.transform, false);
            var titleRect = titleGo.GetComponent<RectTransform>();
            titleRect.anchorMin = Vector2.zero;
            titleRect.anchorMax = Vector2.one;
            titleRect.offsetMin = new Vector2(18f, 0f);
            titleRect.offsetMax = new Vector2(-18f, 0f);
            _renameTitle = titleGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_renameTitle, 21f, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _renameTitle.text = "重命名";

            var inputBorder = new GameObject("InputBorder", typeof(RectTransform), typeof(Image));
            inputBorder.transform.SetParent(card.transform, false);
            var ibRect = inputBorder.GetComponent<RectTransform>();
            ibRect.anchorMin = new Vector2(0f, 1f);
            ibRect.anchorMax = new Vector2(1f, 1f);
            ibRect.pivot = new Vector2(0.5f, 1f);
            ibRect.anchoredPosition = new Vector2(0f, -60f);
            ibRect.sizeDelta = new Vector2(-40f, 44f);
            inputBorder.GetComponent<Image>().color = BorderColor;

            var inputGo = new GameObject("RenameInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inputGo.transform.SetParent(inputBorder.transform, false);
            var inRect = inputGo.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(1.5f, 1.5f);
            inRect.offsetMax = new Vector2(-1.5f, -1.5f);
            var inputBg = inputGo.GetComponent<Image>();
            inputBg.color = Color.white;

            var viewportGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            viewportGo.transform.SetParent(inputGo.transform, false);
            var vpRect = viewportGo.GetComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = new Vector2(12f, 4f);
            vpRect.offsetMax = new Vector2(-12f, -4f);

            var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(TextMeshProUGUI));
            phGo.transform.SetParent(viewportGo.transform, false);
            var phRect = phGo.GetComponent<RectTransform>();
            phRect.anchorMin = Vector2.zero;
            phRect.anchorMax = Vector2.one;
            phRect.offsetMin = Vector2.zero;
            phRect.offsetMax = Vector2.zero;
            var phTmp = phGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(phTmp, 21f, TextMuted, TextAlignmentOptions.MidlineLeft);
            phTmp.text = "请输入新名称";

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(viewportGo.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;
            var txtTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(txtTmp, 21f, TextPrimary, TextAlignmentOptions.MidlineLeft);

            _renameInput = inputGo.GetComponent<TMP_InputField>();
            _renameInput.targetGraphic = inputBg;
            _renameInput.textViewport = vpRect;
            _renameInput.textComponent = txtTmp;
            _renameInput.placeholder = phTmp;
            if (_font != null)
                _renameInput.fontAsset = _font;
            _renameInput.characterLimit = 48;
            _renameInput.caretColor = TextPrimary;
            _renameInput.customCaretColor = true;
            _renameInput.selectionColor = new Color(0.70f, 0.85f, 0.96f, 0.65f);
            _renameInput.onSubmit.AddListener(_ => SubmitRename());

            var hintGo = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI));
            hintGo.transform.SetParent(card.transform, false);
            var hintRect = hintGo.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0f, 1f);
            hintRect.anchorMax = new Vector2(1f, 1f);
            hintRect.pivot = new Vector2(0.5f, 1f);
            hintRect.anchoredPosition = new Vector2(0f, -112f);
            hintRect.sizeDelta = new Vector2(-40f, 38f);
            _renameHint = hintGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_renameHint, 16f, TextMuted, TextAlignmentOptions.TopLeft);
            _renameHint.textWrappingMode = TextWrappingModes.Normal;
            _renameHint.raycastTarget = false;
            hintGo.SetActive(false);

            var cancelBtn = CreateDialogButton(card.transform, "CancelBtn", "取消", TextPrimary, AccentBg, AccentHover);
            var cancelRect = cancelBtn.GetComponent<RectTransform>();
            cancelRect.anchorMin = new Vector2(1f, 0f);
            cancelRect.anchorMax = new Vector2(1f, 0f);
            cancelRect.pivot = new Vector2(1f, 0f);
            cancelRect.anchoredPosition = new Vector2(-132f, 16f);
            cancelRect.sizeDelta = new Vector2(96f, 38f);
            cancelBtn.onClick.AddListener(HideRenameDialog);

            var confirmBtn = CreateDialogButton(card.transform, "ConfirmBtn", "确定", Color.white, NavyBg, new Color(0.16f, 0.28f, 0.42f, 1f));
            var confirmRect = confirmBtn.GetComponent<RectTransform>();
            confirmRect.anchorMin = new Vector2(1f, 0f);
            confirmRect.anchorMax = new Vector2(1f, 0f);
            confirmRect.pivot = new Vector2(1f, 0f);
            confirmRect.anchoredPosition = new Vector2(-20f, 16f);
            confirmRect.sizeDelta = new Vector2(96f, 38f);
            confirmBtn.onClick.AddListener(SubmitRename);

            _renameBackdrop.SetActive(false);
        }

        private Button CreateDialogButton(Transform parent, string name, string text, Color textColor, Color normalBg, Color hoverBg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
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
            var r = txtGo.GetComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tmp, 19f, textColor, TextAlignmentOptions.Center);
            tmp.text = text;
            tmp.raycastTarget = false;
            return btn;
        }

        private void SubmitRename()
        {
            var cb = _renameConfirmCallback;
            string value = _renameInput != null ? _renameInput.text : string.Empty;
            HideRenameDialog();
            cb?.Invoke(value);
        }

        private void BuildDragGhostUi()
        {
            _dragGhost = new GameObject("FolderDragGhost", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            _dragGhost.transform.SetParent(_overlayRoot, false);
            _dragGhostRect = _dragGhost.GetComponent<RectTransform>();
            _dragGhostRect.anchorMin = new Vector2(0.5f, 0.5f);
            _dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
            _dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
            _dragGhostRect.sizeDelta = new Vector2(118f, 102f);

            var cg = _dragGhost.GetComponent<CanvasGroup>();
            cg.alpha = 0.85f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var bg = _dragGhost.GetComponent<Image>();
            bg.color = new Color(0.88f, 0.94f, 0.99f, 0.72f);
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
            ApplyFont(_dragGhostLabel, 19f, TextPrimary, TextAlignmentOptions.Center);
            _dragGhostLabel.overflowMode = TextOverflowModes.Ellipsis;
            _dragGhostLabel.raycastTarget = false;

            _dragGhost.SetActive(false);
        }

        private Vector2 ScreenToOverlayLocal(Vector2 screenPos)
        {
            Camera cam = _rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? _rootCanvas.worldCamera
                : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlayRoot, screenPos, cam, out var localPoint);
            return localPoint;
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
    }
}
