using Cysharp.Threading.Tasks;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Broadband")]
    public sealed class BroadbandPresenter : UIModalPresenter<BroadbandView>
    {
        [Inject] private DesktopNetworkService _network;
        private bool _busy;

        public override bool CloseOnBackdrop => false;

        protected override void OnBeforeShow()
        {
            View.Password.SetTextWithoutNotify(string.Empty);
            View.SetError(string.Empty);
            View.Action.onClick.AddListener(Submit);
            View.Close.onClick.AddListener(Hide);
            View.Password.onSubmit.AddListener(SubmitPassword);
            _network.Changed += Refresh;
            Refresh();
        }

        protected override void OnAfterHide()
        {
            _network.Changed -= Refresh;
            View.Action.onClick.RemoveListener(Submit);
            View.Close.onClick.RemoveListener(Hide);
            View.Password.onSubmit.RemoveListener(SubmitPassword);
            View.Password.SetTextWithoutNotify(string.Empty);
        }

        private void Refresh() => View?.Render(_network, _busy);
        private void SubmitPassword(string _) => Submit();
        private void Submit() => ChangeConnectionAsync().Forget();

        private async UniTaskVoid ChangeConnectionAsync()
        {
            if (_busy || !_network.IsReady || !_network.IsLineAvailable)
                return;

            _busy = true;
            View.SetError(string.Empty);
            string password = View.Password.text;
            Refresh();
            try
            {
                string error;
                if (_network.IsConnected)
                {
                    error = await _network.DisconnectAsync() ? string.Empty : "无法保存宽带设置，请重试。";
                }
                else
                {
                    error = await _network.ConnectAsync(password) switch
                    {
                        DesktopNetworkService.ConnectResult.WrongPassword => "宽带密码错误，请重试。",
                        DesktopNetworkService.ConnectResult.LineUnavailable => "宽带线路中断，请等待恢复。",
                        DesktopNetworkService.ConnectResult.SaveFailed => "无法保存宽带设置，请重试。",
                        _ => string.Empty
                    };
                }
                View?.SetError(error);
            }
            finally
            {
                _busy = false;
                Refresh();
            }
        }
    }
}
