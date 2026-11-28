using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DesktopGame
{
    /// <summary>
    /// Priority-layered software UI cursor controller driven directly by SpriteAtlas sprites.
    /// Keeps the native OS cursor when in Default state (unless a custom Default sprite is provided),
    /// and switches seamlessly to crisp atlas sprites for 8-direction window resizing, I-beam text input,
    /// and multiple desktop-pet interaction cursors (hover, grab/drag, archive feeding).
    /// </summary>
    public sealed class DesktopCursorService : IDisposable
    {
        public const int PriorityHover = 10;
        public const int PriorityPetHover = 20;
        public const int PriorityTextHover = 30;
        public const int PriorityResizeHover = 40;
        public const int PriorityActiveDrag = 100;

        private sealed class CursorOverlayRunner : MonoBehaviour
        {
            public Action TickAction;
            public Action<bool> FocusChanged;

            private void LateUpdate() => TickAction?.Invoke();
            private void OnApplicationFocus(bool hasFocus) => FocusChanged?.Invoke(hasFocus);
        }

        private sealed class CursorRequest
        {
            public object Owner;
            public int Priority;
            public DesktopCursorKind Kind;
        }

        private static DesktopCursorService _current;
        public static DesktopCursorService Current => _current;

        private readonly DesktopCursorCatalog _catalog;
        private readonly List<CursorRequest> _requests = new();

        private Canvas _cursorCanvas;
        private RectTransform _canvasRect;
        private RectTransform _cursorRect;
        private Image _cursorImage;
        private DesktopCursorKind _activeKind = DesktopCursorKind.Default;
        private bool _usingCustomCursor;
        private bool _hasFocus = true;
        private bool _disposed;

        public DesktopCursorService(DesktopCursorCatalog catalog)
        {
            _catalog = catalog;
            _current = this;
            _catalog?.RebuildCache();
            BuildCursorOverlay();
            ApplyResolvedCursor(force: true);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            _requests.Clear();
            RestoreSystemCursor();
            if (_current == this)
                _current = null;

            if (_cursorCanvas != null)
                UnityEngine.Object.Destroy(_cursorCanvas.gameObject);
            _cursorCanvas = null;
            _cursorRect = null;
            _cursorImage = null;
        }

        public void SetCursor(object owner, DesktopCursorKind kind, int priority)
        {
            if (_disposed || owner == null)
                return;

            if (kind == DesktopCursorKind.Default)
            {
                ClearCursor(owner);
                return;
            }

            for (int i = 0; i < _requests.Count; i++)
            {
                if (ReferenceEquals(_requests[i].Owner, owner))
                {
                    _requests[i].Kind = kind;
                    _requests[i].Priority = priority;
                    ApplyResolvedCursor(force: false);
                    return;
                }
            }

            _requests.Add(new CursorRequest { Owner = owner, Kind = kind, Priority = priority });
            ApplyResolvedCursor(force: false);
        }

        public void ClearCursor(object owner)
        {
            if (_disposed || owner == null)
                return;

            bool removed = false;
            for (int i = _requests.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_requests[i].Owner, owner))
                {
                    _requests.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed)
                ApplyResolvedCursor(force: false);
        }

        public static DesktopCursorKind EdgeToCursorKind(WindowResizeHandleEdge edge) => edge switch
        {
            WindowResizeHandleEdge.Left or WindowResizeHandleEdge.Right => DesktopCursorKind.ResizeHorizontal,
            WindowResizeHandleEdge.Top or WindowResizeHandleEdge.Bottom => DesktopCursorKind.ResizeVertical,
            WindowResizeHandleEdge.TopLeft or WindowResizeHandleEdge.BottomRight => DesktopCursorKind.ResizeDiagNWSE,
            WindowResizeHandleEdge.TopRight or WindowResizeHandleEdge.BottomLeft => DesktopCursorKind.ResizeDiagNESW,
            _ => DesktopCursorKind.Default
        };

        private void BuildCursorOverlay()
        {
            var go = new GameObject("[DesktopCursorOverlay]", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CursorOverlayRunner));
            _cursorCanvas = go.GetComponent<Canvas>();
            _cursorCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _cursorCanvas.sortingOrder = 32767;
            _canvasRect = (RectTransform)go.transform;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var imgGo = new GameObject("CursorSprite", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(go.transform, false);
            _cursorRect = (RectTransform)imgGo.transform;
            _cursorRect.anchorMin = new Vector2(0.5f, 0.5f);
            _cursorRect.anchorMax = new Vector2(0.5f, 0.5f);
            _cursorRect.pivot = new Vector2(0.5f, 0.5f);
            _cursorRect.sizeDelta = new Vector2(32f, 32f);

            _cursorImage = imgGo.GetComponent<Image>();
            _cursorImage.preserveAspect = true;
            _cursorImage.raycastTarget = false;
            imgGo.SetActive(false);

            var runner = go.GetComponent<CursorOverlayRunner>();
            runner.TickAction = TickCursorPosition;
            runner.FocusChanged = hasFocus =>
            {
                _hasFocus = hasFocus;
                if (!hasFocus)
                    RestoreSystemCursor();
                else
                    ApplyResolvedCursor(force: true);
            };
        }

        private DesktopCursorKind ResolveHighestPriorityKind()
        {
            DesktopCursorKind best = DesktopCursorKind.Default;
            int bestPriority = int.MinValue;
            for (int i = 0; i < _requests.Count; i++)
            {
                if (_requests[i].Priority >= bestPriority)
                {
                    bestPriority = _requests[i].Priority;
                    best = _requests[i].Kind;
                }
            }
            return best;
        }

        private void ApplyResolvedCursor(bool force)
        {
            if (_disposed || !_hasFocus)
                return;

            var nextKind = ResolveHighestPriorityKind();
            if (!force && nextKind == _activeKind)
                return;

            _activeKind = nextKind;

            if (_catalog != null && _catalog.TryResolve(nextKind, out var sprite, out var hotspot, out var size))
            {
                _usingCustomCursor = true;
                Cursor.visible = false;
                if (_cursorImage != null)
                {
                    _cursorImage.sprite = sprite;
                    _cursorImage.gameObject.SetActive(true);
                }
                if (_cursorRect != null)
                {
                    _cursorRect.pivot = hotspot;
                    _cursorRect.sizeDelta = size;
                }
                TickCursorPosition();
            }
            else
            {
                RestoreSystemCursor();
            }
        }

        private void RestoreSystemCursor()
        {
            _usingCustomCursor = false;
            Cursor.visible = true;
            if (_cursorImage != null)
                _cursorImage.gameObject.SetActive(false);
        }

        private void TickCursorPosition()
        {
            if (!_usingCustomCursor || _cursorRect == null || _canvasRect == null || Mouse.current == null)
                return;

            Vector2 screenPos = Mouse.current.position.ReadValue();
            bool insideViewport = screenPos.x >= 0f && screenPos.y >= 0f &&
                                  screenPos.x <= Screen.width && screenPos.y <= Screen.height;

            if (!insideViewport)
            {
                if (_cursorImage != null && _cursorImage.gameObject.activeSelf)
                {
                    _cursorImage.gameObject.SetActive(false);
                    Cursor.visible = true;
                }
                return;
            }

            if (_cursorImage != null && !_cursorImage.gameObject.activeSelf)
            {
                _cursorImage.gameObject.SetActive(true);
                Cursor.visible = false;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, null, out var localPoint))
                _cursorRect.anchoredPosition = localPoint;
        }
    }
}
