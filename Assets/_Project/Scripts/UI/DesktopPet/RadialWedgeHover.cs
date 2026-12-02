using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DesktopGame
{
    /// <summary>
    /// Subtle hover feedback + tooltip emitter for each curved wedge of the hollow radial wheel.
    /// Smoothly scales the upright icon/content child on hover without disturbing the wedge raycast geometry.
    /// </summary>
    public sealed class RadialWedgeHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler
    {
        [SerializeField] private RectTransform _contentTarget;
        [SerializeField] private string _tooltipText;
        [SerializeField] private float _hoverScale = 1.12f;

        private bool _hovered;
        private bool _selected;
        private float _scaleCurrent = 1f;

        public event Action<string> HoverEntered;
        public event Action HoverExited;

        public string TooltipText
        {
            get => _tooltipText;
            set => _tooltipText = value;
        }

        public void Configure(RectTransform contentTarget, string tooltipText, float hoverScale = 1.12f)
        {
            _contentTarget = contentTarget;
            _tooltipText = tooltipText;
            _hoverScale = hoverScale;
        }

        private void OnDisable()
        {
            _hovered = false;
            _selected = false;
            _scaleCurrent = 1f;
            if (_contentTarget != null)
                _contentTarget.localScale = Vector3.one;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            if (!string.IsNullOrEmpty(_tooltipText))
                HoverEntered?.Invoke(_tooltipText);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            if (!_selected)
                HoverExited?.Invoke();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _selected = true;
            if (!string.IsNullOrEmpty(_tooltipText))
                HoverEntered?.Invoke(_tooltipText);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _selected = false;
            if (!_hovered)
                HoverExited?.Invoke();
        }

        private void Update()
        {
            if (_contentTarget == null)
                return;

            float target = _hovered || _selected ? _hoverScale : 1f;
            if (Mathf.Abs(_scaleCurrent - target) < 0.001f)
                return;

            _scaleCurrent = Mathf.Lerp(_scaleCurrent, target, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            _contentTarget.localScale = Vector3.one * _scaleCurrent;
        }
    }
}
