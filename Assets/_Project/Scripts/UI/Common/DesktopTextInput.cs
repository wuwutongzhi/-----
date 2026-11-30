using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    [RequireComponent(typeof(TMP_InputField))]
    public sealed class DesktopTextInput : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private TMP_InputField _input;
        private bool _hovered;
        private bool _cursorActive;

        private void Awake()
        {
            _input = GetComponent<TMP_InputField>();
            _input.transition = Selectable.Transition.None;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            RefreshCursor();
        }

        public void OnPointerExit(PointerEventData eventData) => ClearHover();

        private void OnDisable() => ClearHover();

        private void LateUpdate()
        {
            if (_hovered)
                RefreshCursor();
        }

        private void RefreshCursor()
        {
            var cursor = DesktopCursorService.Current;
            if (cursor == null)
                return;

            bool editable = _input.isActiveAndEnabled && _input.IsInteractable() && !_input.readOnly;
            if (editable == _cursorActive)
                return;

            _cursorActive = editable;
            if (editable)
                cursor.SetCursor(this, DesktopCursorKind.TextIBeam, DesktopCursorService.PriorityTextHover);
            else
                cursor.ClearCursor(this);
        }

        private void ClearHover()
        {
            _hovered = false;
            _cursorActive = false;
            DesktopCursorService.Current?.ClearCursor(this);
        }
    }
}
