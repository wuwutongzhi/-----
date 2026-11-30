using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class BroadbandView : UIView
    {
        [SerializeField] private TMP_Text _status;
        [SerializeField] private TMP_Text _error;
        [SerializeField] private TMP_InputField _password;
        [SerializeField] private TMP_Text _actionLabel;
        [SerializeField] private Button _action;
        [SerializeField] private Button _close;

        public TMP_InputField Password => _password;
        public Button Action => _action;
        public Button Close => _close;

        public void Render(DesktopNetworkService network, bool busy)
        {
            _status.text = !network.IsReady ? "正在读取宽带配置…"
                : !network.IsLineAvailable ? "宽带线路中断，请等待恢复。"
                : network.IsConnected ? "宽带已连接。"
                : network.NeedsPassword ? "初始密码见「我的电脑」中的《宽带开通单》。"
                : "宽带已断开，可直接重新连接。";
            bool showPassword = network.IsReady && network.IsLineAvailable && network.NeedsPassword;
            _password.gameObject.SetActive(showPassword);
            _password.interactable = !busy;
            _actionLabel.text = network.IsConnected ? "断开" : "连接";
            _action.interactable = network.IsReady && network.IsLineAvailable && !busy;
            _close.interactable = !busy;
        }

        public void SetError(string error) => _error.text = error;
    }
}
