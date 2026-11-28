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
    /// Clean, sidebar-free DreamOS-inspired Video Library + Video Player window.
    /// Library header shows ONLY tightly left-aligned "全部" and "指定文件夹..." buttons;
    /// Player mode provides Prev/Next video switching, timeline scrubbing, seek ±5s, loop, and volume control.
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

        private static readonly Color HeaderBg = new(0.102f, 0.125f, 0.169f, 1f);
        private static readonly Color CanvasBg = new(0.063f, 0.082f, 0.114f, 1f);
        private static readonly Color CardBg = new(0.102f, 0.129f, 0.173f, 1f);
        private static readonly Color CardHoverBg = new(0.145f, 0.184f, 0.247f, 1f);
        private static readonly Color CardActiveBg = new(0.215f, 0.195f, 0.305f, 1f);
        private static readonly Color AccentRose = new(0.765f, 0.255f, 0.385f, 1f);
        private static readonly Color AccentRoseHover = new(0.840f, 0.340f, 0.460f, 1f);
        private static readonly Color PillIdleBg = new(0.145f, 0.180f, 0.239f, 1f);
        private static readonly Color PillHoverBg = new(0.196f, 0.243f, 0.318f, 1f);
        private static readonly Color TextLight = new(0.945f, 0.965f, 0.990f, 1f);
        private static readonly Color TextMuted = new(0.600f, 0.675f, 0.770f, 1f);
        private static readonly Color SubtleDivider = new(1f, 1f, 1f, 0.06f);
        private static readonly Color TagBg = new(0.05f, 0.07f, 0.11f, 0.85f);

        private const float HeaderHeight = 56f;

        [SerializeField] private TMP_Text _title;
        [SerializeField] private RectTransform _viewport;

        private readonly List<GameObject> _spawnedCards = new();

        private DesktopThemeConfig _theme;
        private TMP_FontAsset _font;
        private bool _uiBuilt;
        private bool _inPlayerMode;
        private string _lastLibrarySignature;

        // Library header (no sidebar: ONLY 全部 + 指定文件夹...)
        private GameObject _libraryHeaderGroup;
        private Button _scopeAllBtn;
        private Image _scopeAllBg;
        private TMP_Text _scopeAllLabel;
        private Button _scopeFolderBtn;
        private Image _scopeFolderBg;
        private TMP_Text _scopeFolderLabel;

        // Player header
        private GameObject _playerHeaderGroup;
        private Button _backToLibraryBtn;
        private TMP_Text _playerHeaderTitle;
        private TMP_Text _playerHeaderSubtitle;
        private TMP_Text _playerCounterText;
        private Button _prevVideoBtn;
        private Button _nextVideoBtn;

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
        private Button _seekBackBtn;
        private Button _seekForwardBtn;
        private Slider _timelineSlider;
        private TMP_Text _timeReadout;
        private Button _loopBtn;
        private Image _loopBtnBg;
        private TMP_Text _loopLabel;
        private Button _muteBtn;
        private TMP_Text _muteLabel;
        private Slider _volumeSlider;

        private bool _isScrubbing;
        private bool _isLooping = true;
        private bool _isMuted;
        private float _localVolume = 0.85f;
        private float _masterVolumeGain = 1f;

        public event Action BackToLibraryClicked;
        public event Action AllScopeClicked;
        public event Action PickFolderClicked;
        public event Action PrevVideoClicked;
        public event Action NextVideoClicked;
        public event Action<string> LibraryItemClicked;
        public event Action PlaybackActionTriggered;

        public bool IsInPlayerMode => _inPlayerMode;

        public override void OnInitializeView()
        {
            base.OnInitializeView();
            EnsureVideoUi();
        }

        public void SetTheme(DesktopThemeConfig theme) => _theme = theme;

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

        public void ShowLibrary(IReadOnlyList<GalleryVideoItem> items, string activeFileId, string emptyMessage)
        {
            EnsureVideoUi();
            PausePlayback();
            _inPlayerMode = false;

            if (_title != null)
                _title.text = "视频播放器";
            if (_libraryHeaderGroup != null) _libraryHeaderGroup.SetActive(true);
            if (_playerHeaderGroup != null) _playerHeaderGroup.SetActive(false);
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

            string sig = BuildListSignature(items, activeFileId);
            if (string.Equals(_lastLibrarySignature, sig, StringComparison.Ordinal))
                return;

            _lastLibrarySignature = sig;
            ClearLibraryCards();
            if (_libraryGridContent == null)
                return;

            for (int i = 0; i < count; i++)
                SpawnVideoCard(items[i], string.Equals(items[i].FileId, activeFileId, StringComparison.Ordinal));

            LayoutRebuilder.ForceRebuildLayoutImmediate(_libraryGridContent);
        }

        public void ShowPlayer(GalleryVideoItem item, int indexInList, int totalCount)
        {
            EnsureVideoUi();
            _inPlayerMode = true;

            if (_title != null)
                _title.text = string.IsNullOrEmpty(item.FileName) ? "视频播放器" : item.FileName;
            if (_libraryHeaderGroup != null) _libraryHeaderGroup.SetActive(false);
            if (_playerHeaderGroup != null) _playerHeaderGroup.SetActive(true);
            if (_libraryPane != null) _libraryPane.SetActive(false);
            if (_playerPane != null) _playerPane.SetActive(true);

            if (_playerHeaderTitle != null)
                _playerHeaderTitle.text = item.FileName ?? string.Empty;
            if (_playerHeaderSubtitle != null)
            {
                string folder = string.IsNullOrEmpty(item.FolderName) ? "我的电脑" : item.FolderName;
                _playerHeaderSubtitle.text = string.IsNullOrWhiteSpace(item.Subtitle)
                    ? $"目录：{folder}  ·  空格播放/暂停 · 方向键快进退"
                    : $"{folder}  ·  {item.Subtitle}";
            }

            bool canNav = totalCount > 1;
            if (_prevVideoBtn != null) _prevVideoBtn.interactable = canNav;
            if (_nextVideoBtn != null) _nextVideoBtn.interactable = canNav;
            if (_playerCounterText != null)
                _playerCounterText.text = totalCount > 0 ? $"{indexInList + 1} / {totalCount}" : "0 / 0";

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
                    _videoPlayer.time = 0;
                    _videoPlayer.Play();
                }
                else if (!string.IsNullOrWhiteSpace(item.Url))
                {
                    _videoPlayer.source = VideoSource.Url;
                    _videoPlayer.url = item.Url;
                    _videoPlayer.time = 0;
                    _videoPlayer.Play();
                }
            }

            if (_timelineSlider != null)
                _timelineSlider.SetValueWithoutNotify(0f);

            ApplyAudioVolume();
            RefreshPlaybackControlsVisual();
        }

        public void PausePlayback()
        {
            if (_videoPlayer != null && _videoPlayer.isPlaying)
                _videoPlayer.Pause();
            RefreshPlaybackControlsVisual();
        }

        public void StopAndRelease()
        {
            _lastLibrarySignature = null;
            if (_videoPlayer != null)
            {
                _videoPlayer.Stop();
                _videoPlayer.clip = null;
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
            if (!_inPlayerMode || !gameObject.activeInHierarchy)
                return;

            if (_videoPlayer != null)
            {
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
                BackToLibraryClicked?.Invoke();
        }

        private void TogglePlayPause()
        {
            if (_videoPlayer == null)
                return;

            PlaybackActionTriggered?.Invoke();
            if (_videoPlayer.isPlaying)
                _videoPlayer.Pause();
            else
                _videoPlayer.Play();

            RefreshPlaybackControlsVisual();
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
            if (_playPauseLabel != null && _videoPlayer != null)
                _playPauseLabel.text = _videoPlayer.isPlaying ? "❚❚" : "▶";
            if (_loopLabel != null)
                _loopLabel.text = _isLooping ? "循环:开" : "循环:关";
            if (_loopBtn != null && _loopBtnBg != null)
                ApplyPillState(_loopBtn, _loopBtnBg, _isLooping);
            if (_muteLabel != null)
                _muteLabel.text = (_isMuted || _localVolume <= 0.001f) ? "静音" : "音量";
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
            var barGo = new GameObject("DreamHeaderBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(_viewport, false);
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.offsetMin = new Vector2(0f, -HeaderHeight);
            barRect.offsetMax = Vector2.zero;
            barGo.GetComponent<Image>().color = HeaderBg;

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
            _libraryHeaderGroup = new GameObject("LibraryHeaderGroup", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            _libraryHeaderGroup.transform.SetParent(barGo.transform, false);
            var lhRect = _libraryHeaderGroup.GetComponent<RectTransform>();
            lhRect.anchorMin = Vector2.zero;
            lhRect.anchorMax = Vector2.one;
            lhRect.offsetMin = new Vector2(16f, 11f);
            lhRect.offsetMax = new Vector2(-16f, -11f);

            var lhHlg = _libraryHeaderGroup.GetComponent<HorizontalLayoutGroup>();
            lhHlg.spacing = 10f;
            lhHlg.childAlignment = TextAnchor.MiddleLeft;
            lhHlg.childControlWidth = true;
            lhHlg.childControlHeight = true;
            lhHlg.childForceExpandWidth = false;
            lhHlg.childForceExpandHeight = false;

            _scopeAllBtn = CreateAutoPillButton(_libraryHeaderGroup.transform, "ScopeAllBtn", "全部 (0)", 98f, AccentRose, out _scopeAllBg, out _scopeAllLabel);
            _scopeAllBtn.onClick.AddListener(() => AllScopeClicked?.Invoke());

            _scopeFolderBtn = CreateAutoPillButton(_libraryHeaderGroup.transform, "ScopeFolderBtn", "指定文件夹...", 172f, PillIdleBg, out _scopeFolderBg, out _scopeFolderLabel);
            _scopeFolderBtn.onClick.AddListener(() => PickFolderClicked?.Invoke());

            // Player header: Back + Two-line title/subtitle + Prev/Next video controls
            _playerHeaderGroup = new GameObject("PlayerHeaderGroup", typeof(RectTransform));
            _playerHeaderGroup.transform.SetParent(barGo.transform, false);
            StretchFill(_playerHeaderGroup.GetComponent<RectTransform>());

            _backToLibraryBtn = CreateFixedPillButton(_playerHeaderGroup.transform, "BackBtn", "◀ 视频库", new Vector2(14f, 0f), new Vector2(88f, 32f), PillIdleBg, out _, out _);
            _backToLibraryBtn.onClick.AddListener(() => BackToLibraryClicked?.Invoke());

            var titleGo = new GameObject("VideoTitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(_playerHeaderGroup.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 0.5f);
            tRect.anchorMax = new Vector2(0.70f, 1f);
            tRect.offsetMin = new Vector2(114f, 0f);
            tRect.offsetMax = new Vector2(-8f, -5f);
            _playerHeaderTitle = titleGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_playerHeaderTitle, 17f, TextLight, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _playerHeaderTitle.raycastTarget = false;

            var subGo = new GameObject("VideoSubtitle", typeof(RectTransform), typeof(TextMeshProUGUI));
            subGo.transform.SetParent(_playerHeaderGroup.transform, false);
            var sRect = subGo.GetComponent<RectTransform>();
            sRect.anchorMin = new Vector2(0f, 0f);
            sRect.anchorMax = new Vector2(0.70f, 0.5f);
            sRect.offsetMin = new Vector2(114f, 5f);
            sRect.offsetMax = new Vector2(-8f, 0f);
            _playerHeaderSubtitle = subGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_playerHeaderSubtitle, 12.5f, TextMuted, TextAlignmentOptions.MidlineLeft);
            _playerHeaderSubtitle.raycastTarget = false;

            var rightGroup = new GameObject("PlayerRightNav", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            rightGroup.transform.SetParent(_playerHeaderGroup.transform, false);
            var rRect = rightGroup.GetComponent<RectTransform>();
            rRect.anchorMin = new Vector2(0.70f, 0f);
            rRect.anchorMax = new Vector2(1f, 1f);
            rRect.offsetMin = new Vector2(0f, 12f);
            rRect.offsetMax = new Vector2(-14f, -12f);

            var rHlg = rightGroup.GetComponent<HorizontalLayoutGroup>();
            rHlg.spacing = 6f;
            rHlg.childAlignment = TextAnchor.MiddleRight;
            rHlg.childControlWidth = true;
            rHlg.childControlHeight = true;
            rHlg.childForceExpandWidth = false;
            rHlg.childForceExpandHeight = false;

            _prevVideoBtn = CreateAutoPillButton(rightGroup.transform, "PrevVideoBtn", "<", 34f, PillIdleBg, out _, out _);
            _prevVideoBtn.onClick.AddListener(() => PrevVideoClicked?.Invoke());

            var cntGo = new GameObject("Counter", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            cntGo.transform.SetParent(rightGroup.transform, false);
            var cntLe = cntGo.GetComponent<LayoutElement>();
            cntLe.preferredWidth = 52f;
            cntLe.minWidth = 52f;
            cntLe.preferredHeight = 32f;
            _playerCounterText = cntGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_playerCounterText, 13.5f, TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            _playerCounterText.raycastTarget = false;

            _nextVideoBtn = CreateAutoPillButton(rightGroup.transform, "NextVideoBtn", ">", 34f, PillIdleBg, out _, out _);
            _nextVideoBtn.onClick.AddListener(() => NextVideoClicked?.Invoke());

            _playerHeaderGroup.SetActive(false);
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
            _libraryPane.GetComponent<Image>().color = CanvasBg;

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
            var paneRect = _playerPane.GetComponent<RectTransform>();
            paneRect.anchorMin = Vector2.zero;
            paneRect.anchorMax = Vector2.one;
            paneRect.offsetMin = Vector2.zero;
            paneRect.offsetMax = new Vector2(0f, -HeaderHeight);

            var stageGo = new GameObject("VideoStage", typeof(RectTransform), typeof(Image), typeof(Button), typeof(RectMask2D));
            stageGo.transform.SetParent(_playerPane.transform, false);
            var sRect = stageGo.GetComponent<RectTransform>();
            sRect.anchorMin = Vector2.zero;
            sRect.anchorMax = Vector2.one;
            sRect.offsetMin = new Vector2(0f, 82f);
            sRect.offsetMax = Vector2.zero;
            stageGo.GetComponent<Image>().color = Color.black;

            var stageBtn = stageGo.GetComponent<Button>();
            stageBtn.transition = Selectable.Transition.None;
            stageBtn.onClick.AddListener(TogglePlayPause);

            var surfaceGo = new GameObject("VideoSurface", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter), typeof(VideoPlayer), typeof(AudioSource));
            surfaceGo.transform.SetParent(stageGo.transform, false);
            StretchFill(surfaceGo.GetComponent<RectTransform>());
            _videoSurface = surfaceGo.GetComponent<RawImage>();
            _videoSurface.raycastTarget = false;

            _videoAspect = surfaceGo.GetComponent<AspectRatioFitter>();
            _videoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _videoAspect.aspectRatio = 16f / 9f;

            _audioSource = surfaceGo.GetComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;

            _videoPlayer = surfaceGo.GetComponent<VideoPlayer>();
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
            deckGo.GetComponent<Image>().color = HeaderBg;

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

            _playPauseBtn = CreateAutoPillButton(controlsGo.transform, "PlayPauseBtn", "▶", 44f, AccentRose, out _, out _playPauseLabel);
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

            _muteBtn = CreateAutoPillButton(controlsGo.transform, "MuteBtn", "音量", 54f, PillIdleBg, out _, out _muteLabel);
            _muteBtn.onClick.AddListener(ToggleMute);

            var volWrap = new GameObject("VolumeWrap", typeof(RectTransform), typeof(LayoutElement));
            volWrap.transform.SetParent(controlsGo.transform, false);
            var vLe = volWrap.GetComponent<LayoutElement>();
            vLe.preferredWidth = 94f;
            vLe.minWidth = 94f;
            vLe.preferredHeight = 20f;

            _volumeSlider = BuildMinimalSlider(volWrap.transform, "VolumeSlider", new Color(0.28f, 0.62f, 0.94f, 1f), out var volRect);
            volRect.anchorMin = new Vector2(0f, 0.5f);
            volRect.anchorMax = new Vector2(1f, 0.5f);
            volRect.pivot = new Vector2(0.5f, 0.5f);
            volRect.sizeDelta = new Vector2(0f, 16f);
            _volumeSlider.minValue = 0f;
            _volumeSlider.maxValue = 1f;
            _volumeSlider.SetValueWithoutNotify(_localVolume);
            _volumeSlider.onValueChanged.AddListener(OnVolumeSliderChanged);

            _playerPane.SetActive(false);
        }

        private void SpawnVideoCard(GalleryVideoItem item, bool isActive)
        {
            var cardGo = new GameObject($"VideoCard_{item.FileId}", typeof(RectTransform), typeof(Image), typeof(Button));
            cardGo.transform.SetParent(_libraryGridContent, false);

            var bgImg = cardGo.GetComponent<Image>();
            Color baseCol = isActive ? CardActiveBg : CardBg;
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImg, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImg.color = Color.white;

            var btn = cardGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.colors = new ColorBlock
            {
                normalColor = baseCol,
                highlightedColor = isActive ? CardActiveBg : CardHoverBg,
                pressedColor = CardActiveBg,
                selectedColor = CardHoverBg,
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
            tfImg.color = new Color(0.04f, 0.055f, 0.082f, 1f);
            tfImg.raycastTarget = false;

            if (item.CoverSprite != null)
            {
                var coverGo = new GameObject("Cover", typeof(RectTransform), typeof(Image));
                coverGo.transform.SetParent(thumbFrame.transform, false);
                StretchFill(coverGo.GetComponent<RectTransform>());
                var cImg = coverGo.GetComponent<Image>();
                cImg.sprite = item.CoverSprite;
                cImg.preserveAspect = true;
                cImg.color = new Color(0.90f, 0.90f, 0.94f, 1f);
                cImg.raycastTarget = false;
            }

            var playBadge = new GameObject("PlayBadge", typeof(RectTransform), typeof(Image));
            playBadge.transform.SetParent(thumbFrame.transform, false);
            var pbRect = playBadge.GetComponent<RectTransform>();
            pbRect.anchorMin = new Vector2(0.5f, 0.5f);
            pbRect.anchorMax = new Vector2(0.5f, 0.5f);
            pbRect.sizeDelta = new Vector2(44f, 34f);
            var pbImg = playBadge.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(pbImg, new Color(0.765f, 0.255f, 0.385f, 0.92f), _theme.ButtonCornerMultiplier);
            else
                pbImg.color = new Color(0.765f, 0.255f, 0.385f, 0.92f);
            pbImg.raycastTarget = false;

            var playGlyph = new GameObject("Glyph", typeof(RectTransform), typeof(TextMeshProUGUI));
            playGlyph.transform.SetParent(playBadge.transform, false);
            StretchFill(playGlyph.GetComponent<RectTransform>());
            var pgTmp = playGlyph.GetComponent<TextMeshProUGUI>();
            ApplyFont(pgTmp, 16f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            pgTmp.text = "▶";
            pgTmp.raycastTarget = false;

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
            if (_theme != null)
                _theme.ApplyRoundedFill(img, TagBg, _theme.BadgeCornerMultiplier);
            else
                img.color = TagBg;
            img.raycastTarget = false;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(tagGo.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(tmp, 11.5f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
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
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImg, new Color(0.22f, 0.27f, 0.34f, 1f), _theme.BadgeCornerMultiplier);
            else
                bgImg.color = new Color(0.22f, 0.27f, 0.34f, 1f);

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
            if (_theme != null)
                _theme.ApplyRoundedFill(fillImg, fillColor, _theme.BadgeCornerMultiplier);
            else
                fillImg.color = fillColor;

            var handleArea = new GameObject("HandleSlideArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            StretchFill(handleArea.GetComponent<RectTransform>());

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleArea.transform, false);
            var hRect = handleGo.GetComponent<RectTransform>();
            hRect.sizeDelta = new Vector2(14f, 14f);
            var hImg = handleGo.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(hImg, Color.white, _theme.BadgeCornerMultiplier);
            else
                hImg.color = Color.white;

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
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImage, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImage.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            ApplyPillState(btn, bgImage, bgColor == AccentRose);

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

            return btn;
        }

        private Button CreateFixedPillButton(Transform parent, string name, string label, Vector2 anchoredPos, Vector2 size, Color bgColor, out Image bgImage, out TMP_Text labelTmp)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = new Vector2(0f, 0.5f);
            r.anchorMax = new Vector2(0f, 0.5f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = anchoredPos;
            r.sizeDelta = size;

            bgImage = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImage, Color.white, _theme.ButtonCornerMultiplier);
            else
                bgImage.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            ApplyPillState(btn, bgImage, bgColor == AccentRose);

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            StretchFill(txtGo.GetComponent<RectTransform>());
            labelTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelTmp, 13.5f, TextLight, TextAlignmentOptions.Center, FontStyles.Bold);
            labelTmp.text = label;
            labelTmp.raycastTarget = false;

            return btn;
        }

        private static void ApplyPillState(Button btn, Image bg, bool active)
        {
            if (btn == null)
                return;

            btn.colors = new ColorBlock
            {
                normalColor = active ? AccentRose : PillIdleBg,
                highlightedColor = active ? AccentRoseHover : PillHoverBg,
                pressedColor = AccentRose,
                selectedColor = active ? AccentRoseHover : PillHoverBg,
                disabledColor = new Color(0.12f, 0.14f, 0.18f, 0.45f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            if (bg != null)
                bg.color = Color.white;
        }

        private static string BuildListSignature(IReadOnlyList<GalleryVideoItem> items, string activeId)
        {
            var sb = new StringBuilder();
            sb.Append(activeId ?? string.Empty).Append('|');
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
