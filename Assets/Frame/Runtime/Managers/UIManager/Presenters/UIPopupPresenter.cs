namespace WWFrame.Managers.UIManager
{
    public abstract class UIPopupPresenter<TView> : UIPresenter<TView>
        where TView : UIView
    {
    }

    public abstract class UIModalPresenter<TView> : UIPresenter<TView>, IModalBackdropHandler
        where TView : UIView
    {
        public virtual bool CloseOnBackdrop => true;

        protected virtual void OnBackdropClicked() { }

        void IModalBackdropHandler.HandleBackdropClick()
        {
            OnBackdropClicked();
            if (CloseOnBackdrop) Hide();
        }
    }

    internal interface IModalBackdropHandler
    {
        void HandleBackdropClick();
    }

    public abstract class UITooltipPresenter<TView> : UIPresenter<TView>
        where TView : UIView
    {
    }
}
