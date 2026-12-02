namespace WWFrame.Managers.UIManager
{
    public enum UIOverlayArea { HUD, Window, DesktopPet, Drawer }

    public abstract class UIOverlayPresenter<TView> : UIPresenter<TView>, IOverlayPlacement
        where TView : UIView
    {
        protected internal virtual bool Above => true;
        public virtual UIOverlayArea Area => UIOverlayArea.Window;
        bool IOverlayPlacement.Above => Above;
        UIOverlayArea IOverlayPlacement.Area => Area;
    }

    public abstract class UIHudPresenter<TView> : UIOverlayPresenter<TView>
        where TView : UIView
    {
        public override UIOverlayArea Area => UIOverlayArea.HUD;
    }

    public abstract class UIWindowPresenter<TView> : UIOverlayPresenter<TView>, IWindowPresenter
        where TView : UIView
    {
    }

    internal interface IWindowPresenter { }
}
