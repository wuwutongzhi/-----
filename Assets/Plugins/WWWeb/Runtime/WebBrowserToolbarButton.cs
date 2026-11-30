using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WWWeb
{
    public sealed class WebBrowserToolbarButton : Button
    {
        [SerializeField] private Graphic _icon;

        public override void OnPointerClick(PointerEventData eventData)
        {
            base.OnPointerClick(eventData);

            var events = EventSystem.current;
            if (eventData.button == PointerEventData.InputButton.Left && events != null &&
                events.currentSelectedGameObject == gameObject)
                events.SetSelectedGameObject(null, eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            if (_icon != null)
                _icon.canvasRenderer.SetAlpha(state == SelectionState.Disabled ? 0.42f : 1f);
        }
    }
}
