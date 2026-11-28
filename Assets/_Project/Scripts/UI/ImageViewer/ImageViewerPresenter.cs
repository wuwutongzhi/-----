using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/ImageViewer")]
    public sealed class ImageViewerPresenter : DesktopWindowPresenter<ImageViewerView>
    {
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;

        private readonly List<GalleryImageItem> _currentItems = new();
        private string _activeFileId;
        private string _selectedFolderId;
        private bool _isFolderScope;
        private bool _inViewerMode;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.SetTheme(WindowTheme);
            View.EnsureGalleryUi();

            View.BackToLibraryClicked += OnBackToLibraryClicked;
            View.AllScopeClicked += OnAllScopeClicked;
            View.PickFolderClicked += OnPickFolderClicked;
            View.PrevClicked += OnPrevClicked;
            View.NextClicked += OnNextClicked;
            View.LibraryItemClicked += OnLibraryItemClicked;

            if (_fileSystem != null)
                _fileSystem.Changed += OnFileSystemChanged;
        }

        protected override void OnAfterHide()
        {
            if (_fileSystem != null)
                _fileSystem.Changed -= OnFileSystemChanged;

            if (View != null)
            {
                View.BackToLibraryClicked -= OnBackToLibraryClicked;
                View.AllScopeClicked -= OnAllScopeClicked;
                View.PickFolderClicked -= OnPickFolderClicked;
                View.PrevClicked -= OnPrevClicked;
                View.NextClicked -= OnNextClicked;
                View.LibraryItemClicked -= OnLibraryItemClicked;
                View.ClearDynamicItems();
            }

            _currentItems.Clear();
            _activeFileId = null;
            _selectedFolderId = null;
            _isFolderScope = false;
            _inViewerMode = false;
            base.OnAfterHide();
        }

        public void OpenLibrary(string optionalFolderId = null)
        {
            if (View == null)
                return;

            _selectedFolderId = optionalFolderId;
            _isFolderScope = !string.IsNullOrEmpty(optionalFolderId);
            _inViewerMode = false;
            RefreshPresentation();
            Focus();
        }

        public void OpenFile(string fileId)
        {
            if (View == null || _fileSystem == null || !_fileSystem.TryGetFile(fileId, out var file))
                return;
            if (file.Kind != ComputerFileKind.Image)
                return;

            _activeFileId = file.Id;
            _selectedFolderId = file.ParentId;
            _isFolderScope = !string.IsNullOrEmpty(_selectedFolderId);
            _inViewerMode = true;
            RefreshPresentation();
            Focus();
        }

        private void OnBackToLibraryClicked()
        {
            if (!_inViewerMode)
                return;
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            _inViewerMode = false;
            RefreshPresentation();
        }

        private void OnAllScopeClicked()
        {
            if (!_isFolderScope)
                return;

            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            _isFolderScope = false;
            RefreshPresentation();
        }

        private void OnPickFolderClicked()
        {
            if (_osOverlay == null)
                return;

            string initial = !string.IsNullOrEmpty(_selectedFolderId)
                ? _selectedFolderId
                : ComputerFileSystemStore.DocumentsId;

            _osOverlay.ShowFolderPicker(
                "选择图片文件夹",
                initial,
                folderId =>
                {
                    _selectedFolderId = folderId;
                    _isFolderScope = true;
                    _inViewerMode = false;
                    RefreshPresentation();
                });
        }

        private void OnLibraryItemClicked(string fileId)
        {
            if (string.IsNullOrEmpty(fileId))
                return;

            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            _activeFileId = fileId;
            _inViewerMode = true;
            RefreshPresentation();
        }

        private void OnPrevClicked() => StepActiveImage(-1);
        private void OnNextClicked() => StepActiveImage(1);

        private void StepActiveImage(int delta)
        {
            if (_currentItems.Count <= 1)
                return;

            int idx = FindActiveIndex();
            if (idx < 0) idx = 0;
            int next = (idx + delta + _currentItems.Count) % _currentItems.Count;
            _activeFileId = _currentItems[next].FileId;
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            View.ShowViewer(_currentItems, next);
        }

        private void OnFileSystemChanged()
        {
            if (View == null || _fileSystem == null)
                return;

            if (!string.IsNullOrEmpty(_selectedFolderId) && !_fileSystem.FolderExists(_selectedFolderId))
            {
                _selectedFolderId = null;
                _isFolderScope = false;
            }

            if (_inViewerMode && !string.IsNullOrEmpty(_activeFileId))
            {
                if (!_fileSystem.TryGetFile(_activeFileId, out var latest) || latest.Kind != ComputerFileKind.Image)
                {
                    _activeFileId = null;
                    _inViewerMode = false;
                }
            }

            RefreshPresentation();
        }

        private void RefreshPresentation()
        {
            if (View == null || _fileSystem == null)
                return;

            bool hasValidFolder = !string.IsNullOrEmpty(_selectedFolderId) && _fileSystem.FolderExists(_selectedFolderId);
            if (!hasValidFolder)
                _isFolderScope = false;

            var allFiles = _fileSystem.GetFilesByKind(ComputerFileKind.Image);
            var folderFiles = hasValidFolder
                ? _fileSystem.GetFilesByKind(ComputerFileKind.Image, _selectedFolderId)
                : allFiles;

            string folderDisplay = hasValidFolder ? _fileSystem.GetFolderDisplayName(_selectedFolderId) : string.Empty;
            View.SetScopeBar(folderDisplay, _isFolderScope, folderFiles.Count, allFiles.Count);

            var activeSource = _isFolderScope ? folderFiles : allFiles;
            _currentItems.Clear();
            for (int i = 0; i < activeSource.Count; i++)
            {
                var f = activeSource[i];
                Sprite sprite = _osOverlay != null ? _osOverlay.ResolveImageSprite(f.ImageKey) : null;
                string dirName = _fileSystem.GetFolderDisplayName(f.ParentId);
                _currentItems.Add(new GalleryImageItem(f.Id, f.Name, dirName, f.Subtitle, sprite));
            }

            if (_inViewerMode)
            {
                int idx = FindActiveIndex();
                if (idx >= 0)
                {
                    View.ShowViewer(_currentItems, idx);
                    return;
                }

                _inViewerMode = false;
            }

            string emptyMsg = _isFolderScope
                ? $"「{folderDisplay}」目录下暂无图片，可点击「全部」或「指定文件夹」切换。"
                : "暂无可查看的图片文件（可尝试修改隐藏/损坏文件的后缀名为 .img）。";
            View.ShowLibrary(_currentItems, _activeFileId, emptyMsg);
        }

        private int FindActiveIndex()
        {
            if (string.IsNullOrEmpty(_activeFileId))
                return -1;
            for (int i = 0; i < _currentItems.Count; i++)
            {
                if (string.Equals(_currentItems[i].FileId, _activeFileId, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }
    }
}
