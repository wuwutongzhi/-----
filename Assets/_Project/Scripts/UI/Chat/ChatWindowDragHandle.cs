using UnityEngine;
using UnityEngine.EventSystems;

namespace DesktopGame
{
    /// <summary>
    /// Allows dragging the QQ Chat desktop window around the screen by its blue header bar.
    /// </summary>
    public sealed class ChatWindowDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        [SerializeField] private RectTransform _targetWindow;

        private Vector2 _pointerOffset;

        public void SetTarget(RectTransform target) => _targetWindow = target;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_targetWindow == null) return;
            var parent = _targetWindow.parent as RectTransform;
            if (parent == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var localPoint))
                _pointerOffset = _targetWindow.anchoredPosition - localPoint;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_targetWindow == null) return;
            var parent = _targetWindow.parent as RectTransform;
            if (parent == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var localPoint))
                _targetWindow.anchoredPosition = localPoint + _pointerOffset;
        }
    }
}
