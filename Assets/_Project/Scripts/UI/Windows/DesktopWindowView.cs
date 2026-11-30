using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public abstract class DesktopWindowView : UIView
    {
        private const float TaskbarReserveHeight = 64f;

        [SerializeField] private GameObject _container;
        [SerializeField] private RectTransform _titleBar;
        [SerializeField] private Button _minimize;
        [SerializeField] private Button _maximize;
        [SerializeField] private Button _close;
        [SerializeField] private GameObject _resizeHandles;

        private WindowRect _initialRect;
        private WindowRect _restoredRect;
        private UIDraggable _titleDrag;
        private RectTransform _taskbar;
        private Image _maximizeImage;
        private Sprite _maximizeSprite;
        private Sprite _restoreSprite;
        private bool _isMaximized;

        private readonly struct WindowRect
        {
            private readonly Vector2 _anchorMin;
            private readonly Vector2 _anchorMax;
            private readonly Vector2 _position;
            private readonly Vector2 _size;

            public WindowRect(RectTransform rect)
            {
                _anchorMin = rect.anchorMin;
                _anchorMax = rect.anchorMax;
                _position = rect.anchoredPosition;
                _size = rect.sizeDelta;
            }

            public void Apply(RectTransform rect)
            {
                rect.anchorMin = _anchorMin;
                rect.anchorMax = _anchorMax;
                rect.anchoredPosition = _position;
                rect.sizeDelta = _size;
            }
        }

        public Button Minimize => _minimize;
        public Button Maximize => _maximize;
        public Button Close => _close;
        public bool IsMaximized => _isMaximized;
        private Transform TitleBar => _titleBar != null ? _titleBar : _container.transform.Find("TitleBar");
        public bool IsWindowVisible => isActiveAndEnabled && (_container == null || _container.activeInHierarchy);
        public bool IsForegroundWindow
        {
            get
            {
                if (!IsWindowVisible || !InputEnabled || transform.parent == null)
                    return false;

                var parent = transform.parent;
                for (int i = transform.GetSiblingIndex() + 1; i < parent.childCount; i++)
                {
                    if (parent.GetChild(i).TryGetComponent<DesktopWindowView>(out var window) && window.IsWindowVisible)
                        return false;
                }
                return true;
            }
        }

        public override void OnInitializeView()
        {
            _initialRect = new WindowRect(RectTransform);
        }

        public void ApplyThemeChrome(DesktopThemeConfig theme)
        {
            if (_container == null)
                return;

            AeroTheme.ApplyWindowChrome(_container, TitleBar, theme);
            if (_maximize != null)
            {
                _maximizeImage = _maximize.transform.Find("Icon")?.GetComponent<Image>();
                _maximizeSprite = theme != null && theme.WindowMaximizeIcon != null
                    ? theme.WindowMaximizeIcon : _maximizeImage != null ? _maximizeImage.sprite : null;
                _restoreSprite = theme != null ? theme.WindowRestoreIcon : null;
            }

            if (theme == null)
                return;

            // Only attach shadow if container does not drive children with a LayoutGroup
            if (_container.GetComponent<LayoutGroup>() != null)
                return;

            theme.AttachSoftShadow(
                _container.transform,
                spread: 12f,
                offset: new Vector2(0f, -3f),
                rounded: false,
                alphaScale: 0.9f);
        }

        public void ResetWindow()
        {
            _isMaximized = false;
            _initialRect.Apply(RectTransform);
            SetVisible(true);
            RefreshMaximizeState();
        }

        public void SetVisible(bool visible)
        {
            if (_container != null)
                _container.SetActive(visible);
            if (_resizeHandles != null)
                _resizeHandles.SetActive(visible);
        }

        internal void SetTaskbar(RectTransform taskbar) => _taskbar = taskbar;

        public void ToggleMaximize()
        {
            if (RectTransform.parent is not RectTransform parent)
                return;

            if (!_isMaximized)
            {
                _restoredRect = new WindowRect(RectTransform);
                _isMaximized = true;
                RectTransform.anchorMin = Vector2.zero;
                RectTransform.anchorMax = Vector2.one;
                RectTransform.offsetMin = new Vector2(0f, GetWindowArea(parent).yMin - parent.rect.yMin);
                RectTransform.offsetMax = Vector2.zero;
            }
            else
            {
                _isMaximized = false;
                _restoredRect.Apply(RectTransform);
            }

            RefreshMaximizeState();
        }

        internal Rect GetWindowArea(RectTransform parent)
        {
            Rect area = parent.rect;
            float taskbarTop = area.yMin + TaskbarReserveHeight;
            if (_taskbar != null)
            {
                var top = _taskbar.TransformPoint(new Vector3(0f, _taskbar.rect.yMax));
                taskbarTop = parent.InverseTransformPoint(top).y;
            }

            area.yMin = Mathf.Clamp(taskbarTop, area.yMin, area.yMax);
            return area;
        }

        internal void RestoreForResize(RectTransform parent)
        {
            if (!_isMaximized)
                return;

            // Keep the current outer rectangle and give the drag fixed anchors to resize.
            var window = RectTransform;
            Vector2 size = window.rect.size;
            Vector2 position = window.localPosition;
            window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
            window.sizeDelta = size;
            window.anchoredPosition = position - parent.rect.center;
            _isMaximized = false;
            RefreshMaximizeState();
        }

        private void RefreshMaximizeState()
        {
            if (_maximize == null)
                return;

            if (_titleDrag == null && _container != null)
                _titleDrag = TitleBar?.GetComponent<UIDraggable>();
            if (_titleDrag != null)
                _titleDrag.enabled = !_isMaximized;
            if (_maximizeImage != null)
                _maximizeImage.sprite = _isMaximized && _restoreSprite != null ? _restoreSprite : _maximizeSprite;
        }
    }
}
