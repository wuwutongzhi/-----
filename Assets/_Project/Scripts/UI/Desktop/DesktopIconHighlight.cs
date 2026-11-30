using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class DesktopIconHighlight : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler
    {
        private static readonly Color HoverColor = new(0.60f, 0.83f, 1f, 0.16f);
        private static readonly Color PressedColor = new(0.518f, 0.727f, 0.886f, 0.294f);
        private static readonly Color SelectedColor = new(0.55f, 0.82f, 1f, 0.25f);
        private static readonly Color DropColor = new(0.68f, 0.85f, 0.98f, 0.65f);

        private Image _background;
        private Action<DesktopIconHighlight> _select;
        private bool _hovered;
        private bool _pressed;
        private bool _selected;
        private bool _dropTarget;

        public void Configure(Image background, Action<DesktopIconHighlight> select)
        {
            _background = background;
            _select = select;
            Refresh();
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            Refresh();
        }

        public void SetDropTarget(bool active)
        {
            _dropTarget = active;
            Refresh();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            Refresh();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            Refresh();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            _pressed = true;
            _select?.Invoke(this);
            Refresh();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            _pressed = false;
            Refresh();
        }

        public void OnSelect(BaseEventData eventData) => _select?.Invoke(this);

        private void OnDisable()
        {
            _hovered = _pressed = _selected = _dropTarget = false;
            Refresh();
        }

        private void Refresh()
        {
            if (_background != null)
                _background.color = _dropTarget ? DropColor : _pressed && _hovered ? PressedColor
                    : _selected ? SelectedColor : _hovered ? HoverColor : Color.clear;
        }
    }
}
