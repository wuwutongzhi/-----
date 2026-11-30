using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using WWWeb;

namespace DesktopGame
{
    public sealed class BrowserDownloadPage : WebPageView
    {
        private const string DownloadId = "wwweb.station-notes";

        [SerializeField] private Button _download;
        [SerializeField] private TMP_Text _status;

        [Inject] private ComputerFileSystemStore _files;

        private bool _open;
        private bool _processing;

        public override void OnPageEnter(WebPageContext context)
        {
            _open = true;
            _download.onClick.AddListener(Download);
            _files.Changed += RefreshStatus;
            RefreshStatus();
        }

        public override void OnPageExit()
        {
            _open = false;
            _download.onClick.RemoveListener(Download);
            _files.Changed -= RefreshStatus;
        }

        private void Download() => DownloadAsync().Forget();

        private async UniTask DownloadAsync()
        {
            if (_processing || _files.TryGetFile(DownloadId, out _))
                return;

            _processing = true;
            RefreshStatus();
            try
            {
                await _files.ClaimWebTextFileAsync(
                    DownloadId,
                    ComputerFileSystemStore.DownloadsId,
                    "电台巡检手册",
                    "【电台巡检手册】\n\n如果某一条信号突然中断，请先完成终端的频段校验。\n打开电台终端：desk.local/game");
            }
            finally
            {
                _processing = false;
                if (_open)
                    RefreshStatus();
            }
        }

        private void RefreshStatus()
        {
            bool claimed = _files.TryGetFile(DownloadId, out _);
            _download.interactable = !claimed && !_processing;
            _status.text = claimed ? "已领取。首次下载保存到「我的电脑 → 下载」。"
                : _processing ? "正在保存…" : "下载位置：我的电脑 → 下载";
        }
    }
}
