using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    /// <summary>
    /// Scoped Desktop OS overlay facade coordinating shared context menus, modal dialogs
    /// (rename / folder picker), cross-window drag-and-drop, media resolution, and notifications.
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

        private readonly ComputerFileSystemStore _fileSystem;
        private readonly DesktopPackService _packService;
        private readonly DesktopThemeConfig _theme;
        private readonly IAudioService _audio;
        private readonly IUIManager _ui;

        private readonly DesktopMediaResolver _mediaResolver;
        private readonly DesktopContextMenuController _contextMenu;
        private readonly DesktopModalDialogController _dialogs;
        private readonly DesktopDragDropController _dragDrop;

        private Canvas _rootCanvas;
        private DesktopView _desktopView;
        private RectTransform _overlayRoot;
        private DesktopNotificationStack _notificationStack;
        private TMP_FontAsset _font;
        private Sprite _folderSprite;
        private Sprite _fileSprite;
        private Func<Vector2, (int col, int row, int maxCols, int maxRows)> _desktopGridMapper;
        private Action<string> _toastNotifier;
        private Action<string> _openTextFileHandler;
        private Action<string> _openImageFileHandler;
        private Action<string> _openVideoFileHandler;
        private Action<string> _openFolderHandler;

        public Sprite FolderSprite => _folderSprite;
        public Sprite FileSprite => _fileSprite;
        public TMP_FontAsset Font => _font;
        public DesktopThemeConfig Theme => _theme;
        public IAudioService Audio => _audio;
        public DesktopMediaCatalog MediaCatalog => _mediaResolver.MediaCatalog;
        public bool IsPetSummoned => _dragDrop.IsPetSummoned;

        public DesktopOsOverlayHost(
            ComputerFileSystemStore fileSystem,
            IUIManager ui,
            DesktopPackService packService = null,
            DesktopThemeConfig theme = null,
            IAudioService audio = null,
            DesktopMediaCatalog mediaCatalog = null)
        {
            _fileSystem = fileSystem;
            _ui = ui;
            _packService = packService;
            _theme = theme;
            _audio = audio;

            _mediaResolver = new DesktopMediaResolver(mediaCatalog, packService);
            _contextMenu = new DesktopContextMenuController(theme, audio, () => _font);
            _dialogs = new DesktopModalDialogController(
                fileSystem,
                ui,
                theme,
                audio,
                () => _font,
                () => _folderSprite,
                HideContextMenu);
            _dragDrop = new DesktopDragDropController(
                fileSystem,
                packService,
                theme,
                () => _font,
                () => _folderSprite,
                () => _fileSprite,
                EnsureOverlayBuilt,
                () => _overlayRoot,
                ScreenToOverlayLocal,
                HideContextMenu);
        }

        public void SetVisualDefaults(TMP_FontAsset font, Sprite folderSprite, Transform canvasHint, Sprite fileSprite = null)
        {
            if (font != null)
            {
                _font = font;
                _notificationStack?.SetFont(font);
            }
            if (folderSprite != null)
                _folderSprite = folderSprite;
            if (fileSprite != null)
                _fileSprite = fileSprite;
            if (canvasHint != null)
            {
                _rootCanvas ??= canvasHint.GetComponentInParent<Canvas>()?.rootCanvas;
                if (canvasHint.TryGetComponent<DesktopView>(out var desktopView))
                    _desktopView = desktopView;
            }
        }

        internal void DetachDesktopView(DesktopView view)
        {
            if (!ReferenceEquals(_desktopView, view))
                return;

            _desktopView = null;
            _dragDrop.EndDrag(null);
        }

        public void RegisterDesktopGridMapper(Func<Vector2, (int col, int row, int maxCols, int maxRows)> mapper)
        {
            _desktopGridMapper = mapper;
            _dragDrop.RegisterDesktopGridMapper(mapper);
        }

        public void RegisterImageResolver(Func<string, Sprite> resolver) => _mediaResolver.RegisterImageResolver(resolver);
        public void AddImageResolver(Func<string, Sprite> resolver) => _mediaResolver.AddImageResolver(resolver);
        public void RemoveImageResolver(Func<string, Sprite> resolver) => _mediaResolver.RemoveImageResolver(resolver);
        public void RegisterRuntimeSprite(string imageKey, Sprite sprite) => _mediaResolver.RegisterRuntimeSprite(imageKey, sprite);

        public void RegisterFolderOpener(Action<string> openFolder)
        {
            _openFolderHandler = openFolder;
        }

        public bool OpenFolder(string folderId)
        {
            if (_openFolderHandler == null)
                return false;
            HideContextMenu();
            _openFolderHandler(string.IsNullOrEmpty(folderId) ? ComputerFileSystemStore.RootId : folderId);
            return true;
        }

        public void RegisterToastNotifier(Action<string> toastNotifier)
        {
            _toastNotifier = toastNotifier;
        }

        public void RegisterFileWindowOpeners(Action<string> openTextFile, Action<string> openImageFile, Action<string> openVideoFile = null)
        {
            _openTextFileHandler = openTextFile;
            _openImageFileHandler = openImageFile;
            _openVideoFileHandler = openVideoFile;
        }

        public void RegisterPetFeedHandlers(
            Func<bool> isPetSummonedProvider,
            Func<Vector2, bool> petHitTester,
            Action<string> onArchiveFedToPet,
            Action<string, DraggedItemKind> onNonArchiveRejectedByPet)
        {
            _dragDrop.RegisterPetFeedHandlers(isPetSummonedProvider, petHitTester, onArchiveFedToPet, onNonArchiveRejectedByPet);
        }

        public void NotifyToast(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            Notify("桌面通知", message, DesktopNotificationKind.Info);
        }

        public void Notify(
            string title,
            string message,
            DesktopNotificationKind kind = DesktopNotificationKind.Info,
            Action onClicked = null,
            string actionHint = null,
            float duration = 3.2f,
            bool playSound = true)
        {
            if (string.IsNullOrEmpty(message))
                return;

            if (EnsureOverlayBuilt() && _notificationStack != null)
            {
                _overlayRoot.SetAsLastSibling();
                _notificationStack.Show(title, message, kind, onClicked, actionHint, duration, playSound);
                return;
            }

            _toastNotifier?.Invoke(message);
        }

        public Sprite ResolveImageSprite(string imageKey) => _mediaResolver.ResolveImageSprite(imageKey);

        public bool TryResolveVideo(string videoKey, out MediaVideoEntry entry) =>
            _mediaResolver.TryResolveVideo(videoKey, out entry);

        public DesktopFileVisualStyle ResolveFileVisualStyle(ComputerFileEntry file) =>
            _packService != null ? _packService.ResolveFileVisualStyle(file) : default;

        /// <summary>
        /// Saves text content and runs compilation checks via DesktopPackService, showing UI toast/notification feedback.
        /// </summary>
        public async UniTask<bool> SaveAndCompileTextFileAsync(string fileId, string newText)
        {
            if (_packService == null)
                return _fileSystem != null && await _fileSystem.UpdateFileTextAsync(fileId, newText);

            var result = await _packService.SaveAndCompileTextFileAsync(fileId, newText);
            if (!result.Saved)
                return false;

            if (result.Compiled)
                Notify("脚本校验通过", result.ToastMessage, DesktopNotificationKind.Success);
            else if (result.RevertedFromSpecial)
                NotifyToast($"已保存「{result.DisplayName}」，代码已变更，恢复为普通 .txt");

            return true;
        }

        public bool TryOpenMinimalFile(ComputerFileEntry file)
        {
            if (file.Kind == ComputerFileKind.Text && _openTextFileHandler != null)
            {
                HideContextMenu();
                _openTextFileHandler(file.Id);
                return true;
            }

            if (file.Kind == ComputerFileKind.Image && _openImageFileHandler != null)
            {
                HideContextMenu();
                _openImageFileHandler(file.Id);
                return true;
            }

            if (file.Kind == ComputerFileKind.Video && _openVideoFileHandler != null)
            {
                HideContextMenu();
                _openVideoFileHandler(file.Id);
                return true;
            }

            if (file.Kind == ComputerFileKind.Archive)
            {
                HideContextMenu();
                string detail = _packService?.FindArchiveItem(file.ItemId)?.Description;
                if (string.IsNullOrWhiteSpace(detail))
                    detail = string.IsNullOrWhiteSpace(file.PackSummary) ? "已打包的压缩包" : file.PackSummary;
                NotifyToast($"压缩包「{file.Name}」（{detail}）— 拖到桌宠薇薇安身上即可投喂");
                return true;
            }

            if (file.Kind == ComputerFileKind.Model || file.Kind == ComputerFileKind.Action)
            {
                HideContextMenu();
                string kindName = ComputerFileExtensions.GetKindDisplayName(file.Kind);
                string itemKey = !string.IsNullOrEmpty(file.ItemId) ? file.ItemId : file.MaterialId;
                string itemInfo = string.IsNullOrEmpty(itemKey) ? string.Empty : $" [{itemKey}]";
                NotifyToast($"{kindName}「{file.Name}」{itemInfo} — 可放入文件夹参与打包");
                return true;
            }

            return false;
        }

        public void FeedArchiveById(string fileId) => _dragDrop.FeedArchiveById(fileId);

        public void PackFolder(ComputerFolderEntry folder, Vector2? desktopHintScreenPos = null)
        {
            PackFolderAsync(folder, desktopHintScreenPos).Forget();
        }

        private async UniTaskVoid PackFolderAsync(ComputerFolderEntry folder, Vector2? desktopHintScreenPos)
        {
            if (_packService == null || string.IsNullOrEmpty(folder.Id))
            {
                AlertPresenter.Show(_ui, "压缩失败", "当前没有可用的压缩服务。");
                return;
            }

            int desiredCol = folder.DesktopColumn >= 0 ? folder.DesktopColumn + 1 : 1;
            int desiredRow = folder.DesktopRow >= 0 ? folder.DesktopRow : 0;
            int maxCols = 12;
            int maxRows = 7;
            if ((string.IsNullOrEmpty(folder.ParentId) || folder.Id == ComputerFileSystemStore.DesktopId) &&
                desktopHintScreenPos.HasValue &&
                _desktopGridMapper != null)
            {
                (desiredCol, desiredRow, maxCols, maxRows) = _desktopGridMapper(desktopHintScreenPos.Value);
            }

            var result = await _packService.PackFolderAsync(folder, desiredCol, desiredRow, maxCols, maxRows);
            if (result.Success && result.CreatedFile != null)
                Notify("打包完成", $"已打包为「{result.CreatedFile.FullName}」，可拖给桌宠薇薇安！", DesktopNotificationKind.Success);
            else
                AlertPresenter.Show(_ui, result.ErrorTitle ?? "压缩失败", result.ErrorMessage ?? "无法创建压缩包，请重试。");
        }

        public void Dispose()
        {
            _dialogs.HideAll();
            _dragDrop.Dispose();
            if (_overlayRoot != null)
                UnityEngine.Object.Destroy(_overlayRoot.gameObject);
            _overlayRoot = null;
            _rootCanvas = null;
            _desktopView = null;
            _desktopGridMapper = null;
            _openTextFileHandler = null;
            _openImageFileHandler = null;
            _openVideoFileHandler = null;
            _openFolderHandler = null;
            _toastNotifier = null;
        }

        public void ShowContextMenu(Vector2 screenPosition, params OsContextMenuOption[] options)
        {
            if (options == null || options.Length == 0 || !EnsureOverlayBuilt())
                return;

            _dialogs.HideRenameDialog();
            _contextMenu.Show(screenPosition, _overlayRoot, ScreenToOverlayLocal, options);
        }

        public void HideContextMenu() => _contextMenu.Hide();

        public void RequestFolderRename(string folderId, string name) =>
            _dialogs.RequestFolderRename(folderId, name);

        public void RequestFileRename(ComputerFileEntry file, string hint) =>
            _dialogs.RequestFileRename(file, hint);

        public void HideRenameDialog() => _dialogs.HideRenameDialog();

        public void ShowFolderPicker(
            string title,
            string initialFolderId,
            Action<string> onFolderSelected,
            string confirmButtonLabel = "选择此文件夹") =>
            _dialogs.ShowFolderPicker(title, initialFolderId, onFolderSelected, confirmButtonLabel);

        public void HideFolderPicker() => _dialogs.HideFolderPicker();

        public void BeginFolderDrag(string folderId, string displayName, Sprite iconSprite, PointerEventData eventData) =>
            _dragDrop.BeginFolderDrag(folderId, displayName, iconSprite, eventData);

        public void BeginFileDrag(string fileId, string displayName, Sprite iconSprite, PointerEventData eventData, ComputerFileKind fileKind = ComputerFileKind.Text) =>
            _dragDrop.BeginFileDrag(fileId, displayName, iconSprite, eventData, fileKind);

        public void UpdateFolderDrag(PointerEventData eventData) => _dragDrop.UpdateDrag(eventData);

        public void EndFolderDrag(PointerEventData eventData) => _dragDrop.EndDrag(eventData);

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
            var canvasRoot = _rootCanvas.GetComponent<UIRoot>();
            rootGo.transform.SetParent(canvasRoot != null ? canvasRoot.AboveOverlayLayer : _rootCanvas.transform, false);
            _overlayRoot = rootGo.GetComponent<RectTransform>();
            _overlayRoot.anchorMin = Vector2.zero;
            _overlayRoot.anchorMax = Vector2.one;
            _overlayRoot.offsetMin = Vector2.zero;
            _overlayRoot.offsetMax = Vector2.zero;

            var watcher = rootGo.GetComponent<EscapeWatcher>();
            watcher.EscapePressed = () =>
            {
                if (_desktopView != null && !_desktopView.InputEnabled)
                    return;
                HideContextMenu();
                HideRenameDialog();
                HideFolderPicker();
            };

            _contextMenu.BuildUi(_overlayRoot);
            _dragDrop.BuildUi(_overlayRoot);

            var stackGo = new GameObject("OsNotificationStack", typeof(RectTransform), typeof(DesktopNotificationStack));
            stackGo.transform.SetParent(_overlayRoot, false);
            _notificationStack = stackGo.GetComponent<DesktopNotificationStack>();
            _notificationStack.Initialize(_theme, _audio, _font);

            return true;
        }

        private Vector2 ScreenToOverlayLocal(Vector2 screenPos)
        {
            Camera cam = _rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? _rootCanvas.worldCamera
                : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlayRoot, screenPos, cam, out var localPoint);
            return localPoint;
        }

        internal static void ApplyFont(TMP_FontAsset font, TMP_Text tmp, float size, Color color, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
        {
            if (font != null)
                tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.richText = false;
        }
    }
}
