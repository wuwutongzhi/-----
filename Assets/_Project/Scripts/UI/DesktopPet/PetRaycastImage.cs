using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    /// <summary>
    /// Full-screen RawImage displaying the 3D Desktop Pet RenderTexture.
    /// Uses ICanvasRaycastFilter with 3D collider hit-testing so clicks on transparent
    /// areas pass cleanly through to desktop icons and application windows beneath.
    /// </summary>
    public sealed class PetRaycastImage : RawImage, ICanvasRaycastFilter,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const float DragThresholdPixels = 6f;

        private Func<Vector2, bool> _hitTester;
        private bool _allowMove;
        private bool _allowRotation;

        private bool _isHovered;
        private bool _leftPressed;
        private bool _leftDragging;
        private Vector2 _leftDownPos;

        private bool _rightPressed;
        private bool _rightDragging;
        private Vector2 _rightDownPos;

        public event Action LeftClicked;
        public event Action<Vector2> LeftDragStarted;
        public event Action<Vector2> LeftDragged;
        public event Action LeftDragEnded;

        public event Action<Vector2> RightClicked;
        public event Action<float> RightDragged;

        internal void SetDragCapabilities(bool allowMove, bool allowRotation)
        {
            if (_allowMove == allowMove && _allowRotation == allowRotation)
                return;

            _allowMove = allowMove;
            _allowRotation = allowRotation;
            RefreshPetCursor();
        }

        public void SetHitTester(Func<Vector2, bool> hitTester)
        {
            _hitTester = hitTester;
            if (_hitTester == null)
            {
                _isHovered = false;
                _leftPressed = false;
                _leftDragging = false;
                _rightPressed = false;
                _rightDragging = false;
                DesktopCursorService.Current?.ClearCursor(this);
            }
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            return _hitTester != null && _hitTester(screenPoint);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            RefreshPetCursor();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            RefreshPetCursor();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _isHovered = false;
            _leftPressed = false;
            _leftDragging = false;
            _rightPressed = false;
            _rightDragging = false;
            DesktopCursorService.Current?.ClearCursor(this);
        }

        private void RefreshPetCursor()
        {
            if (_leftDragging && _allowMove)
                DesktopCursorService.Current?.SetCursor(this, DesktopCursorKind.PetGrab, DesktopCursorService.PriorityActiveDrag);
            else if (_rightDragging && _allowRotation)
                DesktopCursorService.Current?.SetCursor(this, DesktopCursorKind.ResizeHorizontal, DesktopCursorService.PriorityActiveDrag);
            else if (_isHovered)
                DesktopCursorService.Current?.SetCursor(this, DesktopCursorKind.PetHover, DesktopCursorService.PriorityPetHover);
            else
                DesktopCursorService.Current?.ClearCursor(this);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                _leftPressed = true;
                _leftDragging = false;
                _leftDownPos = eventData.position;
            }
            else if (eventData.button == PointerEventData.InputButton.Right)
            {
                _rightPressed = true;
                _rightDragging = false;
                _rightDownPos = eventData.position;
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_leftPressed && eventData.button == PointerEventData.InputButton.Left)
            {
                if (!_leftDragging && Vector2.Distance(eventData.position, _leftDownPos) >= DragThresholdPixels)
                {
                    _leftDragging = true;
                    RefreshPetCursor();
                    if (_allowMove)
                        LeftDragStarted?.Invoke(_leftDownPos);
                }

                if (_leftDragging && _allowMove)
                    LeftDragged?.Invoke(eventData.position);
            }
            else if (_rightPressed && eventData.button == PointerEventData.InputButton.Right)
            {
                if (!_rightDragging && Vector2.Distance(eventData.position, _rightDownPos) >= DragThresholdPixels)
                {
                    _rightDragging = true;
                    RefreshPetCursor();
                }

                if (_rightDragging && _allowRotation)
                    RightDragged?.Invoke(eventData.delta.x);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_leftPressed && eventData.button == PointerEventData.InputButton.Left)
            {
                bool wasDragging = _leftDragging;
                _leftPressed = false;
                _leftDragging = false;
                RefreshPetCursor();

                if (!wasDragging)
                    LeftClicked?.Invoke();
                else if (_allowMove)
                    LeftDragEnded?.Invoke();
            }
            else if (_rightPressed && eventData.button == PointerEventData.InputButton.Right)
            {
                bool wasDragging = _rightDragging;
                _rightPressed = false;
                _rightDragging = false;
                RefreshPetCursor();

                if (!wasDragging)
                    RightClicked?.Invoke(eventData.position);
            }
        }
    }
}
