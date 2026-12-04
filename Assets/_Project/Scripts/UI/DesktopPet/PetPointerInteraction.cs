using System;
using UnityEngine;

namespace DesktopGame
{
    internal sealed class PetPointerInteraction
    {
        private readonly DesktopPetView _view;
        private readonly PetWorldStage _petStage;
        private readonly DesktopPetGrowth _growth;
        private readonly PetDialogueController _dialogue;
        private readonly Action<Vector2> _openPetMenu;
        private Vector2 _dragOffsetScreen;
        private Vector2 _menuPoint;

        private bool CanMove => _growth.ActiveForm?.AllowMove == true;
        private bool CanRotate => _growth.ActiveForm?.AllowRotation == true && _petStage.Character != null;

        internal PetPointerInteraction(DesktopPetView view, PetWorldStage petStage, DesktopPetGrowth growth,
            PetDialogueController dialogue, Action<Vector2> openPetMenu)
        {
            _view = view;
            _petStage = petStage;
            _growth = growth;
            _dialogue = dialogue;
            _openPetMenu = openPetMenu;
        }

        internal Vector2 MenuPoint => _menuPoint;

        internal void Bind()
        {
            var viewport = _view.Viewport;
            viewport.SetHitTester(_petStage.HitTestScreenPoint);
            RefreshDragCapabilities();
            viewport.LeftClicked += OnLeftClicked;
            viewport.LeftDragStarted += OnLeftDragStarted;
            viewport.LeftDragged += OnLeftDragged;
            viewport.LeftDragEnded += OnLeftDragEnded;
            viewport.RightClicked += OnRightClicked;
            viewport.RightDragged += OnRightDragged;
        }

        internal void Unbind()
        {
            if (_view == null || _view.Viewport == null)
                return;
            var viewport = _view.Viewport;
            viewport.LeftClicked -= OnLeftClicked;
            viewport.LeftDragStarted -= OnLeftDragStarted;
            viewport.LeftDragged -= OnLeftDragged;
            viewport.LeftDragEnded -= OnLeftDragEnded;
            viewport.RightClicked -= OnRightClicked;
            viewport.RightDragged -= OnRightDragged;
            viewport.SetHitTester(null);
        }

        internal void RefreshDragCapabilities() => _view.Viewport.SetDragCapabilities(CanMove, CanRotate);

        private void OnLeftClicked()
        {
            _view.CloseAllMenus();
            _dialogue.HandlePetClick();
        }

        private void OnLeftDragStarted(Vector2 pointerScreenPos)
        {
            if (!CanMove)
                return;
            _view.CloseAllMenus();
            _dragOffsetScreen = _petStage.GetPetScreenAnchor() - pointerScreenPos;
            _petStage.Character?.PlayFacialById(VivianCharacterController.FacialSurpriseId);
        }

        private void OnLeftDragged(Vector2 pointerScreenPos)
        {
            if (!CanMove)
                return;
            _petStage.MoveToScreenPoint(pointerScreenPos + _dragOffsetScreen);
            _dialogue.RepositionBubble();
        }

        private void OnLeftDragEnded()
        {
            if (!CanMove)
                return;
            _petStage.Character?.PlayFacialById(VivianCharacterController.FacialNoneId);
            _dialogue.RepositionBubble();
        }

        private void OnRightDragged(float deltaX)
        {
            if (!CanRotate)
                return;
            _view.CloseAllMenus();
            _petStage.Character.AddYaw(-deltaX * 0.55f);
        }

        private void OnRightClicked(Vector2 screenPos)
        {
            _menuPoint = screenPos;
            _openPetMenu(screenPos);
        }
    }
}
