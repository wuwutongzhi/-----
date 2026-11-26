using UnityEngine;
using UnityEngine.EventSystems;

namespace WWFrame.Managers.UIManager
{
    /// <summary>
    /// 挂在窗口标题栏上，使所属窗口可以在父级 UI 层内拖动。
    /// </summary>
    public sealed class UIDraggable : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        [SerializeField] private RectTransform window;
        [SerializeField] private bool clampToParent = true;

        private RectTransform parent;
        private Vector2 pointerOffset;

        private void Awake()
        {
            window ??= transform.parent as RectTransform;
            parent = window != null ? window.parent as RectTransform : null;
        }

        public void Initialize(RectTransform target)
        {
            window = target;
            parent = window != null ? window.parent as RectTransform : null;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (window == null || parent == null) return;

            window.GetComponent<UIWindowFocus>()?.Focus();

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent, eventData.position, eventData.pressEventCamera, out var localPoint))
            {
                pointerOffset = window.anchoredPosition - localPoint;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (window == null || parent == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent, eventData.position, eventData.pressEventCamera, out var localPoint)) return;

            var position = localPoint + pointerOffset;
            window.anchoredPosition = clampToParent ? Clamp(position) : position;
        }

        private Vector2 Clamp(Vector2 position)
        {
            var parentSize = parent.rect.size;
            var windowSize = window.rect.size * window.localScale;
            var min = -parentSize * 0.5f + windowSize * window.pivot;
            var max = parentSize * 0.5f - windowSize * (Vector2.one - window.pivot);
            return new Vector2(
                Mathf.Clamp(position.x, min.x, max.x),
                Mathf.Clamp(position.y, min.y, max.y));
        }
    }
}
