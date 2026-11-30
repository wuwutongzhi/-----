using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class StageView : DesktopWindowView
    {
        [SerializeField] private StageViewportInput _viewport;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private TMP_Text _playingLabel;
        [SerializeField] private Button _fullscreen;
        [SerializeField] private Image _fullscreenIcon;
        [SerializeField] private Sprite _enterFullscreen;
        [SerializeField] private Sprite _exitFullscreen;
        [SerializeField] private Button _toggleClipList;
        [SerializeField] private Button _playAllClips;
        [SerializeField] private TMP_Text _playAllLabel;
        [SerializeField] private Button _resetView;

        [Header("ZZZ Animation Clip Drawer")]
        [SerializeField] private GameObject _clipDrawer;
        [SerializeField] private RectTransform _clipListContent;
        [SerializeField] private Button _clipItemTemplate;

        private readonly List<Button> _spawnedClipButtons = new();
        private readonly List<Image> _spawnedClipBackgrounds = new();

        private bool _isFullscreen;
        private Vector2 _savedAnchorMin;
        private Vector2 _savedAnchorMax;
        private Vector2 _savedSizeDelta;
        private Vector2 _savedAnchoredPos;
        private Vector2 _savedPivot;
        private Vector2 _lastViewportPixelSize;

        public StageViewportInput Viewport => _viewport;
        public Button Fullscreen => _fullscreen;
        public Button ToggleClipList => _toggleClipList;
        public Button PlayAllClips => _playAllClips;
        public Button ResetView => _resetView;
        public bool IsFullscreen => _isFullscreen;
        public bool IsClipDrawerVisible => _clipDrawer != null && _clipDrawer.activeSelf;

        public event Action EscapePressed;
        public event Action ViewportResized;
        public event Action<float> FrameTick;

        public void SetTexture(Texture texture)
        {
            if (_viewport != null)
                _viewport.texture = texture;
        }

        public void UpdateStatus(float distance, float lightYaw, float lightPitch)
        {
            if (_statusText != null)
            {
                string fsHint = _isFullscreen ? "  ·  ESC 退出全屏" : "";
                _statusText.text =
                    $"左键旋转视角  ·  滚轮缩放 ({distance:F2}m)  ·  Shift+左键平移  ·  右键调光 ({lightYaw:F0}° / {lightPitch:F0}°){fsHint}";
            }
        }

        public void SetPlayingInfo(string info)
        {
            if (_playingLabel != null)
                _playingLabel.text = info;
        }

        public void SetPlayAllState(bool playingAll)
        {
            if (_playAllLabel != null)
                _playAllLabel.text = playingAll ? "停止依次演绎" : "依次演绎全部 ZZZ 动作";
        }

        public void SetClipDrawerVisible(bool visible)
        {
            if (_clipDrawer != null)
                _clipDrawer.SetActive(visible);
        }

        public void SetFullscreen(bool fullscreen)
        {
            if (_isFullscreen == fullscreen)
                return;

            var rt = RectTransform;
            var draggable = GetComponentInChildren<UIDraggable>(true);

            if (fullscreen)
            {
                _savedAnchorMin = rt.anchorMin;
                _savedAnchorMax = rt.anchorMax;
                _savedSizeDelta = rt.sizeDelta;
                _savedAnchoredPos = rt.anchoredPosition;
                _savedPivot = rt.pivot;

                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                if (draggable != null)
                    draggable.enabled = false;
            }
            else
            {
                rt.anchorMin = _savedAnchorMin;
                rt.anchorMax = _savedAnchorMax;
                rt.pivot = _savedPivot;
                rt.sizeDelta = _savedSizeDelta;
                rt.anchoredPosition = _savedAnchoredPos;
                if (draggable != null)
                    draggable.enabled = true;
            }

            _isFullscreen = fullscreen;
            if (_fullscreenIcon != null)
                _fullscreenIcon.sprite = fullscreen ? _exitFullscreen : _enterFullscreen;

            Canvas.ForceUpdateCanvases();
        }

        public void BuildClipList(IReadOnlyList<string> labels, Action<int> onItemClicked)
        {
            ClearClipList();
            if (_clipItemTemplate == null || _clipListContent == null)
                return;

            _clipItemTemplate.gameObject.SetActive(false);

            for (int i = 0; i < labels.Count; i++)
            {
                int index = i;
                var btn = Instantiate(_clipItemTemplate, _clipListContent);
                btn.name = "ClipItem_" + index;
                btn.gameObject.SetActive(true);

                var txt = btn.GetComponentInChildren<TMP_Text>(true);
                if (txt != null)
                    txt.text = labels[i];

                btn.onClick.AddListener(() => onItemClicked?.Invoke(index));
                _spawnedClipButtons.Add(btn);
                _spawnedClipBackgrounds.Add(btn.GetComponent<Image>());
            }

            HighlightClipIndex(-1);
        }

        public void HighlightClipIndex(int activeIndex)
        {
            var normal = new Color(0.16f, 0.18f, 0.27f, 0.85f);
            var active = new Color(0.42f, 0.30f, 0.68f, 0.96f);
            for (int i = 0; i < _spawnedClipBackgrounds.Count; i++)
            {
                if (_spawnedClipBackgrounds[i] != null)
                    _spawnedClipBackgrounds[i].color = (i == activeIndex) ? active : normal;
            }
        }

        public void ClearClipList()
        {
            for (int i = 0; i < _spawnedClipButtons.Count; i++)
            {
                if (_spawnedClipButtons[i] != null)
                {
                    _spawnedClipButtons[i].onClick.RemoveAllListeners();
                    Destroy(_spawnedClipButtons[i].gameObject);
                }
            }
            _spawnedClipButtons.Clear();
            _spawnedClipBackgrounds.Clear();
        }

        private void Update()
        {
            if (_isFullscreen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                EscapePressed?.Invoke();

            if (_viewport != null)
            {
                float scale = _viewport.canvas != null ? _viewport.canvas.scaleFactor : 1f;
                Vector2 pixelSize = _viewport.rectTransform.rect.size * scale;
                if (pixelSize.x >= 16f && pixelSize.y >= 16f &&
                    (Mathf.Abs(pixelSize.x - _lastViewportPixelSize.x) > 1.5f ||
                     Mathf.Abs(pixelSize.y - _lastViewportPixelSize.y) > 1.5f))
                {
                    _lastViewportPixelSize = pixelSize;
                    ViewportResized?.Invoke();
                }
            }

            FrameTick?.Invoke(Time.unscaledDeltaTime);
        }
    }
}
