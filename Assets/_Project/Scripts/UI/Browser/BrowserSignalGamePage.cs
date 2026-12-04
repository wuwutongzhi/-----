using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using WWWeb;

namespace DesktopGame
{
    public sealed class BrowserSignalGamePage : WebPageView
    {
        private const string RewardId = "wwweb.relay-frequency";
        private static readonly int[] SignalOrder = { 1, 2, 0 };

        [SerializeField] private Button _blue;
        [SerializeField] private Button _yellow;
        [SerializeField] private Button _red;
        [SerializeField] private TMP_Text _status;

        [Inject] private ComputerFileSystemStore _files;

        private int _correctCount;
        private bool _open;
        private bool _active;
        private bool _processing;
        private bool _saveFailed;

        public override bool AllowOuterScroll => false;

        public override void OnPageEnter(WebPageContext context)
        {
            _open = true;
            _blue.onClick.AddListener(PressBlue);
            _yellow.onClick.AddListener(PressYellow);
            _red.onClick.AddListener(PressRed);
            _files.Changed += RefreshStatus;
            RefreshStatus();
        }

        public override void OnPageActiveChanged(bool active)
        {
            _active = active;
            RefreshStatus();
        }

        public override void OnPageExit()
        {
            _open = false;
            _blue.onClick.RemoveListener(PressBlue);
            _yellow.onClick.RemoveListener(PressYellow);
            _red.onClick.RemoveListener(PressRed);
            _files.Changed -= RefreshStatus;
        }

        private void PressBlue() => PressSignal(0);
        private void PressYellow() => PressSignal(1);
        private void PressRed() => PressSignal(2);

        private void PressSignal(int signal)
        {
            if (!_active || _processing || _files.TryGetFile(RewardId, out _))
                return;

            _saveFailed = false;
            if (SignalOrder[_correctCount] != signal)
            {
                _correctCount = 0;
                _status.text = "频段顺序错误，已重置。请从最弱的信号开始。";
                return;
            }

            _correctCount++;
            if (_correctCount == SignalOrder.Length)
                AwardAsync().Forget();
            else
                RefreshStatus();
        }

        private async UniTask AwardAsync()
        {
            _processing = true;
            RefreshStatus();
            try
            {
                var claimed = await _files.ClaimWebTextFileAsync(
                    RewardId,
                    ComputerFileSystemStore.DesktopId,
                    "中继频率",
                    "【校验通过】\n\n中继频率：91.7 MHz。\n完整巡检手册：desk.local/downloads");
                _saveFailed = claimed == null;
            }
            finally
            {
                _processing = false;
                _correctCount = 0;
                if (_open)
                    RefreshStatus();
            }
        }

        private void RefreshStatus()
        {
            bool claimed = _files.TryGetFile(RewardId, out _);
            _blue.interactable = _yellow.interactable = _red.interactable = _active && !claimed && !_processing;
            _status.text = _processing ? "正在保存奖励…"
                : claimed ? "校验已通过。奖励「中继频率.txt」首次领取时保存到桌面。"
                : _saveFailed ? "奖励保存失败，请重新校验后重试。"
                : $"校验进度  {_correctCount} / {SignalOrder.Length}";
        }
    }
}
