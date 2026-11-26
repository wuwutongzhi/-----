using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DesktopGame
{
    /// <summary>
    /// Interactive 3D Stage preview viewport inside the Stage window.
    /// Scroll: Zoom | LMB Drag: Orbit Camera | Shift+LMB Drag: Pan Camera | RMB Drag: Rotate Lighting
    /// </summary>
    public sealed class StageViewportInput : RawImage,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IScrollHandler
    {
        private bool _leftDown;
        private bool _rightDown;

        public event Action<Vector2> OrbitDragged;
        public event Action<Vector2> PanDragged;
        public event Action<Vector2> LightDragged;
        public event Action<float> ZoomScrolled;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                _leftDown = true;
            else if (eventData.button == PointerEventData.InputButton.Right)
                _rightDown = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_leftDown && eventData.button == PointerEventData.InputButton.Left)
            {
                bool shiftHeld = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
                if (shiftHeld)
                    PanDragged?.Invoke(eventData.delta);
                else
                    OrbitDragged?.Invoke(eventData.delta);
            }
            else if (_rightDown && eventData.button == PointerEventData.InputButton.Right)
            {
                LightDragged?.Invoke(eventData.delta);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                _leftDown = false;
            else if (eventData.button == PointerEventData.InputButton.Right)
                _rightDown = false;
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (Mathf.Abs(eventData.scrollDelta.y) > 0.0001f)
                ZoomScrolled?.Invoke(eventData.scrollDelta.y);
        }
    }
}
