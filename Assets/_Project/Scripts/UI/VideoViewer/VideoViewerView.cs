using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace DesktopGame
{
    public readonly struct GalleryVideoItem
    {
        public readonly string FileId;
        public readonly string FileName;
        public readonly string FolderName;
        public readonly string Subtitle;
        public readonly VideoClip Clip;
        public readonly string Url;
        public readonly Sprite CoverSprite;

        public GalleryVideoItem(
            string fileId,
            string fileName,
            string folderName,
            string subtitle,
            VideoClip clip,
            string url,
            Sprite coverSprite)
        {
            FileId = fileId;
            FileName = fileName;
            FolderName = folderName;
            Subtitle = subtitle;
            Clip = clip;
            Url = url;
            CoverSprite = coverSprite;
        }
    }

    /// <summary>
    /// Video library and playback within the desktop window.
    /// </summary>
    public sealed class VideoViewerView : DesktopWindowView
    {
        private sealed class TimelineScrubHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
        {
            public Action ScrubStarted;
            public Action ScrubEnded;

            public void OnPointerDown(PointerEventData eventData) => ScrubStarted?.Invoke();
            public void OnPointerUp(PointerEventData eventData) => ScrubEnded?.Invoke();
        }

        // "晴空 Aero" palette (see AeroTheme)
        private static Color CanvasBg => AeroTheme.PanelBg;
        private static Color CardBg => AeroTheme.WindowBody;
        private static Color CardHoverBg => AeroTheme.HoverBg;
        private static Color CardActiveBg => AeroTheme.SelectionBg;
        private static Color AccentRose => AeroTheme.Accent;
        private static Color PillIdleBg => AeroTheme.ButtonBottom;
        private static Color TextLight => AeroTheme.TextPrimary;
        private static Color TextMuted => AeroTheme.TextSecondary;
        private static Color SubtleDivider => AeroTheme.Divider;
        private static Color TagBg => AeroTheme.WithAlpha(AeroTheme.TextPrimary, 0.72f);

        private const float HeaderHeight = 46f;

        [SerializeField] private TMP_Text _title;
        [SerializeField] private RectTransform _viewport;
        [SerializeField] private Sprite _playIcon;
        [SerializeField] private Sprite _pauseIcon;
        [SerializeField] private Sprite _volumeIcon;
        [SerializeField] private Sprite _muteIcon;

        private readonly List<GameObject> _spawnedCards = new();

        private TMP_FontAsset _font;
        private bool _uiBuilt;
        private bool _inPlayerMode;
        private string _lastLibrarySignature;

        // Library header (no sidebar: ONLY 全部 + 指定文件夹...)
        private GameObject _libraryToolbar;
        private Button _scopeAllBtn;
        private Image _scopeAllBg;
        private TMP_Text _scopeAllLabel;
        private Button _scopeFolderBtn;
        private Image _scopeFolderBg;
        private TMP_Text _scopeFolderLabel;

        // Library pane
        private GameObject _libraryPane;
        private RectTransform _libraryGridContent;
        private TMP_Text _emptyHintText;

        // Player pane
        private GameObject _playerPane;
        private RawImage _videoSurface;
        private AspectRatioFitter _videoAspect;
        private VideoPlayer _videoPlayer;
        private AudioSource _audioSource;
        private RenderTexture _renderTexture;

        private Button _playPauseBtn;
        private TMP_Text _playPauseLabel;
        private Image _playPauseImage;
        private Button _seekBackBtn;
        private Button _seekForwardBtn;
        private Slider _timelineSlider;
        private TMP_Text _timeReadout;
        private Button _loopBtn;
        private Image _loopBtnBg;
        private TMP_Text _loopLabel;
        private Button _muteBtn;
        private TMP_Text _muteLabel;
        private Image _muteImage;
        private Slider _volumeSlider;

        private bool _isScrubbing;
        private bool _playOnPrepared;
        private bool _isLooping = true;
        private bool _isMuted;
        private float _localVolume = 0.85f;
        private float _masterVolumeGain = 1f;

        public event Action AllScopeClicked;
        public event Action PickFolderClicked;
        public event Action<string> LibraryItemClicked;
        public event Action PlaybackActionTriggered;

        public bool IsInPlayerMode => _inPlayerMode;

        public override void OnInitializeView()
        {
            base.OnInitializeView();
            EnsureVideoUi();
        }

        public void SetExternalAudioGain(float masterGain01)
        {
            _masterVolumeGain = Mathf.Clamp01(masterGain01);
            ApplyAudioVolume();
        }

        public void EnsureVideoUi()
        {
            if (_uiBuilt || _viewport == null)
                return;
            _uiBuilt = true;

            if (_title != null)
                _font = _title.font;

            var legacyPreview = _viewport.Find("PreviewImage");
            if (legacyPreview != null)
                legacyPreview.gameObject.SetActive(false);

            var vpBg = _viewport.GetComponent<Image>();
            if (vpBg != null)
                vpBg.color = CanvasBg;

            BuildHeaderBar();
            BuildLibraryPane();
            BuildPlayerPane();
        }

        public void SetScopeBar(string selectedFolderName, bool isFolderScope, int folderCount, int allCount)
        {
            EnsureVideoUi();

            if (_scopeAllBtn != null)
            {
                if (_scopeAllLabel != null)
                    _scopeAllLabel.text = $"全部 ({allCount})";
                ApplyPillState(_scopeAllBtn, _scopeAllBg, !isFolderScope);
            }

            if (_scopeFolderBtn != null)
            {
                if (_scopeFolderLabel != null)
                {
                    _scopeFolderLabel.text = isFolderScope && !string.IsNullOrEmpty(selectedFolderName)
                        ? $"指定文件夹：{selectedFolderName} ({folderCount})"
                        : "指定文件夹...";
                }
                ApplyPillState(_scopeFolderBtn, _scopeFolderBg, isFolderScope);
            }
        }

        public void SetWindowTitle(string title)
        {
            if (_title == null)
                return;

            _title.richText = false;
            _title.text = title;
        }

        public void ShowLibrary(IReadOnlyList<GalleryVideoItem> items, string emptyMessage)
        {
            EnsureVideoUi();
            PausePlayback();
            _inPlayerMode = false;

            if (_libraryToolbar != null) _libraryToolbar.SetActive(true);
            if (_libraryPane != null) _libraryPane.SetActive(true);
            if (_playerPane != null) _playerPane.SetActive(false);

            int count = items != null ? items.Count : 0;
            if (_emptyHintText != null)
            {
                _emptyHintText.gameObject.SetActive(count == 0);
                _emptyHintText.text = string.IsNullOrEmpty(emptyMessage)
                    ? "当前范围暂无视频文件，可切换「全部」或点击「指定文件夹」浏览其他目录。"
                    : emptyMessage;
            }

            string sig = BuildListSignature(items);
            if (string.Equals(_lastLibrarySignature, sig, StringComparison.Ordinal))
                return;

            _lastLibrarySignature = sig;
            ClearLibraryCards();
            if (_libraryGridContent == null)
                return;

            for (int i = 0; i < count; i++)
                SpawnVideoCard(items[i]);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_libraryGridContent);
        }

        public void ShowPlayer(GalleryVideoItem item)
        {
            EnsureVideoUi();
            _inPlayerMode = true;

            if (_libraryToolbar != null) _libraryToolbar.SetActive(false);
            if (_libraryPane != null) _libraryPane.SetActive(false);
            if (_playerPane != null) _playerPane.SetActive(true);

            _videoAspect.aspectRatio = 16f / 9f;
            EnsureRenderTexture();
            if (_videoPlayer != null)
            {
                _videoPlayer.Stop();
                _videoPlayer.targetTexture = _renderTexture;
                _videoPlayer.isLooping = _isLooping;
                _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
                if (_audioSource != null)
                    _videoPlayer.SetTargetAudioSource(0, _audioSource);

                if (item.Clip != null)
                {
                    _videoPlayer.source = VideoSource.VideoClip;
                    _videoPlayer.clip = item.Clip;
                    if (_videoAspect != null && item.Clip.height > 0)
                        _videoAspect.aspectRatio = (float)item.Clip.width / item.Clip.height;
                    StartPlayback();
                }
                else if (!string.IsNullOrWhiteSpace(item.Url))
                {
                    _videoPlayer.source = VideoSource.Url;
                    _videoPlayer.url = item.Url;
                    StartPlayback();
                }
            }

            if (_timelineSlider != null)
                _timelineSlider.SetValueWithoutNotify(0f);

            ApplyAudioVolume();
            RefreshPlaybackControlsVisual();
        }

        public void PausePlayback()
        {
            _isScrubbing = false;
            _playOnPrepared = false;
            if (_inPlayerMode && _videoPlayer != null && _videoPlayer.isPlaying)
                _videoPlayer.Pause();
            RefreshPlaybackControlsVisual();
        }

        public void StopAndRelease()
        {
            _lastLibrarySignature = null;
            _inPlayerMode = false;
            _isScrubbing = false;
            _playOnPrepared = false;
            _isLooping = true;
            _isMuted = false;
            _localVolume = 0.85f;
            _masterVolumeGain = 1f;
            if (_volumeSlider != null)
                _volumeSlider.SetValueWithoutNotify(_localVolume);

            if (_videoPlayer != null)
            {
                _videoPlayer.Stop();
                _videoPlayer.clip = null;
                _videoPlayer.url = string.Empty;
                _videoPlayer.targetTexture = null;
            }
            if (_videoSurface != null)
                _videoSurface.texture = null;

            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
            ClearLibraryCards();
        }

        public void ClearLibraryCards()
        {
            for (int i = 0; i < _spawnedCards.Count; i++)
            {
                if (_spawnedCards[i] != null)
                {
                    _spawnedCards[i].SetActive(false);
                    _spawnedCards[i].transform.SetParent(null, false);
                    Destroy(_spawnedCards[i]);
                }
            }
            _spawnedCards.Clear();
        }

        private void OnDestroy() => StopAndRelease();

        private void Update()
        {
            if (!_inPlayerMode || !_playerPane.activeInHierarchy)
                return;

            if (_videoPlayer != null)
            {
                if (_playOnPrepared && _videoPlayer.isPrepared)
                {
                    _playOnPrepared = false;
                    _videoPlayer.Play();
                }

                double dur = GetVideoDurationSeconds();
                double cur = _videoPlayer.time;

                if (!_isScrubbing && _timelineSlider != null && dur > 0.01)
                    _timelineSlider.SetValueWithoutNotify(Mathf.Clamp01((float)(cur / dur)));

                if (_timeReadout != null)
                    _timeReadout.text = $"{FormatTime(cur)} / {FormatTime(dur)}";

                if (_videoAspect != null && _videoPlayer.isPrepared && _videoPlayer.height > 0)
                    _videoAspect.aspectRatio = (float)_videoPlayer.width / _videoPlayer.height;

                RefreshPlaybackControlsVisual();
            }

            if (!IsForegroundWindow)
                return;

            var kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.spaceKey.wasPressedThisFrame)
                TogglePlayPause();
            else if (kb.leftArrowKey.wasPressedThisFrame)
                SeekRelative(-5.0);
            else if (kb.rightArrowKey.wasPressedThisFrame)
                SeekRelative(5.0);
            else if (kb.escapeKey.wasPressedThisFrame)
                Close?.onClick.Invoke();
        }

        private void TogglePlayPause()
        {
            if (_videoPlayer == null)
                return;

            PlaybackActionTriggered?.Invoke();
            if (_videoPlayer.isPlaying || _playOnPrepared)
                PausePlayback();
            else
                StartPlayback();

            RefreshPlaybackControlsVisual();
        }

        private void StartPlayback()
        {
            if (_videoPlayer.isPrepared)
                _videoPlayer.Play();
            else if (!_playOnPrepared)
            {
                _playOnPrepared = true;
                _videoPlayer.Prepare();
            }
        }

        private void SeekRelative(double deltaSeconds)
        {
            if (_videoPlayer == null)
                return;

            double dur = GetVideoDurationSeconds();
            if (dur <= 0.01)
                return;

            PlaybackActionTriggered?.Invoke();
            double next = Math.Max(0.0, Math.Min(dur - 0.05, _videoPlayer.time + deltaSeconds));
            _videoPlayer.time = next;
        }

        private void OnTimelineSliderChanged(float normalized)
        {
            if (!_isScrubbing || _videoPlayer == null)
                return;

            double dur = GetVideoDurationSeconds();
            if (dur > 0.01)
                _videoPlayer.time = Mathf.Clamp01(normalized) * dur;
        }

        private void ToggleLoop()
        {
            _isLooping = !_isLooping;
            if (_videoPlayer != null)
                _videoPlayer.isLooping = _isLooping;
            PlaybackActionTriggered?.Invoke();
            RefreshPlaybackControlsVisual();
        }

        private void ToggleMute()
        {
            _isMuted = !_isMuted;
            ApplyAudioVolume();
            PlaybackActionTriggered?.Invoke();
            RefreshPlaybackControlsVisual();
        }

        private void OnVolumeSliderChanged(float val)
        {
            _localVolume = Mathf.Clamp01(val);
            if (_localVolume > 0.001f && _isMuted)
                _isMuted = false;
            ApplyAudioVolume();
            RefreshPlaybackControlsVisual();
        }

        private void ApplyAudioVolume()
        {
            if (_audioSource == null)
                return;

            _audioSource.mute = _isMuted;
            _audioSource.volume = _isMuted ? 0f : (_localVolume * _masterVolumeGain);
        }

        private void RefreshPlaybackControlsVisual()
        {
            if (_videoPlayer != null)
            {
                bool playing = _videoPlayer.isPlaying;
                SetControlIcon(_playPauseImage, _playPauseLabel, playing ? _pauseIcon : _playIcon, playing ? "暂停" : "播放");
            }
            if (_loopLabel != null)
                _loopLabel.text = _isLooping ? "循环:开" : "循环:关";
            if (_loopBtn != null && _loopBtnBg != null)
                ApplyPillState(_loopBtn, _loopBtnBg, _isLooping);
            bool muted = _isMuted || _localVolume <= 0.001f;
            SetControlIcon(_muteImage, _muteLabel, muted ? _muteIcon : _volumeIcon, muted ? "静音" : "音量");
        }

        private double GetVideoDurationSeconds()
        {
            if (_videoPlayer == null)
                return 0.0;
            if (_videoPlayer.length > 0.01)
                return _videoPlayer.length;
            if (_videoPlayer.clip != null && _videoPlayer.clip.length > 0.01)
                return _videoPlayer.clip.length;
            return 0.0;
        }

        private void EnsureRenderTexture()
        {
            if (_renderTexture == null)
            {
                _renderTexture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32)
                {
                    name = "VideoViewer_RT"
                };
                _renderTexture.Create();
            }

            if (_videoSurface != null)
                _videoSurface.texture = _renderTexture;
        }

        private void BuildHeaderBar()
        {
            var barGo = new GameObject("Toolbar", typeof(RectTransform), typeof(Image));
            _libraryToolbar = barGo;
            barGo.transform.SetParent(_viewport, false);
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.offsetMin = new Vector2(0f, -HeaderHeight);
            barRect.offsetMax = Vector2.zero;
            barGo.GetComponent<Image>().color = AeroTheme.PanelBg;

            var dividerGo = new GameObject("BottomLine", typeof(RectTransform), typeof(Image));
            dividerGo.transform.SetParent(barGo.transform, false);
            var dRect = dividerGo.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0f, 0f);
            dRect.anchorMax = new Vector2(1f, 0f);
            dRect.pivot = new Vector2(0.5f, 0f);
            dRect.sizeDelta = new Vector2(0f, 1f);
            var dImg = dividerGo.GetComponent<Image>();
            dImg.color = SubtleDivider;
            dImg.raycastTarget = false;

            // Library Header: ONLY 全部 + 指定文件夹... tightly left-aligned!
            var libraryHeaderGroup = new GameObject("LibraryHeaderGroup", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            libraryHeaderGroup.transform.SetParent(barGo.transform, false);
            var lhRect = libraryHeaderGroup.GetComponent<RectTransform>();
            lhRect.anchorMin = Vector2.zero;
            lhRect.anchorMax = Vector2.one;
            lhRect.offsetMin = new Vector2(16f, 11f);
            lhRect.offsetMax = new Vector2(-16f, -11f);

            var lhHlg = libraryHeaderGroup.GetComponent<HorizontalLayoutGroup>();
            lhHlg.spacing = 10f;
            lhHlg.childAlignment = TextAnchor.MiddleLeft;
            lhHlg.childControlWidth = true;
            lhHlg.childControlHeight = true;
            lhHlg.childForceExpandWidth = false;
            lhHlg.childForceExpandHeight = false;

            _scopeAllBtn = CreateAutoPillButton(libraryHeaderGroup.transform, "ScopeAllBtn", "全部 (0)", 98f, AccentRose, out _scopeAllBg, out _scopeAllLabel);
            _scopeAllBtn.onClick.AddListener(() => AllScopeClicked?.Invoke());

            _scopeFolderBtn = CreateAutoPillButton(libraryHeaderGroup.transform, "ScopeFolderBtn", "指定文件夹...", 172f, PillIdleBg, out _scopeFolderBg, out _scopeFolderLabel);
            _scopeFolderBtn.onClick.AddListener(() => PickFolderClicked?.Invoke());
        }

        private void BuildLibraryPane()
        {
            _libraryPane = new GameObject("VideoLibraryPane", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            _libraryPane.transform.SetParent(_viewport, false);
            var paneRect = _libraryPane.GetComponent<RectTransform>();
            paneRect.anchorMin = Vector2.zero;
            paneRect.anchorMax = Vector2.one;
            paneRect.offsetMin = Vector2.zero;
            paneRect.offsetMax = new Vector2(0f, -HeaderHeight);
            _libraryPane.GetComponent<Image>().color = AeroTheme.PanelBg;

            var gridGo = new GameObject("GridContent", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            gridGo.transform.SetParent(_libraryPane.transform, false);
            _libraryGridContent = gridGo.GetComponent<RectTransform>();
            _libraryGridContent.anchorMin = new Vector2(0f, 1f);
            _libraryGridContent.anchorMax = new Vector2(1f, 1f);
            _libraryGridContent.pivot = new Vector2(0.5f, 1f);
            _libraryGridContent.anchoredPosition = Vector2.zero;
            _libraryGridContent.sizeDelta = Vector2.zero;

            var glg = gridGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(246f, 192f);
            glg.spacing = new Vector2(16f, 16f);
            glg.padding = new RectOffset(18, 18, 16, 20);
            glg.startCorner = GridLayoutGroup.Corner.UpperLeft;
            glg.startAxis = GridLayoutGroup.Axis.Horizontal;
            glg.childAlignment = TextAnchor.UpperLeft;
            glg.constraint = GridLayoutGroup.Constraint.Flexible;

            var csf = gridGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = _libraryPane.GetComponent<ScrollRect>();
            scroll.content = _libraryGridContent;
            scroll.viewport = paneRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            var emptyGo = new GameObject("EmptyHint", typeof(RectTransform), typeof(TextMeshProUGUI));
            emptyGo.transform.SetParent(_libraryPane.transform, false);
            var eRect = emptyGo.GetComponent<RectTransform>();
            eRect.anchorMin = new Vector2(0.1f, 0.35f);
            eRect.anchorMax = new Vector2(0.9f, 0.65f);
            eRect.offsetMin = Vector2.zero;
            eRect.offsetMax = Vector2.zero;
            _emptyHintText = emptyGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_emptyHintText, 16f, TextMuted, TextAlignmentOptions.Center);
            _emptyHintText.textWrappingMode = TextWrappingModes.Normal;
            _emptyHintText.raycastTarget = false;
            emptyGo.SetActive(false);
        }

        private void BuildPlayerPane()
        {
            _playerPane = new GameObject("VideoPlayerPane", typeof(RectTransform));
            _playerPane.transform.SetParent(_viewport, false);
            StretchFill(_playerPane.GetComponent<RectTransform>());

            var stageGo = new GameObject("VideoStage", typeof(RectTransform), typeof(Image), typeof(Button), typeof(RectMask2D));
            stageGo.transform.SetParent(_playerPane.transform, false);
            var sRect = stageGo.GetComponent<RectTransform>();
            sRect.anchorMin = Vector2.zero;
            sRect.anchorMax = Vector2.one;
            sRect.offsetMin = new Vector2(0f, 82f);
            sRect.offsetMax = Vector2.zero;
            stageGo.GetComponent<Image>().color = AeroTheme.MediaStage;

            var stageBtn = stageGo.GetComponent<Button>();
            stageBtn.transition = Selectable.Transition.None;
            stageBtn.onClick.AddListener(TogglePlayPause);

            var surfaceGo = new GameObject("VideoSurface", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            surfaceGo.transform.SetParent(stageGo.transform, false);
            StretchFill(surfaceGo.GetComponent<RectTransform>());
            _videoSurface = surfaceGo.GetComponent<RawImage>();
            _videoSurface.raycastTarget = false;

            _videoAspect = surfaceGo.GetComponent<AspectRatioFitter>();
            _videoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _videoAspect.aspectRatio = 16f / 9f;

            // The window container is disabled when minimized. Keep the paused decoder alive.
            var playback = new GameObject("Playback", typeof(VideoPlayer), typeof(AudioSource));
            playback.transform.SetParent(transform, false);
            _audioSource = playback.GetComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;

            _videoPlayer = playback.GetComponent<VideoPlayer>();
            _videoPlayer.playOnAwake = false;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _videoPlayer.SetTargetAudioSource(0, _audioSource);

            var deckGo = new GameObject("ControlDeck", typeof(RectTransform), typeof(Image));
            deckGo.transform.SetParent(_playerPane.transform, false);
            var deckRect = deckGo.GetComponent<RectTransform>();
            deckRect.anchorMin = new Vector2(0f, 0f);
            deckRect.anchorMax = new Vector2(1f, 0f);
            deckRect.pivot = new Vector2(0.5f, 0f);
            deckRect.sizeDelta = new Vector2(0f, 82f);
            deckGo.GetComponent<Image>().color = AeroTheme.PanelBg;
            var deckLine = new GameObject("TopLine", typeof(RectTransform), typeof(Image));
            deckLine.transform.SetParent(deckGo.transform, false);
            var dlRect = deckLine.GetComponent<RectTransform>();
            dlRect.anchorMin = new Vector2(0f, 1f);
            dlRect.anchorMax = new Vector2(1f, 1f);
            dlRect.pivot = new Vector2(0.5f, 1f);
            dlRect.sizeDelta = new Vector2(0f, 1f);
            var dlImg = deckLine.GetComponent<Image>();
            dlImg.color = SubtleDivider;
            dlImg.raycastTarget = false;

            _timelineSlider = BuildMinimalSlider(deckGo.transform, "TimelineSlider", AccentRose, out var tlRect);
            tlRect.anchorMin = new Vector2(0f, 1f);
            tlRect.anchorMax = new Vector2(1f, 1f);
            tlRect.pivot = new Vector2(0.5f, 1f);
            tlRect.anchoredPosition = new Vector2(0f, -8f);
            tlRect.sizeDelta = new Vector2(-28f, 18f);
            _timelineSlider.minValue = 0f;
            _timelineSlider.maxValue = 1f;
            _timelineSlider.onValueChanged.AddListener(OnTimelineSliderChanged);

            var scrub = _timelineSlider.gameObject.AddComponent<TimelineScrubHandler>();
            scrub.ScrubStarted = () => _isScrubbing = true;
            scrub.ScrubEnded = () =>
            {
                if (_videoPlayer != null)
                {
                    double dur = GetVideoDurationSeconds();
                    if (dur > 0.01)
                        _videoPlayer.time = Mathf.Clamp01(_timelineSlider.value) * dur;
                }
                _isScrubbing = false;
            };

            var controlsGo = new GameObject("TransportRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            controlsGo.transform.SetParent(deckGo.transform, false);
            var cRect = controlsGo.GetComponent<RectTransform>();
            cRect.anchorMin = new Vector2(0f, 0f);
            cRect.anchorMax = new Vector2(1f, 1f);
            cRect.offsetMin = new Vector2(14f, 14f);
            cRect.offsetMax = new Vector2(-14f, -32f);

            var hlg = controlsGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _playPauseBtn = CreateAutoPillButton(controlsGo.transform, "PlayPauseBtn", "", 52f, AccentRose, out _, out _playPauseLabel);
            _playPauseImage = CreateControlIcon(_playPauseBtn.transform, Color.white);
            _playPauseBtn.onClick.AddListener(TogglePlayPause);

            _seekBackBtn = CreateAutoPillButton(controlsGo.transform, "SeekBackBtn", "-5s", 46f, PillIdleBg, out _, out _);
            _seekBackBtn.onClick.AddListener(() => SeekRelative(-5.0));

            _seekForwardBtn = CreateAutoPillButton(controlsGo.transform, "SeekFwdBtn", "+5s", 46f, PillIdleBg, out _, out _);
            _seekForwardBtn.onClick.AddListener(() => SeekRelative(5.0));

            var timeGo = new GameObject("TimeReadout", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            timeGo.transform.SetParent(controlsGo.transform, false);
            var tLe = timeGo.GetComponent<LayoutElement>();
            tLe.preferredWidth = 104f;
            tLe.minWidth = 104f;
            tLe.preferredHeight = 32f;
            _timeReadout = timeGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_timeReadout, 13.5f, TextMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _timeReadout.text = "00:00 / 00:00";
            _timeReadout.raycastTarget = false;

            var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(controlsGo.transform, false);
            spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;

            _loopBtn = CreateAutoPillButton(controlsGo.transform, "LoopBtn", "循环:开", 72f, AccentRose, out _loopBtnBg, out _loopLabel);
            _loopBtn.onClick.AddListener(ToggleLoop);

            _muteBtn = CreateAutoPillButton(controlsGo.transform, "MuteBtn", "", 54f, PillIdleBg, out _, out _muteLabel);
            _muteImage = CreateControlIcon(_muteBtn.transform, TextLight);
            _muteBtn.onClick.AddListener(ToggleMute);

            var volWrap = new GameObject("VolumeWrap", typeof(RectTransform), typeof(LayoutElement));
            volWrap.transform.SetParent(controlsGo.transform, false);
            var vLe = volWrap.GetComponent<LayoutElement>();
            vLe.preferredWidth = 94f;
            vLe.minWidth = 94f;
            vLe.preferredHeight = 20f;

            _volumeSlider = BuildMinimalSlider(volWrap.transform, "VolumeSlider", AeroTheme.Accent, out var volRect);
            volRect.anchorMin = new Vector2(0f, 0.5f);
            volRect.anchorMax = new Vector2(1f, 0.5f);
            volRect.pivot = new Vector2(0.5f, 0.5f);
            volRect.sizeDelta = new Vector2(0f, 16f);
            _volumeSlider.minValue = 0f;
            _volumeSlider.maxValue = 1f;
            _volumeSlider.SetValueWithoutNotify(_localVolume);
            _volumeSlider.onValueChanged.AddListener(OnVolumeSliderChanged);
            RefreshPlaybackControlsVisual();

            _playerPane.SetActive(false);
        }

        private void SpawnVideoCard(GalleryVideoItem item)
        {
            var cardGo = new GameObject($"VideoCard_{item.FileId}", typeof(RectTransform), typeof(Image), typeof(Button));
            cardGo.transform.SetParent(_libraryGridContent, false);

            var bgImg = cardGo.GetComponent<Image>();
            bgImg.color = Color.white;

            var btn = cardGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.colors = new ColorBlock
            {
                normalColor = CardBg,
                highlightedColor = CardHoverBg,
                pressedColor = CardActiveBg,
                selectedColor = CardBg,
                disabledColor = CardBg,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            string capturedId = item.FileId;
            btn.onClick.AddListener(() => LibraryItemClicked?.Invoke(capturedId));

            var thumbFrame = new GameObject("CoverFrame", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            thumbFrame.transform.SetParent(cardGo.transform, false);
            var tfRect = thumbFrame.GetComponent<RectTransform>();
            tfRect.anchorMin = Vector2.zero;
            tfRect.anchorMax = Vector2.one;
            tfRect.offsetMin = new Vector2(8f, 54f);
            tfRect.offsetMax = new Vector2(-8f, -8f);
            var tfImg = thumbFrame.GetComponent<Image>();
            tfImg.color = AeroTheme.MediaStage;
            tfImg.raycastTarget = false;

            if (item.CoverSprite != null)
            {
                var coverGo = new GameObject("Cover", typeof(RectTransform), typeof(Image));
                coverGo.transform.SetParent(thumbFrame.transform, false);
                StretchFill(coverGo.GetComponent<RectTransform>());
                var cImg = coverGo.GetComponent<Image>();
                cImg.sprite = item.CoverSprite;
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;
            }

            if (_playIcon != null)
                CreateControlIcon(thumbFrame.transform, Color.white).sprite = _playIcon;

            CreateCornerTag(thumbFrame.transform, "FolderTag", string.IsNullOrEmpty(item.FolderName) ? "电脑" : item.FolderName, isLeft: true, isTop: true, 64f);
            string durText = item.Clip != null && item.Clip.length > 0.01 ? FormatTime(item.Clip.length) : "URL";
            CreateCornerTag(thumbFrame.transform, "DurationTag", durText, isLeft: false, isTop: false, 50f);

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(cardGo.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 0f);
            tRect.anchorMax = new Vector2(1f, 0f);
            tRect.pivot = new Vector2(0.5f, 0f);
            tRect.anchoredPosition = new Vector2(0f, 26f);
            tRect.sizeDelta = new Vector2(-16f, 24f);
            var tTmp = titleGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tTmp, 14.5f, TextLight, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            tTmp.text = item.FileName ?? string.Empty;
            tTmp.raycastTarget = false;

            var subGo = new GameObject("Subtitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            subGo.transform.SetParent(cardGo.transform, false);
            var sRect = subGo.GetComponent<RectTransform>();
            sRect.anchorMin = new Vector2(0f, 0f);
            sRect.anchorMax = new Vector2(1f, 0f);
            sRect.pivot = new Vector2(0.5f, 0f);
            sRect.anchoredPosition = new Vector2(0f, 6f);
            sRect.sizeDelta = new Vector2(-16f, 19f);
            var sTmp = subGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(sTmp, 12f, TextMuted, TextAlignmentOptions.MidlineLeft);
            sTmp.text = string.IsNullOrWhiteSpace(item.Subtitle) ? "点击播放视频" : item.Subtitle;
            sTmp.raycastTarget = false;

            _spawnedCards.Add(cardGo);
        }

        private void CreateCornerTag(Transform parent, string name, string text, bool isLeft, bool isTop, float width)
        {
            var tagGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            tagGo.transform.SetParent(parent, false);
            var r = tagGo.GetComponent<RectTransform>();
            r.anchorMin = new Vector2(isLeft ? 0f : 1f, isTop ? 1f : 0f);
            r.anchorMax = new Vector2(isLeft ? 0f : 1f, isTop ? 1f : 0f);
            r.pivot = new Vector2(isLeft ? 0f : 1f, isTop ? 1f : 0f);
            r.anchoredPosition = new Vector2(isLeft ? 6f : -6f, isTop ? -6f : 6f);
            r.sizeDelta = new Vector2(width, 20f);
            var img = tagGo.GetComponent<Image>();
            img.color = TagBg;
            img.raycastTarget = false;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(tagGo.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tmp, 11f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            tmp.text = text;
            tmp.raycastTarget = false;
        }

        private Slider BuildMinimalSlider(Transform parent, string name, Color fillColor, out RectTransform sliderRect)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            sliderRect = go.GetComponent<RectTransform>();

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(go.transform, false);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(0f, 0.35f);
            bgRect.anchorMax = new Vector2(1f, 0.65f);
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = AeroTheme.Divider;

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            var faRect = fillArea.GetComponent<RectTransform>();
            faRect.anchorMin = new Vector2(0f, 0.35f);
            faRect.anchorMax = new Vector2(1f, 0.65f);
            faRect.offsetMin = Vector2.zero;
            faRect.offsetMax = Vector2.zero;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(fillArea.transform, false);
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.color = fillColor;

            var handleArea = new GameObject("HandleSlideArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            StretchFill(handleArea.GetComponent<RectTransform>());

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleArea.transform, false);
            var hRect = handleGo.GetComponent<RectTransform>();
            hRect.anchorMin = hRect.anchorMax = new Vector2(0.5f, 0.5f);
            hRect.sizeDelta = new Vector2(8f, 13f);
            var hImg = handleGo.GetComponent<Image>();
            hImg.color = AeroTheme.Accent;

            var slider = go.GetComponent<Slider>();
            slider.fillRect = fillRect;
            slider.handleRect = hRect;
            slider.targetGraphic = hImg;
            slider.direction = Slider.Direction.LeftToRight;
            return slider;
        }

        private Button CreateAutoPillButton(Transform parent, string name, string label, float width, Color bgColor, out Image bgImage, out TMP_Text labelTmp)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            le.preferredHeight = 32f;

            bgImage = go.GetComponent<Image>();
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var tRect = txtGo.GetComponent<RectTransform>();
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.offsetMin = new Vector2(8f, 0f);
            tRect.offsetMax = new Vector2(-8f, 0f);
            labelTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelTmp, 13.5f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
            labelTmp.text = label;
            labelTmp.raycastTarget = false;
            ApplyPillState(btn, bgImage, bgColor == AccentRose);

            return btn;
        }

        private static Image CreateControlIcon(Transform parent, Color tint)
        {
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icon.layer = parent.gameObject.layer;
            var rect = (RectTransform)icon.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(18f, 18f);
            var image = icon.GetComponent<Image>();
            image.color = tint;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static void SetControlIcon(Image image, TMP_Text label, Sprite sprite, string fallbackLabel)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
            label.text = sprite == null ? fallbackLabel : string.Empty;
        }

        private static void ApplyPillState(Button btn, Image bg, bool active)
        {
            if (btn == null)
                return;
            AeroTheme.StyleButton(btn, active);
        }

        private static string BuildListSignature(IReadOnlyList<GalleryVideoItem> items)
        {
            var sb = new StringBuilder();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(items[i].FileId).Append(':')
                      .Append(items[i].FileName).Append(':')
                      .Append(items[i].FolderName).Append(';');
                }
            }
            return sb.ToString();
        }

        private static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                return "00:00";
            int total = Mathf.FloorToInt((float)seconds);
            int mins = total / 60;
            int secs = total % 60;
            return $"{mins:00}:{secs:00}";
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
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.richText = false;
        }

        private static void StretchFill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
