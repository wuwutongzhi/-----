using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WWAudio;

namespace DesktopGame
{
    internal sealed class DesktopInteractionController
    {
        private const string FileRenameHint = "提示：修改后缀名（如 .txt / .story / .img）会改变文件的打开与呈现方式；改回原后缀可无损恢复。";

        private readonly ComputerFileSystemStore _fileSystem;
        private readonly DesktopOsOverlayHost _osOverlay;
        private readonly DesktopAppLauncher _launcher;
        private readonly IAudioService _audio;
        private DesktopView _view;

        public DesktopInteractionController(ComputerFileSystemStore fileSystem, DesktopOsOverlayHost osOverlay,
            DesktopAppLauncher launcher, IAudioService audio)
        {
            _fileSystem = fileSystem;
            _osOverlay = osOverlay;
            _launcher = launcher;
            _audio = audio;
        }

        public void Attach(DesktopView view)
        {
            _view = view;
            if (_fileSystem == null)
                return;

            _fileSystem.Changed += RefreshDesktopItems;
            RefreshDesktopItems();
        }

        public void Detach()
        {
            if (_fileSystem != null)
                _fileSystem.Changed -= RefreshDesktopItems;
            if (_view != null)
                _view.ClearDesktopItems();
            _view = null;
        }

        public void OnStartButtonClicked()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            _view?.ToggleMenu();
        }

        public void OnDesktopBackgroundLeftClicked()
        {
            _view.CloseMenu();
            _osOverlay?.HideContextMenu();
        }

        public void OnDesktopBackgroundRightClicked(Vector2 screenPos)
        {
            _view.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            var (col, row, maxCols, maxRows) = _view.ScreenPointToDesktopGridCell(screenPos);
            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("新建文件夹", () =>
                    _fileSystem.CreateFolderOnDesktopAsync(col, row, maxCols, maxRows).Forget()),
                new OsContextMenuOption("新建文本文档 (.txt)", () =>
                    _fileSystem.CreateTextFileOnDesktopAsync(col, row, maxCols, maxRows).Forget()));
        }

        public void OnBuiltInIconRightClicked(Button builtInButton, Vector2 screenPos)
        {
            _view.CloseMenu();
            if (_osOverlay == null || builtInButton == null || !builtInButton.IsInteractable())
                return;

            var open = new OsContextMenuOption("打开", builtInButton.onClick.Invoke);
            if (builtInButton == _view.Pet && _fileSystem != null &&
                _fileSystem.TryGetFile(ComputerFileSystemStore.PetGuideFileId, out var guide) &&
                guide.Kind == ComputerFileKind.Text)
            {
                _osOverlay.ShowContextMenu(screenPos, open,
                    new OsContextMenuOption("投喂与配方", () => _launcher.OpenTextEditor(guide.Id)));
                return;
            }

            _osOverlay.ShowContextMenu(screenPos, open);
        }

        private void RefreshDesktopItems()
        {
            if (_view == null || _fileSystem == null)
                return;

            var desktopFolders = _fileSystem.GetDesktopFolders();
            var desktopFiles = _fileSystem.GetDesktopFiles();
            _view.PopulateDesktopItems(
                desktopFolders,
                desktopFiles,
                _osOverlay != null ? _osOverlay.FolderSprite : null,
                _osOverlay != null ? _osOverlay.FileSprite : null,
                onFolderDoubleClicked: _launcher.OpenComputerAtFolder,
                onFolderRightClicked: OnDesktopFolderRightClicked,
                onFolderDragBegin: OnDesktopFolderDragBegin,
                onFileDoubleClicked: _launcher.OpenComputerAtFile,
                onFileRightClicked: OnDesktopFileRightClicked,
                onFileDragBegin: OnDesktopFileDragBegin,
                onItemDrag: OnDesktopItemDrag,
                onItemDragEnd: OnDesktopItemDragEnd,
                resolveFileVisualStyle: file => _osOverlay != null ? _osOverlay.ResolveFileVisualStyle(file) : default);
        }

        private void OnDesktopFolderRightClicked(ComputerFolderEntry folder, Vector2 screenPos)
        {
            _view.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            var capturedFolder = folder;
            string folderId = folder.Id;
            string folderName = folder.Name;
            _osOverlay.ShowContextMenu(
                screenPos,
                new OsContextMenuOption("打开", () => _launcher.OpenComputerAtFolder(folderId)),
                new OsContextMenuOption("打包为压缩包 (.zip)", () => _osOverlay.PackFolder(capturedFolder, screenPos)),
                new OsContextMenuOption("重命名", () => _osOverlay.RequestFolderRename(folderId, folderName)),
                new OsContextMenuOption("删除", () => _fileSystem.DeleteFolderAsync(folderId).Forget(), isDanger: true));
        }

        private void OnDesktopFileRightClicked(ComputerFileEntry file, Vector2 screenPos)
        {
            _view.CloseMenu();
            if (_osOverlay == null || _fileSystem == null)
                return;

            var captured = file;
            var options = new List<OsContextMenuOption>
            {
                new("打开", () => _launcher.OpenComputerAtFile(captured.Id))
            };

            if (captured.Kind == ComputerFileKind.Archive && _osOverlay.IsPetSummoned)
                options.Add(new OsContextMenuOption("喂给桌宠", () => _osOverlay.FeedArchiveById(captured.Id)));

            options.Add(new OsContextMenuOption("重命名 / 改后缀", () => RequestRenameDesktopFile(captured)));
            if (!captured.IsBuiltIn)
                options.Add(new OsContextMenuOption("删除", () => _fileSystem.DeleteFileAsync(captured.Id).Forget(), isDanger: true));

            _osOverlay.ShowContextMenu(screenPos, options.ToArray());
        }

        private void RequestRenameDesktopFile(ComputerFileEntry file) =>
            _osOverlay?.RequestFileRename(file, FileRenameHint);

        private void OnDesktopFolderDragBegin(ComputerFolderEntry folder, Sprite iconSprite, PointerEventData eventData)
        {
            _view.CloseMenu();
            _osOverlay?.BeginFolderDrag(folder.Id, folder.Name, iconSprite, eventData);
        }

        private void OnDesktopFileDragBegin(ComputerFileEntry file, Sprite iconSprite, PointerEventData eventData)
        {
            _view.CloseMenu();
            _osOverlay?.BeginFileDrag(file.Id, file.Name, iconSprite, eventData, file.Kind);
        }

        private void OnDesktopItemDrag(PointerEventData eventData) => _osOverlay?.UpdateFolderDrag(eventData);
        private void OnDesktopItemDragEnd(PointerEventData eventData) => _osOverlay?.EndFolderDrag(eventData);
    }
}
