using UnityEngine;
using UnityEngine.EventSystems;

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

        private Vector2 _startSize;
        private Vector2 _startAnchoredPos;
        private Vector2 _startPointerLocal;
        private float _startAspect = 1.4f;
        private bool _isHovered;
        private bool _isDragging;

        public void Configure(RectTransform targetWindow, WindowResizeHandleEdge edge, Vector2 minSize, Vector2 maxSize, bool proportionalOnCorners = true)
        {
            _targetWindow = targetWindow;
            _edge = edge;
            _minSize = minSize;
            _maxSize = maxSize;
            _proportionalOnCorners = proportionalOnCorners;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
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

        private void OnDisable()
        {
            _isHovered = false;
            _isDragging = false;
            DesktopCursorService.Current?.ClearCursor(this);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _targetWindow == null)
                return;

            var parent = _targetWindow.parent as RectTransform;
            if (parent == null)
                return;

            _isDragging = true;
            DesktopCursorService.Current?.SetCursor(this, DesktopCursorService.EdgeToCursorKind(_edge), DesktopCursorService.PriorityActiveDrag);

            _targetWindow.SetAsLastSibling();
            _startSize = _targetWindow.sizeDelta;
            _startAnchoredPos = _targetWindow.anchoredPosition;
            _startAspect = _startSize.y > 1f ? _startSize.x / _startSize.y : 1.4f;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out _startPointerLocal);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_isDragging)
                return;

            _isDragging = false;
            if (_isHovered)
                DesktopCursorService.Current?.SetCursor(this, DesktopCursorService.EdgeToCursorKind(_edge), DesktopCursorService.PriorityResizeHover);
            else
                DesktopCursorService.Current?.ClearCursor(this);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _targetWindow == null)
                return;

            var parent = _targetWindow.parent as RectTransform;
            if (parent == null)
                return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var currentLocal))
                return;

            Vector2 delta = currentLocal - _startPointerLocal;

            int signX = _edge is WindowResizeHandleEdge.Right or WindowResizeHandleEdge.TopRight or WindowResizeHandleEdge.BottomRight
                ? 1
                : (_edge is WindowResizeHandleEdge.Left or WindowResizeHandleEdge.TopLeft or WindowResizeHandleEdge.BottomLeft ? -1 : 0);

            int signY = _edge is WindowResizeHandleEdge.Top or WindowResizeHandleEdge.TopLeft or WindowResizeHandleEdge.TopRight
                ? 1
                : (_edge is WindowResizeHandleEdge.Bottom or WindowResizeHandleEdge.BottomLeft or WindowResizeHandleEdge.BottomRight ? -1 : 0);

            bool isCorner = signX != 0 && signY != 0;
            float newW = _startSize.x + delta.x * signX;
            float newH = _startSize.y + delta.y * signY;

            if (isCorner && _proportionalOnCorners)
            {
                float scaleX = newW / Mathf.Max(1f, _startSize.x);
                float scaleY = newH / Mathf.Max(1f, _startSize.y);
                float chosenScale = Mathf.Abs(scaleX - 1f) >= Mathf.Abs(scaleY - 1f) ? scaleX : scaleY;

                float minScale = Mathf.Max(_minSize.x / _startSize.x, _minSize.y / _startSize.y);
                float maxScale = Mathf.Min(_maxSize.x / _startSize.x, _maxSize.y / _startSize.y);
                chosenScale = Mathf.Clamp(chosenScale, minScale, maxScale);

                newW = _startSize.x * chosenScale;
                newH = _startSize.y * chosenScale;
            }
            else
            {
                newW = Mathf.Clamp(newW, _minSize.x, _maxSize.x);
                newH = Mathf.Clamp(newH, _minSize.y, _maxSize.y);
            }

            float actualDeltaW = newW - _startSize.x;
            float actualDeltaH = newH - _startSize.y;

            // Keep opposite edge/corner pinned in place (pivot-compensated)
            Vector2 pivot = _targetWindow.pivot;
            float offsetX = signX > 0 ? actualDeltaW * pivot.x : (signX < 0 ? -actualDeltaW * (1f - pivot.x) : 0f);
            float offsetY = signY > 0 ? actualDeltaH * pivot.y : (signY < 0 ? -actualDeltaH * (1f - pivot.y) : 0f);

            _targetWindow.sizeDelta = new Vector2(newW, newH);
            _targetWindow.anchoredPosition = _startAnchoredPos + new Vector2(offsetX, offsetY);
        }
    }
}
