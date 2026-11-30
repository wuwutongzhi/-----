using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class DesktopIconHighlight : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerClickHandler, ISelectHandler
    {
        private static readonly Color HoverColor = new(0.60f, 0.83f, 1f, 0.16f);
        private static readonly Color SelectedColor = new(0.55f, 0.82f, 1f, 0.25f);
        private static readonly Color DropColor = new(0.68f, 0.85f, 0.98f, 0.65f);
        private static readonly Color WindowHoverColor = Color.Lerp(Color.white, AeroTheme.SelectionBg, 0.55f);

        private Image _background;
        private Action<DesktopIconHighlight> _select;
        private bool _onLightSurface;
        private bool _hovered;
        private bool _selected;
        private bool _dropTarget;

        public void Configure(Image background, Action<DesktopIconHighlight> select = null, bool onLightSurface = false)
        {
            _background = background;
            _select = select;
            _onLightSurface = onLightSurface;
            Refresh();
        }

        public void SetSelected(bool selected)
        {
            if (_selected == selected)
                return;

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

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging)
                _select?.Invoke(this);
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (eventData is not PointerEventData)
                _select?.Invoke(this);
        }

        private void OnDisable()
        {
            _hovered = _dropTarget = false;
            Refresh();
        }

        private void Refresh()
        {
            if (_background == null)
                return;

            if (_dropTarget)
                _background.color = _onLightSurface ? AeroTheme.SelectionBorder : DropColor;
            else if (_selected)
                _background.color = _onLightSurface ? AeroTheme.SelectionBg : SelectedColor;
            else
                _background.color = _hovered ? (_onLightSurface ? WindowHoverColor : HoverColor) : Color.clear;
        }
    }
}
