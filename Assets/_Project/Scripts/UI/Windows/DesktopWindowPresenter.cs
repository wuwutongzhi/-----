using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public abstract class DesktopWindowPresenter<TView> : UIWindowPresenter<TView> where TView : DesktopWindowView
    {
        private bool _shown;

        protected override void OnBeforeShow()
        {
            View.ResetWindow();
            View.Minimize.onClick.AddListener(Minimize);
            View.Close.onClick.AddListener(Hide);
        }

        protected override void OnAfterShow() => _shown = true;

        protected override void OnAfterHide()
        {
            _shown = false;
            View.Minimize.onClick.RemoveListener(Minimize);
            View.Close.onClick.RemoveListener(Hide);
        }

        public void Restore()
        {
            if (!_shown)
                return;

            View.SetVisible(true);
            Focus();
        }

        protected virtual void Minimize() => View.SetVisible(false);
    }
}
