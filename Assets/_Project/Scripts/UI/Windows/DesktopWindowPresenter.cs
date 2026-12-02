using VContainer;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public abstract class DesktopWindowPresenter<TView> : UIWindowPresenter<TView> where TView : DesktopWindowView
    {
        [Inject] private DesktopSession _windowSession;
        [Inject] private IAudioService _windowAudio;
        [Inject] private DesktopThemeConfig _windowTheme;
        private bool _shown;

        protected IAudioService WindowAudio => _windowAudio;
        protected DesktopThemeConfig WindowTheme => _windowTheme;

        protected override void OnBeforeShow()
        {
            if (_windowSession != null)
                View.SetTaskbar(_windowSession.Taskbar);
            View.ApplyThemeChrome(_windowTheme);
            View.ResetWindow();
            _windowAudio?.Play(DesktopAudioKeys.UiClick);

            if (View.Minimize != null)
                View.Minimize.onClick.AddListener(Minimize);
            if (View.Maximize != null)
                View.Maximize.onClick.AddListener(OnMaximizeButtonClicked);
            if (View.Close != null)
                View.Close.onClick.AddListener(OnCloseButtonClicked);
        }

        protected override void OnAfterShow() => _shown = true;

        protected override void OnAfterHide()
        {
            _shown = false;
            if (View != null)
            {
                if (View.Minimize != null)
                    View.Minimize.onClick.RemoveListener(Minimize);
                if (View.Maximize != null)
                    View.Maximize.onClick.RemoveListener(OnMaximizeButtonClicked);
                if (View.Close != null)
                    View.Close.onClick.RemoveListener(OnCloseButtonClicked);
            }
        }

        protected virtual void OnCloseButtonClicked()
        {
            _windowAudio?.Play(DesktopAudioKeys.UiClick);
            Hide();
        }

        protected virtual void OnMaximizeButtonClicked()
        {
            _windowAudio?.Play(DesktopAudioKeys.UiClick);
            View?.ToggleMaximize();
        }

        public virtual void Restore()
        {
            if (!_shown)
                return;

            View.SetVisible(true);
            _windowAudio?.Play(DesktopAudioKeys.UiClick);
            Focus();
        }

        protected virtual void Minimize()
        {
            _windowAudio?.Play(DesktopAudioKeys.UiClick);
            View.SetVisible(false);
        }
    }
}
