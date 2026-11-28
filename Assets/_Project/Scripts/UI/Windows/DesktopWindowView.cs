using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public abstract class DesktopWindowView : UIView
    {
        private const float OpenAnimDuration = 0.14f;
        private const float TaskbarReserveHeight = 64f;

        [SerializeField] private GameObject _container;
        [SerializeField] private Button _minimize;
        [SerializeField] private Button _maximize;
        [SerializeField] private Button _close;

        private Vector2 _initialPosition;
        private Vector2 _savedPosition;
        private Vector2 _savedSize;
        private bool _isMaximized;

        private CanvasGroup _animGroup;
        private bool _animatingOpen;
        private float _animElapsed;

        public Button Minimize => _minimize;
        public Button Maximize => _maximize;
        public Button Close => _close;
        public bool IsMaximized => _isMaximized;

        public override void OnInitializeView()
        {
            _initialPosition = RectTransform.anchoredPosition;
        }

        public void ApplyThemeChrome(DesktopThemeConfig theme)
        {
            if (theme == null || _container == null)
                return;

            // Only attach shadow if container does not drive children with a LayoutGroup
            if (_container.GetComponent<LayoutGroup>() != null)
                return;

            theme.AttachSoftShadow(
                _container.transform,
                spread: 18f,
                offset: new Vector2(0f, -5f),
                rounded: false,
                alphaScale: 0.9f);
        }

        public void ResetWindow()
        {
            if (_isMaximized)
            {
                _isMaximized = false;
                RectTransform.sizeDelta = _savedSize;
            }
            RectTransform.anchoredPosition = _initialPosition;
            SetVisible(true, animate: true);
        }

        public void SetVisible(bool visible, bool animate = false)
        {
            if (_container == null)
                return;

            _container.SetActive(visible);
            if (visible && animate)
                PlayOpenAnimation();
            else
                ResetAnimationVisuals();
        }

        public void ToggleMaximize()
        {
            var parentRect = RectTransform.parent as RectTransform;
            if (parentRect == null)
                return;

            if (!_isMaximized)
            {
                _savedPosition = RectTransform.anchoredPosition;
                _savedSize = RectTransform.sizeDelta;
                _isMaximized = true;

                Rect bounds = parentRect.rect;
                float targetW = Mathf.Max(420f, bounds.width - 16f);
                float targetH = Mathf.Max(300f, bounds.height - TaskbarReserveHeight - 16f);
                RectTransform.sizeDelta = new Vector2(targetW, targetH);
                RectTransform.anchoredPosition = new Vector2(0f, TaskbarReserveHeight * 0.5f);
            }
            else
            {
                _isMaximized = false;
                RectTransform.sizeDelta = _savedSize;
                RectTransform.anchoredPosition = _savedPosition;
            }
        }

        private void PlayOpenAnimation()
        {
            if (_container == null)
                return;

            if (_animGroup == null)
            {
                _animGroup = _container.GetComponent<CanvasGroup>();
                if (_animGroup == null)
                    _animGroup = _container.AddComponent<CanvasGroup>();
            }

            _animGroup.alpha = 0f;
            _container.transform.localScale = Vector3.one * 0.955f;
            _animElapsed = 0f;
            _animatingOpen = true;
        }

        private void ResetAnimationVisuals()
        {
            _animatingOpen = false;
            if (_animGroup != null)
                _animGroup.alpha = 1f;
            if (_container != null)
                _container.transform.localScale = Vector3.one;
        }

        protected virtual void LateUpdate()
        {
            if (!_animatingOpen || _container == null)
                return;

            _animElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_animElapsed / OpenAnimDuration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);

            if (_animGroup != null)
                _animGroup.alpha = ease;
            _container.transform.localScale = Vector3.one * Mathf.Lerp(0.955f, 1f, ease);

            if (t >= 1f)
                ResetAnimationVisuals();
        }
    }
}
