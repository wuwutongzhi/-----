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
        private DesktopWindowView _window;

        private void Awake() => SetTarget(_targetWindow);

        public void SetTarget(RectTransform target)
        {
            _targetWindow = target;
            _window = target != null ? target.GetComponent<DesktopWindowView>() : null;
        }

        private bool CanDrag => _targetWindow != null &&
            (_window == null || (!_window.IsMaximized && _window.InputEnabled));

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !CanDrag) return;
            var parent = _targetWindow.parent as RectTransform;
            if (parent == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var localPoint))
                _pointerOffset = _targetWindow.anchoredPosition - localPoint;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !CanDrag) return;
            var parent = _targetWindow.parent as RectTransform;
            if (parent == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out var localPoint))
                _targetWindow.anchoredPosition = localPoint + _pointerOffset;
        }
    }
}
