using UnityEngine;
using UnityEngine.EventSystems;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public enum WindowResizeHandleEdge
    {
        Left,
        Right,
        Top,
        Bottom,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    /// <summary>
    /// Attach to thin edge or corner strips around a desktop window to support
    /// edge resizing and aspect-ratio-preserving corner resizing (等比缩放).
    /// </summary>
    public sealed class UIWindowResizeHandle : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler
    {
        [SerializeField] private RectTransform _targetWindow;
        [SerializeField] private WindowResizeHandleEdge _edge = WindowResizeHandleEdge.BottomRight;
        [SerializeField] private Vector2 _minSize = new(420f, 300f);
        [SerializeField] private Vector2 _maxSize = new(1560f, 920f);
        [SerializeField] private bool _proportionalOnCorners = true;

        private DesktopWindowView _window;
        private Vector2 _startSize;
        private Vector2 _startAnchoredPos;
        private Vector2 _startPointerLocal;
        private Vector2 _dragMaxSize;
        private int _signX;
        private int _signY;
        private bool _isHovered;
        private bool _isDragging;

        private bool CanResize => isActiveAndEnabled && _targetWindow != null &&
            (_window == null || (_window.IsWindowVisible && _window.InputEnabled));

        private void Awake()
        {
            if (_targetWindow != null)
                _window = _targetWindow.GetComponent<DesktopWindowView>();
        }

        public void Configure(RectTransform targetWindow, WindowResizeHandleEdge edge, Vector2 minSize, Vector2 maxSize, bool proportionalOnCorners = true)
        {
            _targetWindow = targetWindow;
            _window = targetWindow != null ? targetWindow.GetComponent<DesktopWindowView>() : null;
            _edge = edge;
            _minSize = minSize;
            _maxSize = maxSize;
            _proportionalOnCorners = proportionalOnCorners;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!CanResize)
                return;

            _isHovered = true;
            if (!_isDragging)
                DesktopCursorService.Current?.SetCursor(this, DesktopCursorService.EdgeToCursorKind(_edge), DesktopCursorService.PriorityResizeHover);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            if (!_isDragging)
                DesktopCursorService.Current?.ClearCursor(this);
        }

        private void OnDisable() => ClearState();

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                ClearState();
        }

        private void LateUpdate()
        {
            if ((_isHovered || _isDragging) && !CanResize)
                ClearState();
        }

        private void ClearState()
        {
            _isHovered = false;
            _isDragging = false;
            DesktopCursorService.Current?.ClearCursor(this);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !CanResize ||
                _targetWindow.parent is not RectTransform parent)
                return;

            var dragOrigin = _window != null && _window.IsMaximized ? eventData.pressPosition : eventData.position;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent, dragOrigin, eventData.pressEventCamera, out _startPointerLocal))
                return;

            _window?.RestoreForResize(parent);
            _isDragging = true;
            DesktopCursorService.Current?.SetCursor(this, DesktopCursorService.EdgeToCursorKind(_edge), DesktopCursorService.PriorityActiveDrag);

            _targetWindow.GetComponent<UIWindowFocus>()?.Focus();
            _startSize = _targetWindow.sizeDelta;
            _startAnchoredPos = _targetWindow.anchoredPosition;
            _signX = _edge switch
            {
                WindowResizeHandleEdge.Right or WindowResizeHandleEdge.TopRight or WindowResizeHandleEdge.BottomRight => 1,
                WindowResizeHandleEdge.Left or WindowResizeHandleEdge.TopLeft or WindowResizeHandleEdge.BottomLeft => -1,
                _ => 0
            };
            _signY = _edge switch
            {
                WindowResizeHandleEdge.Top or WindowResizeHandleEdge.TopLeft or WindowResizeHandleEdge.TopRight => 1,
                WindowResizeHandleEdge.Bottom or WindowResizeHandleEdge.BottomLeft or WindowResizeHandleEdge.BottomRight => -1,
                _ => 0
            };
            var bounds = _window != null ? _window.GetWindowArea(parent) : parent.rect;
            var windowRect = _targetWindow.rect;
            var windowOrigin = _targetWindow.localPosition;
            _dragMaxSize = new Vector2(
                _signX > 0 ? bounds.xMax - windowOrigin.x - windowRect.xMin : windowOrigin.x + windowRect.xMax - bounds.xMin,
                _signY > 0 ? bounds.yMax - windowOrigin.y - windowRect.yMin : windowOrigin.y + windowRect.yMax - bounds.yMin);
            // A window dragged partly under the taskbar can shrink back without jumping when resizing starts.
            _dragMaxSize = Vector2.Max(Vector2.Max(_startSize, _minSize), Vector2.Min(_dragMaxSize, _maxSize));
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_isDragging)
                return;

            _isDragging = false;
            var hit = eventData.pointerCurrentRaycast.gameObject;
            _isHovered = CanResize && hit != null && hit.transform.IsChildOf(transform);
            if (_isHovered)
                DesktopCursorService.Current?.SetCursor(this, DesktopCursorService.EdgeToCursorKind(_edge), DesktopCursorService.PriorityResizeHover);
            else
                DesktopCursorService.Current?.ClearCursor(this);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !_isDragging || !CanResize ||
                _targetWindow.parent is not RectTransform parent)
                return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var currentLocal))
                return;

            Vector2 delta = currentLocal - _startPointerLocal;

            bool isCorner = _signX != 0 && _signY != 0;
            float newW = _startSize.x + delta.x * _signX;
            float newH = _startSize.y + delta.y * _signY;

            if (isCorner && _proportionalOnCorners)
            {
                float scaleX = newW / Mathf.Max(1f, _startSize.x);
                float scaleY = newH / Mathf.Max(1f, _startSize.y);
                float chosenScale = Mathf.Abs(scaleX - 1f) >= Mathf.Abs(scaleY - 1f) ? scaleX : scaleY;

                float minScale = Mathf.Max(_minSize.x / _startSize.x, _minSize.y / _startSize.y);
                float maxScale = Mathf.Min(_dragMaxSize.x / _startSize.x, _dragMaxSize.y / _startSize.y);
                chosenScale = Mathf.Clamp(chosenScale, minScale, maxScale);

                newW = _startSize.x * chosenScale;
                newH = _startSize.y * chosenScale;
            }
            else
            {
                if (_signX != 0)
                    newW = Mathf.Clamp(newW, _minSize.x, _dragMaxSize.x);
                if (_signY != 0)
                    newH = Mathf.Clamp(newH, _minSize.y, _dragMaxSize.y);
            }

            float actualDeltaW = newW - _startSize.x;
            float actualDeltaH = newH - _startSize.y;

            // Keep opposite edge/corner pinned in place (pivot-compensated)
            Vector2 pivot = _targetWindow.pivot;
            float offsetX = _signX > 0 ? actualDeltaW * pivot.x : (_signX < 0 ? -actualDeltaW * (1f - pivot.x) : 0f);
            float offsetY = _signY > 0 ? actualDeltaH * pivot.y : (_signY < 0 ? -actualDeltaH * (1f - pivot.y) : 0f);

            _targetWindow.sizeDelta = new Vector2(newW, newH);
            _targetWindow.anchoredPosition = _startAnchoredPos + new Vector2(offsetX, offsetY);
        }
    }
}
