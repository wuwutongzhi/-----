using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public enum FolderDropKind
    {
        Folder,
        BreadcrumbFolder,
        WindowBackground,
        DesktopBackground
    }

    public sealed class FolderDropTarget : MonoBehaviour
    {
        public FolderDropKind Kind;
        public string TargetFolderId;

        [SerializeField] private Image _highlightGraphic;
        private Color _idleColor;
        private Color _highlightColor;
        private DesktopIconHighlight _iconHighlight;
        private bool _hasColorConfig;
        private bool _highlighted;

        public void Configure(FolderDropKind kind, string targetFolderId, Image highlightGraphic = null, Color? idleColor = null,
            Color? highlightColor = null, DesktopIconHighlight iconHighlight = null)
        {
            Kind = kind;
            TargetFolderId = targetFolderId;
            _highlightGraphic = highlightGraphic;
            _iconHighlight = iconHighlight;
            if (highlightGraphic != null && idleColor.HasValue && highlightColor.HasValue)
            {
                _idleColor = idleColor.Value;
                _highlightColor = highlightColor.Value;
                _hasColorConfig = true;
            }
        }

        public void SetDropHighlight(bool active)
        {
            if (_highlighted == active)
                return;

            _highlighted = active;
            if (_iconHighlight != null)
                _iconHighlight.SetDropTarget(active);
            else if (_highlightGraphic != null && _hasColorConfig)
                _highlightGraphic.color = active ? _highlightColor : _idleColor;
        }

        private void OnDisable() => SetDropHighlight(false);
    }

    public sealed class FolderIconPointerHandler : MonoBehaviour,
        IPointerDownHandler,
        IPointerClickHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler
    {
        public bool CanDrag { get; set; }

        public event Action LeftClicked;
        public event Action DoubleClicked;
        public event Action<Vector2> RightClicked;
        public event Action<PointerEventData> DragStarted;
        public event Action<PointerEventData> Dragged;
        public event Action<PointerEventData> DragEnded;

        private bool _dragging;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                GetComponentInParent<UIWindowFocus>()?.Focus();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_dragging)
                return;

            if (eventData.button == PointerEventData.InputButton.Right)
            {
                RightClicked?.Invoke(eventData.position);
                return;
            }

            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            LeftClicked?.Invoke();
            if (eventData.clickCount >= 2)
                DoubleClicked?.Invoke();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!CanDrag || eventData.button != PointerEventData.InputButton.Left)
                return;

            _dragging = true;
            DragStarted?.Invoke(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_dragging)
                return;

            Dragged?.Invoke(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_dragging)
                return;

            _dragging = false;
            DragEnded?.Invoke(eventData);
        }
    }

    public sealed class EmptyAreaRightClickHandler : MonoBehaviour, IPointerClickHandler
    {
        public event Action LeftClicked;
        public event Action<Vector2> RightClicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
                RightClicked?.Invoke(eventData.position);
            else if (eventData.button == PointerEventData.InputButton.Left)
                LeftClicked?.Invoke();
        }
    }

    public readonly struct OsContextMenuOption
    {
        public readonly string Label;
        public readonly bool IsDanger;
        public readonly Action Callback;

        public OsContextMenuOption(string label, Action callback, bool isDanger = false)
        {
            Label = label;
            Callback = callback;
            IsDanger = isDanger;
        }
    }
}
