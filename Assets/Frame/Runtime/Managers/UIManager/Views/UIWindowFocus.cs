using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WWFrame.Managers.UIManager
{
    /// <summary>
    /// 让窗口获得焦点。挂在窗口根节点后，会为窗口内的 UI Graphic 建立事件转发。
    /// </summary>
    public sealed class UIWindowFocus : MonoBehaviour, IPointerDownHandler
    {
        [SerializeField] private RectTransform window;

        private void Awake()
        {
            window ??= transform as RectTransform;
            InstallRelays();
        }

        public void Initialize(RectTransform target)
        {
            window = target;
            InstallRelays();
        }

        private void InstallRelays()
        {
            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            {
                if (!graphic.raycastTarget)
                    continue;

                // Never attach an IPointerDownHandler relay onto a TMP_SelectionCaret or onto
                // a child Graphic inside a Selectable (such as TMP_InputField / Scrollbar / Button),
                // otherwise ExecuteEvents.ExecuteHierarchy<IPointerDownHandler> stops at the child
                // and swallows pointer-down / drag-selection before the parent Selectable receives it.
                if (graphic.GetType().Name == "TMP_SelectionCaret")
                    continue;

                var parentSelectable = graphic.GetComponentInParent<Selectable>(true);
                GameObject targetGo = parentSelectable != null ? parentSelectable.gameObject : graphic.gameObject;

                var relay = targetGo.GetComponent<UIWindowFocusRelay>();
                if (relay == null) relay = targetGo.AddComponent<UIWindowFocusRelay>();
                relay.Initialize(window);
            }
        }

        public void OnPointerDown(PointerEventData eventData) => Focus();

        public void Focus()
        {
            if (window != null) window.SetAsLastSibling();
        }
    }

    internal sealed class UIWindowFocusRelay : MonoBehaviour, IPointerDownHandler
    {
        private RectTransform window;

        public void Initialize(RectTransform target) => window = target;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (window != null) window.SetAsLastSibling();
        }
    }
}
