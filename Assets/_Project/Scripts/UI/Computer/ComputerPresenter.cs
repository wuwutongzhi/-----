using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Computer")]
    public sealed class ComputerPresenter : DesktopWindowPresenter<ComputerView>
    {
        private const string FileRenameHint = "提示：修改后缀名（如 .txt / .story / .img）会改变文件的打开与呈现方式；改回原后缀可无损恢复。";

        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;

        private string _currentFolderId = ComputerFileSystemStore.RootId;
        private string _activeFileId;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.SetTheme(WindowTheme);
            View.EnsureDynamicUi();
            if (_osOverlay != null)
            {
                _osOverlay.SetVisualDefaults(View.Font, View.FolderSprite, View.transform, View.FileSprite);
                _osOverlay.RegisterImageResolver(View.ResolveImageSprite);
            }

            _currentFolderId = ComputerFileSystemStore.RootId;
            _activeFileId = null;

            if (View.Home != null)
                View.Home.onClick.AddListener(GoHome);
            if (View.SidebarDesktop != null)
                View.SidebarDesktop.onClick.AddListener(GoDesktopFolder);
            View.EmptySpaceLeftClicked += OnEmptySpaceLeftClicked;
            View.EmptySpaceRightClicked += OnEmptySpaceRightClicked;
            View.FileShortcutRequested += OnFileShortcutRequested;

            if (_fileSystem != null)
                _fileSystem.Changed += OnFileSystemChanged;

            RefreshCurrentView();
        }

        protected override void OnAfterHide()
        {
            if (_fileSystem != null)
                _fileSystem.Changed -= OnFileSystemChanged;

            _osOverlay?.HideContextMenu();

            base.OnAfterHide();
            if (View == null)
                return;

            if (View.Home != null)
                View.Home.onClick.RemoveListener(GoHome);
            if (View.SidebarDesktop != null)
                View.SidebarDesktop.onClick.RemoveListener(GoDesktopFolder);
            View.EmptySpaceLeftClicked -= OnEmptySpaceLeftClicked;
            View.EmptySpaceRightClicked -= OnEmptySpaceRightClicked;
            View.FileShortcutRequested -= OnFileShortcutRequested;
            View.ClearDynamicContent();
        }

        public void OpenFolder(string folderId)
        {
            NavigateToFolder(folderId);
        }

        public void OpenFileById(string fileId)
        {
            if (_fileSystem == null || !_fileSystem.TryGetFile(fileId, out var file))
                return;

            _osOverlay?.HideContextMenu();
            if (_osOverlay != null && _osOverlay.TryOpenMinimalFile(file))
                return;

            _currentFolderId = _fileSystem.FolderExists(file.ParentId) ? file.ParentId : ComputerFileSystemStore.RootId;
            _activeFileId = file.Id;
            RefreshCurrentView();
        }

        private void OnFileSystemChanged()
        {
            if (View == null || _fileSystem == null)
                return;

            if (!string.IsNullOrEmpty(_activeFileId))
            {
                if (_fileSystem.TryGetFile(_activeFileId, out var activeFile))
                    _currentFolderId = _fileSystem.FolderExists(activeFile.ParentId) ? activeFile.ParentId : ComputerFileSystemStore.RootId;
                else
                    _activeFileId = null;
            }

            if (!_fileSystem.FolderExists(_currentFolderId))
            {
                _currentFolderId = ComputerFileSystemStore.RootId;
                _activeFileId = null;
            }

            RefreshCurrentView();
        }

        private void GoHome() => NavigateToFolder(ComputerFileSystemStore.RootId);
        private void GoDesktopFolder() => NavigateToFolder(ComputerFileSystemStore.DesktopId);

        private void NavigateToFolder(string folderId)
        {
            if (_fileSystem == null)
                return;

            Focus();
            _osOverlay?.HideContextMenu();
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            _currentFolderId = _fileSystem.FolderExists(folderId) ? folderId : ComputerFileSystemStore.RootId;
            _activeFileId = null;
            RefreshCurrentView();
        }

        private void OpenFile(string fileId)
        {
            if (_fileSystem == null || !_fileSystem.TryGetFile(fileId, out var file))
                return;

            _osOverlay?.HideContextMenu();
            if (_osOverlay != null && _osOverlay.TryOpenMinimalFile(file))
                return;

            if (file.Kind == ComputerFileKind.Corrupted)
                WindowAudio?.Play(DesktopAudioKeys.OsError);
            else
                WindowAudio?.Play(DesktopAudioKeys.UiClick);

            _activeFileId = fileId;
            RefreshCurrentView();
        }

        private void OnEmptySpaceLeftClicked()
        {
            Focus();
            _osOverlay?.HideContextMenu();
        }

        private void OnEmptySpaceRightClicked(Vector2 screenPos)
        {
            if (_osOverlay == null || _fileSystem == null)
                return;

            Focus();
            string folderId = _currentFolderId;
            var options = new List<OsContextMenuOption>();
            if (_fileSystem.CanPasteFile(folderId))
                options.Add(new OsContextMenuOption("粘贴 (Ctrl+V)", () => PasteFileAsync(folderId).Forget()));

            options.Add(new OsContextMenuOption("新建文件夹", () => _fileSystem.CreateFolderAsync(folderId).Forget()));
            options.Add(new OsContextMenuOption("新建文本文档 (.txt)", () => _fileSystem.CreateTextFileAsync(folderId).Forget()));
            _osOverlay.ShowContextMenu(screenPos, options.ToArray());
        }

        private void OnFolderRightClicked(ComputerFolderEntry folder, Vector2 screenPos)
        {
            if (_osOverlay == null || _fileSystem == null)
                return;

            var capturedFolder = folder;
            string folderId = folder.Id;
            string folderName = folder.Name;
            if (folder.IsBuiltIn)
            {
                _osOverlay.ShowContextMenu(
                    screenPos,
                    new OsContextMenuOption("打开", () => NavigateToFolder(folderId)),
                    new OsContextMenuOption("打包为压缩包 (.zip)", () => _osOverlay.PackFolder(capturedFolder)));
                return;
            }

            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("打开", () => NavigateToFolder(folderId)),
                new OsContextMenuOption("打包为压缩包 (.zip)", () => _osOverlay.PackFolder(capturedFolder)),
                new OsContextMenuOption("重命名 (F2)", () => RequestRenameFolder(folderId, folderName)),
                new OsContextMenuOption("删除", () => _fileSystem.DeleteFolderAsync(folderId).Forget(), isDanger: true));
        }

        private void OnFileRightClicked(ComputerFileEntry file, Vector2 screenPos)
        {
            if (_osOverlay == null || _fileSystem == null)
                return;

            var captured = file;
            var options = new List<OsContextMenuOption>
            {
                new("打开", () => OpenFile(captured.Id))
            };

            if (captured.Kind == ComputerFileKind.Archive && _osOverlay.IsPetSummoned)
                options.Add(new OsContextMenuOption("喂给桌宠", () => _osOverlay.FeedArchiveById(captured.Id)));

            options.Add(new OsContextMenuOption("复制 (Ctrl+C)", () => _fileSystem.SetFileClipboard(captured.Id, cut: false)));
            options.Add(new OsContextMenuOption("剪切 (Ctrl+X)", () => _fileSystem.SetFileClipboard(captured.Id, cut: true)));
            options.Add(new OsContextMenuOption("重命名 / 改后缀 (F2)", () => RequestRenameFile(captured)));
            if (!captured.IsBuiltIn)
                options.Add(new OsContextMenuOption("删除", () => _fileSystem.DeleteFileAsync(captured.Id).Forget(), isDanger: true));

            _osOverlay.ShowContextMenu(screenPos, options.ToArray());
        }

        private void OnFileShortcutRequested(ComputerFileShortcut shortcut)
        {
            if (_fileSystem == null)
                return;

            string fileId = View.SelectedFileId;
            switch (shortcut)
            {
                case ComputerFileShortcut.Copy when fileId != null:
                case ComputerFileShortcut.Cut when fileId != null:
                    _osOverlay?.HideContextMenu();
                    _fileSystem.SetFileClipboard(fileId, cut: shortcut == ComputerFileShortcut.Cut);
                    break;
                case ComputerFileShortcut.Paste when _fileSystem.CanPasteFile(_currentFolderId):
                    _osOverlay?.HideContextMenu();
                    PasteFileAsync(_currentFolderId).Forget();
                    break;
                case ComputerFileShortcut.Rename:
                    if (_fileSystem.TryGetFile(fileId, out var file))
                        RequestRenameFile(file);
                    else if (_fileSystem.TryGetFolder(View.SelectedFolderId, out var folder) && !folder.IsBuiltIn)
                        RequestRenameFolder(folder.Id, folder.Name);
                    break;
            }
        }

        private async UniTask PasteFileAsync(string folderId)
        {
            if (await _fileSystem.PasteFileAsync(folderId) == ComputerFilePasteResult.SaveFailed)
                _osOverlay?.NotifyToast("文件已粘贴，自动存档失败。请手动保存。");
        }

        private void OnFolderDragBegin(ComputerFolderEntry folder, Sprite iconSprite, PointerEventData eventData)
        {
            if (folder.IsBuiltIn)
                return;
            _osOverlay?.BeginFolderDrag(folder.Id, folder.Name, iconSprite, eventData);
        }

        private void OnFileDragBegin(ComputerFileEntry file, Sprite iconSprite, PointerEventData eventData)
        {
            _osOverlay?.BeginFileDrag(file.Id, file.Name, iconSprite, eventData, file.Kind);
        }

        private void OnItemDrag(PointerEventData eventData) => _osOverlay?.UpdateFolderDrag(eventData);
        private void OnItemDragEnd(PointerEventData eventData) => _osOverlay?.EndFolderDrag(eventData);

        private void RequestRenameFolder(string folderId, string currentName) =>
            _osOverlay?.RequestFolderRename(folderId, currentName);

        private void RequestRenameFile(ComputerFileEntry file) =>
            _osOverlay?.RequestFileRename(file, FileRenameHint);

        private void RefreshCurrentView()
        {
            if (View == null || _fileSystem == null)
                return;

            if (!string.IsNullOrEmpty(_activeFileId) && _fileSystem.TryGetFile(_activeFileId, out var file))
            {
                var crumbs = _fileSystem.BuildBreadcrumbs(file.ParentId, file.Name);
                var captured = file;
                View.ShowFileByKind(
                    crumbs,
                    captured,
                    onBreadcrumbClicked: NavigateToFolder,
                    onSaveTextClicked: text =>
                    {
                        if (_osOverlay != null)
                            _osOverlay.SaveAndCompileTextFileAsync(captured.Id, text).Forget();
                        else
                            _fileSystem.UpdateFileTextAsync(captured.Id, text).Forget();
                    },
                    onRenameRequested: () => RequestRenameFile(captured),
                    externalImageResolver: _osOverlay != null ? _osOverlay.ResolveImageSprite : null);
                return;
            }

            _activeFileId = null;
            var dirCrumbs = _fileSystem.BuildBreadcrumbs(_currentFolderId);
            var folders = _fileSystem.GetChildFolders(_currentFolderId);
            var files = _fileSystem.GetChildFiles(_currentFolderId);
            View.ShowDirectory(
                _currentFolderId,
                dirCrumbs,
                folders,
                files,
                onBreadcrumbClicked: NavigateToFolder,
                onFolderDoubleClicked: NavigateToFolder,
                onFolderRightClicked: OnFolderRightClicked,
                onFolderDragBegin: OnFolderDragBegin,
                onFolderDrag: OnItemDrag,
                onFolderDragEnd: OnItemDragEnd,
                onFileDoubleClicked: OpenFile,
                onFileRightClicked: OnFileRightClicked,
                onFileDragBegin: OnFileDragBegin,
                onFileDrag: OnItemDrag,
                onFileDragEnd: OnItemDragEnd,
                resolveFileVisualStyle: file => _osOverlay != null ? _osOverlay.ResolveFileVisualStyle(file) : default);
        }
    }
}
