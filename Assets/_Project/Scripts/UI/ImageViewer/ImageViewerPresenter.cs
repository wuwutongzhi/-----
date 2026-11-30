using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/ImageViewer")]
    public sealed class ImageViewerPresenter : DesktopWindowPresenter<ImageViewerView>, IConfigurable<MediaWindowRequest>, IMediaWindowPresenter
    {
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private DesktopMediaWindowService _mediaWindows;

        private readonly List<GalleryImageItem> _currentItems = new();
        private MediaWindowRequest _request;
        private Vector2 _initialWindowOffset;
        private string _activeFileId;
        private string _selectedFolderId;
        private bool _isFolderScope;

        private bool IsPreview => !string.IsNullOrEmpty(_request.FileId);

        public string CurrentTitle { get; private set; } = "图库";
        public event Action<string> TitleChanged;

        public void Configure(MediaWindowRequest request) => _request = request;

        public void SetInitialWindowOffset(Vector2 offset) => _initialWindowOffset = offset;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.RectTransform.anchoredPosition += _initialWindowOffset;
            View.EnsureGalleryUi();
            _activeFileId = _request.FileId;
            _selectedFolderId = _request.FolderId;
            _isFolderScope = !string.IsNullOrEmpty(_selectedFolderId);

            if (IsPreview)
            {
                View.PreviewCloseRequested += OnCloseButtonClicked;
                View.PrevClicked += OnPrevClicked;
                View.NextClicked += OnNextClicked;
            }
            else
            {
                View.AllScopeClicked += OnAllScopeClicked;
                View.PickFolderClicked += OnPickFolderClicked;
                View.LibraryItemClicked += OnLibraryItemClicked;
            }

            _fileSystem.Changed += RefreshPresentation;
            RefreshPresentation();
        }

        protected override void OnAfterHide()
        {
            _fileSystem.Changed -= RefreshPresentation;

            if (View != null)
            {
                View.PreviewCloseRequested -= OnCloseButtonClicked;
                View.AllScopeClicked -= OnAllScopeClicked;
                View.PickFolderClicked -= OnPickFolderClicked;
                View.PrevClicked -= OnPrevClicked;
                View.NextClicked -= OnNextClicked;
                View.LibraryItemClicked -= OnLibraryItemClicked;
                View.ClearDynamicItems();
            }

            _currentItems.Clear();
            base.OnAfterHide();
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
            string initial = !string.IsNullOrEmpty(_selectedFolderId)
                ? _selectedFolderId
                : ComputerFileSystemStore.DocumentsId;

            _osOverlay.ShowFolderPicker(
                "选择图片文件夹",
                initial,
                folderId =>
                {
                    if (View == null)
                        return;

                    _selectedFolderId = folderId;
                    _isFolderScope = true;
                    RefreshPresentation();
                });
        }

        private void OnLibraryItemClicked(string fileId)
        {
            if (string.IsNullOrEmpty(fileId))
                return;

            _mediaWindows.OpenImage(fileId, _isFolderScope ? _selectedFolderId : null);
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
            ShowImage(next);
        }

        private void ShowImage(int index)
        {
            View.ShowViewer(_currentItems, index);
            string title = _currentItems[index].FileName;
            if (!string.Equals(CurrentTitle, title, StringComparison.Ordinal))
            {
                CurrentTitle = title;
                TitleChanged?.Invoke(title);
            }
        }

        private void RefreshPresentation()
        {
            if (View == null)
                return;

            if (IsPreview)
            {
                if (!_fileSystem.TryGetFile(_activeFileId, out var file) || file.Kind != ComputerFileKind.Image)
                {
                    Hide();
                    return;
                }

                if (_isFolderScope)
                    _selectedFolderId = file.ParentId;
            }

            bool hasValidFolder = !string.IsNullOrEmpty(_selectedFolderId) && _fileSystem.FolderExists(_selectedFolderId);
            if (!hasValidFolder)
            {
                _selectedFolderId = null;
                _isFolderScope = false;
            }

            var activeSource = _fileSystem.GetFilesByKind(ComputerFileKind.Image, _isFolderScope ? _selectedFolderId : null);
            _currentItems.Clear();
            for (int i = 0; i < activeSource.Count; i++)
            {
                var f = activeSource[i];
                Sprite sprite = _osOverlay.ResolveImageSprite(f.ImageKey);
                string dirName = _fileSystem.GetFolderDisplayName(f.ParentId);
                _currentItems.Add(new GalleryImageItem(f.Id, f.Name, dirName, sprite));
            }

            if (IsPreview)
            {
                int idx = FindActiveIndex();
                if (idx >= 0)
                    ShowImage(idx);
                else
                    Hide();
                return;
            }

            string folderDisplay = hasValidFolder ? _fileSystem.GetFolderDisplayName(_selectedFolderId) : string.Empty;
            int allCount = _isFolderScope ? _fileSystem.GetFilesByKind(ComputerFileKind.Image).Count : activeSource.Count;
            View.SetScopeBar(folderDisplay, _isFolderScope, activeSource.Count, allCount);
            string emptyMsg = _isFolderScope
                ? $"「{folderDisplay}」目录下暂无图片，可点击「全部」或「指定文件夹」切换。"
                : "暂无可查看的图片文件（可尝试修改隐藏/损坏文件的后缀名为 .img）。";
            View.ShowLibrary(_currentItems, emptyMsg);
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
