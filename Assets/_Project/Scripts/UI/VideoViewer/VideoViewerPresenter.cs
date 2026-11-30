using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/VideoViewer")]
    public sealed class VideoViewerPresenter : DesktopWindowPresenter<VideoViewerView>,
        IConfigurable<MediaWindowRequest>, IMediaWindowPresenter
    {
        private const string LibraryTitle = "视频库";

        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private DesktopMediaWindowService _mediaWindows;

        private readonly List<GalleryVideoItem> _currentItems = new();
        private MediaWindowRequest _request;
        private Vector2 _initialWindowOffset;
        private string _selectedFolderId;
        private bool _isFolderScope;
        private bool _showingLibrary;
        private bool _invalidFile;

        public string CurrentTitle { get; private set; } = LibraryTitle;
        public event Action<string> TitleChanged;

        private bool IsPlaybackWindow => !string.IsNullOrEmpty(_request.FileId);

        public void Configure(MediaWindowRequest request) => _request = request;
        public void SetInitialWindowOffset(Vector2 offset) => _initialWindowOffset = offset;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.RectTransform.anchoredPosition += _initialWindowOffset;
            View.EnsureVideoUi();
            _fileSystem.Changed += OnFileSystemChanged;

            if (IsPlaybackWindow)
            {
                View.PlaybackActionTriggered += OnPlaybackActionTriggered;
                if (WindowAudio != null)
                    WindowAudio.TrackSettingsChanged += OnAudioTrackSettingsChanged;
                SyncExternalAudioVolume();

                if (TryGetPlaybackFile(out var file))
                {
                    SetTitle(file.Name);
                    View.ShowPlayer(CreateItem(file));
                }
                else
                {
                    _invalidFile = true;
                }
                return;
            }

            _showingLibrary = true;
            View.AllScopeClicked += OnAllScopeClicked;
            View.PickFolderClicked += OnPickFolderClicked;
            View.LibraryItemClicked += OnLibraryItemClicked;

            _selectedFolderId = _request.FolderId;
            _isFolderScope = !string.IsNullOrEmpty(_selectedFolderId);
            SetTitle(LibraryTitle);
            RefreshLibrary();
        }

        protected override void OnAfterShow()
        {
            base.OnAfterShow();
            if (_invalidFile)
                Hide();
        }

        protected override void Minimize()
        {
            if (IsPlaybackWindow)
                View?.PausePlayback();
            base.Minimize();
        }

        protected override void OnAfterHide()
        {
            _showingLibrary = false;
            _fileSystem.Changed -= OnFileSystemChanged;
            if (IsPlaybackWindow && WindowAudio != null)
                WindowAudio.TrackSettingsChanged -= OnAudioTrackSettingsChanged;

            if (View != null)
            {
                View.AllScopeClicked -= OnAllScopeClicked;
                View.PickFolderClicked -= OnPickFolderClicked;
                View.LibraryItemClicked -= OnLibraryItemClicked;
                View.PlaybackActionTriggered -= OnPlaybackActionTriggered;
                View.StopAndRelease();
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
            RefreshLibrary();
        }

        private void OnPickFolderClicked()
        {
            string initial = string.IsNullOrEmpty(_selectedFolderId)
                ? ComputerFileSystemStore.DownloadsId
                : _selectedFolderId;

            _osOverlay.ShowFolderPicker("选择视频文件夹", initial, folderId =>
            {
                if (!_showingLibrary)
                    return;

                _selectedFolderId = folderId;
                _isFolderScope = true;
                RefreshLibrary();
            });
        }

        private void OnLibraryItemClicked(string fileId)
        {
            if (string.IsNullOrEmpty(fileId))
                return;

            _mediaWindows.OpenVideo(fileId, _isFolderScope ? _selectedFolderId : null);
        }

        private void OnFileSystemChanged()
        {
            if (!IsPlaybackWindow)
            {
                RefreshLibrary();
                return;
            }

            if (TryGetPlaybackFile(out var file))
                SetTitle(file.Name);
            else
                Hide();
        }

        private bool TryGetPlaybackFile(out ComputerFileEntry file) =>
            _fileSystem.TryGetFile(_request.FileId, out file) && file.Kind == ComputerFileKind.Video;

        private void SetTitle(string title)
        {
            View.SetWindowTitle(title);
            if (CurrentTitle == title)
                return;

            CurrentTitle = title;
            TitleChanged?.Invoke(title);
        }

        private void OnPlaybackActionTriggered() => WindowAudio?.Play(DesktopAudioKeys.UiClick);
        private void OnAudioTrackSettingsChanged(AudioTrack _) => SyncExternalAudioVolume();

        private void SyncExternalAudioVolume()
        {
            if (WindowAudio == null)
                return;

            float gain = WindowAudio.IsTrackMuted(AudioTrack.Master) ? 0f : WindowAudio.GetTrackVolume(AudioTrack.Master);
            View.SetExternalAudioGain(gain);
        }

        private void RefreshLibrary()
        {
            bool hasValidFolder = !string.IsNullOrEmpty(_selectedFolderId) && _fileSystem.FolderExists(_selectedFolderId);
            if (!hasValidFolder)
            {
                _selectedFolderId = null;
                _isFolderScope = false;
            }

            var allFiles = _fileSystem.GetFilesByKind(ComputerFileKind.Video);
            var folderFiles = hasValidFolder
                ? _fileSystem.GetFilesByKind(ComputerFileKind.Video, _selectedFolderId)
                : allFiles;
            string folderDisplay = hasValidFolder ? _fileSystem.GetFolderDisplayName(_selectedFolderId) : string.Empty;
            View.SetScopeBar(folderDisplay, _isFolderScope, folderFiles.Count, allFiles.Count);

            _currentItems.Clear();
            foreach (var file in _isFolderScope ? folderFiles : allFiles)
                _currentItems.Add(CreateItem(file));

            string emptyMessage = _isFolderScope
                ? $"「{folderDisplay}」目录下暂无视频，可点击「全部」或「指定文件夹」切换。"
                : "暂无可播放的视频文件（在文件夹中发现 .mp4 文件后将自动收录于此）。";
            View.ShowLibrary(_currentItems, emptyMessage);
        }

        private GalleryVideoItem CreateItem(ComputerFileEntry file)
        {
            bool hasMedia = _osOverlay.TryResolveVideo(file.VideoKey, out var media);
            Sprite cover = hasMedia && media.CoverSprite != null
                ? media.CoverSprite
                : _osOverlay.ResolveImageSprite(file.ImageKey);
            string subtitle = !string.IsNullOrWhiteSpace(file.Subtitle)
                ? file.Subtitle
                : (hasMedia ? media.DefaultCaption : string.Empty);

            return new GalleryVideoItem(
                file.Id,
                file.Name,
                _fileSystem.GetFolderDisplayName(file.ParentId),
                subtitle,
                hasMedia ? media.Clip : null,
                hasMedia ? media.Url : string.Empty,
                cover);
        }
    }
}
