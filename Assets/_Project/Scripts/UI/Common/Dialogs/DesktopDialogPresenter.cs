using System;
using UnityEngine;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/DesktopDialog")]
    public sealed class DesktopDialogPresenter : UIModalPresenter<DesktopDialogView>, IConfigurable<Action<RectTransform>>
    {
        private Action<RectTransform> _build;

        public void Configure(Action<RectTransform> build) => _build = build;

        protected override void OnBeforeShow()
        {
            View.CancelRequested += Hide;
            _build(View.Content);
        }

        protected override void OnAfterHide()
        {
            View.CancelRequested -= Hide;
            View.ClearContent();
        }
    }
}
