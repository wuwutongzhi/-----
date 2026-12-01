using System;
using UnityEngine;
using UnityEngine.UI;

namespace WWWeb
{
    public sealed class WebBrowserSurface : MonoBehaviour
    {
        [SerializeField] private ScrollRect _scrollRect;
        [SerializeField] private RectTransform _customPageRoot;

        private WebPageView _page;
        private WebPageContext _context;
        private bool _pageActive = true;
        private float? _pendingScrollPosition;

        public float ScrollPosition => _pendingScrollPosition ?? (_scrollRect != null ? _scrollRect.verticalNormalizedPosition : 1f);

        public bool ShowPage(WebNavigationEntry entry, Action<string> navigate, Func<WebPageView, Transform, WebPageView> instantiate = null)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));

            ClearPage();
            _pendingScrollPosition = entry.ScrollPosition;
            var prefab = entry.Page?.PagePrefab;
            if (prefab != null && _customPageRoot != null)
            {
                var viewport = prefab.FillViewport ? _scrollRect?.viewport : null;
                var parent = viewport != null ? viewport : _customPageRoot;
                _customPageRoot.gameObject.SetActive(viewport == null);
                var page = instantiate != null ? instantiate(prefab, parent) : Instantiate(prefab, parent);
                _page = page;
                _context = new WebPageContext(entry, target =>
                {
                    if (ReferenceEquals(_page, page))
                        navigate?.Invoke(target);
                });

                if (_scrollRect != null)
                    _scrollRect.vertical = page.AllowOuterScroll;

                page.OnPageEnter(_context);
                if (!ReferenceEquals(_page, page))
                    return _page != null;
            }

            RestoreScrollPosition();
            RefreshPageActive();
            return _page != null;
        }

        public void SetPageActive(bool active)
        {
            _pageActive = active;
            RefreshPageActive();
        }

        public void ClearPage()
        {
            _pendingScrollPosition = null;
            var page = _page;
            var context = _context;
            _page = null;
            _context = null;

            if (page != null)
            {
                try
                {
                    if (context.IsActive)
                    {
                        context.IsActive = false;
                        page.OnPageActiveChanged(false);
                    }

                    page.OnPageExit();
                }
                finally
                {
                    page.gameObject.SetActive(false);
                    Destroy(page.gameObject);
                }
            }

            if (_customPageRoot != null)
                _customPageRoot.gameObject.SetActive(false);
            if (_scrollRect != null)
                _scrollRect.vertical = true;
        }

        private void OnEnable()
        {
            RefreshPageActive();
            RestoreScrollPosition();
        }

        private void OnDisable() => RefreshPageActive();

        private void OnDestroy() => ClearPage();

        // A pooled window can render before its ScrollRect is enabled.
        private void LateUpdate() => RestoreScrollPosition();

        private void RefreshPageActive()
        {
            bool active = _pageActive && isActiveAndEnabled;
            if (_page == null || _context.IsActive == active)
                return;

            _context.IsActive = active;
            _page.OnPageActiveChanged(active);
        }

        private void RestoreScrollPosition()
        {
            if (_pendingScrollPosition == null || _scrollRect == null || !_scrollRect.isActiveAndEnabled)
                return;

            if (_scrollRect.content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
            Canvas.ForceUpdateCanvases();
            _scrollRect.StopMovement();
            _scrollRect.verticalNormalizedPosition = _pendingScrollPosition.Value;
            _pendingScrollPosition = null;
        }
    }
}
