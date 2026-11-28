using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/VideoViewer")]
    public sealed class VideoViewerPresenter : DesktopWindowPresenter<VideoViewerView>
    {
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;

        private readonly List<GalleryVideoItem> _currentItems = new();
        private string _activeFileId;
        private string _selectedFolderId;
        private bool _isFolderScope;
        private bool _inPlayerMode;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.SetTheme(WindowTheme);
            View.EnsureVideoUi();
            SyncExternalAudioVolume();

            View.BackToLibraryClicked += OnBackToLibraryClicked;
            View.AllScopeClicked += OnAllScopeClicked;
            View.PickFolderClicked += OnPickFolderClicked;
            View.PrevVideoClicked += OnPrevVideoClicked;
            View.NextVideoClicked += OnNextVideoClicked;
            View.LibraryItemClicked += OnLibraryItemClicked;
            View.PlaybackActionTriggered += OnPlaybackActionTriggered;

            if (WindowAudio != null)
                WindowAudio.TrackSettingsChanged += OnAudioTrackSettingsChanged;
            if (_fileSystem != null)
                _fileSystem.Changed += OnFileSystemChanged;
        }

        protected override void Minimize()
        {
            View?.PausePlayback();
            base.Minimize();
        }

        protected override void OnAfterHide()
        {
            if (WindowAudio != null)
                WindowAudio.TrackSettingsChanged -= OnAudioTrackSettingsChanged;
            if (_fileSystem != null)
                _fileSystem.Changed -= OnFileSystemChanged;

            if (View != null)
            {
                View.BackToLibraryClicked -= OnBackToLibraryClicked;
                View.AllScopeClicked -= OnAllScopeClicked;
                View.PickFolderClicked -= OnPickFolderClicked;
                View.PrevVideoClicked -= OnPrevVideoClicked;
                View.NextVideoClicked -= OnNextVideoClicked;
                View.LibraryItemClicked -= OnLibraryItemClicked;
                View.PlaybackActionTriggered -= OnPlaybackActionTriggered;
                View.StopAndRelease();
            }

            _currentItems.Clear();
            _activeFileId = null;
            _selectedFolderId = null;
            _isFolderScope = false;
            _inPlayerMode = false;
            base.OnAfterHide();
        }

        public void OpenLibrary(string optionalFolderId = null)
        {
            if (View == null)
                return;

            _selectedFolderId = optionalFolderId;
            _isFolderScope = !string.IsNullOrEmpty(optionalFolderId);
            _inPlayerMode = false;
            RefreshPresentation();
            Focus();
        }

        public void OpenFile(string fileId)
        {
            if (View == null || _fileSystem == null || !_fileSystem.TryGetFile(fileId, out var file))
                return;
            if (file.Kind != ComputerFileKind.Video)
                return;

            _activeFileId = file.Id;
            _selectedFolderId = file.ParentId;
            _isFolderScope = false;
            _inPlayerMode = true;
            RefreshPresentation();
            Focus();
        }

        private void OnBackToLibraryClicked()
        {
            if (!_inPlayerMode)
                return;
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            _inPlayerMode = false;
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
                : ComputerFileSystemStore.DownloadsId;

            _osOverlay.ShowFolderPicker(
                "选择视频文件夹",
                initial,
                folderId =>
                {
                    _selectedFolderId = folderId;
                    _isFolderScope = true;
                    _inPlayerMode = false;
                    RefreshPresentation();
                });
        }

        private void OnLibraryItemClicked(string fileId)
        {
            if (string.IsNullOrEmpty(fileId))
                return;

            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            _activeFileId = fileId;
            _inPlayerMode = true;
            RefreshPresentation();
        }

        private void OnPrevVideoClicked() => StepActiveVideo(-1);
        private void OnNextVideoClicked() => StepActiveVideo(1);

        private void StepActiveVideo(int delta)
        {
            if (_currentItems.Count <= 1)
                return;

            int idx = FindActiveIndex();
            if (idx < 0) idx = 0;
            int next = (idx + delta + _currentItems.Count) % _currentItems.Count;
            _activeFileId = _currentItems[next].FileId;
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
            View.ShowPlayer(_currentItems[next], next, _currentItems.Count);
        }

        private void OnPlaybackActionTriggered()
        {
            WindowAudio?.Play(DesktopAudioKeys.UiClick);
        }

        private void OnAudioTrackSettingsChanged(AudioTrack _) => SyncExternalAudioVolume();

        private void SyncExternalAudioVolume()
        {
            if (View == null || WindowAudio == null)
                return;

            float gain = WindowAudio.IsTrackMuted(AudioTrack.Master) ? 0f : WindowAudio.GetTrackVolume(AudioTrack.Master);
            View.SetExternalAudioGain(gain);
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

            if (_inPlayerMode && !string.IsNullOrEmpty(_activeFileId))
            {
                if (!_fileSystem.TryGetFile(_activeFileId, out var latest) || latest.Kind != ComputerFileKind.Video)
                {
                    _activeFileId = null;
                    _inPlayerMode = false;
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

            var allFiles = _fileSystem.GetFilesByKind(ComputerFileKind.Video);
            var folderFiles = hasValidFolder
                ? _fileSystem.GetFilesByKind(ComputerFileKind.Video, _selectedFolderId)
                : allFiles;

            string folderDisplay = hasValidFolder ? _fileSystem.GetFolderDisplayName(_selectedFolderId) : string.Empty;
            View.SetScopeBar(folderDisplay, _isFolderScope, folderFiles.Count, allFiles.Count);

            var activeSource = _isFolderScope ? folderFiles : allFiles;
            _currentItems.Clear();
            for (int i = 0; i < activeSource.Count; i++)
            {
                var f = activeSource[i];
                MediaVideoEntry media = default;
                bool hasMedia = _osOverlay != null && _osOverlay.TryResolveVideo(f.VideoKey, out media);
                Sprite cover = hasMedia && media.CoverSprite != null
                    ? media.CoverSprite
                    : (_osOverlay != null ? _osOverlay.ResolveImageSprite(f.ImageKey) : null);
                string subtitle = !string.IsNullOrWhiteSpace(f.Subtitle)
                    ? f.Subtitle
                    : (hasMedia ? media.DefaultCaption : string.Empty);

                _currentItems.Add(new GalleryVideoItem(
                    f.Id,
                    f.Name,
                    _fileSystem.GetFolderDisplayName(f.ParentId),
                    subtitle,
                    hasMedia ? media.Clip : null,
                    hasMedia ? media.Url : string.Empty,
                    cover));
            }

            if (_inPlayerMode)
            {
                int idx = FindActiveIndex();
                if (idx >= 0)
                {
                    View.ShowPlayer(_currentItems[idx], idx, _currentItems.Count);
                    return;
                }

                _inPlayerMode = false;
            }

            string emptyMsg = _isFolderScope
                ? $"「{folderDisplay}」目录下暂无视频，可点击「全部」或「指定文件夹」切换。"
                : "暂无可播放的视频文件（在文件夹中发现 .mp4 文件后将自动收录于此）。";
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
