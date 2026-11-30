using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWChat;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Chat")]
    public sealed class ChatWindowPresenter : DesktopWindowPresenter<ChatWindowView>
    {
        [Inject] private ChatService _chatService;
        [Inject] private ComputerFileSystemStore _fileSystem;
        [Inject] private DesktopOsOverlayHost _osOverlay;
        [Inject] private DesktopBrowserService _browser;
        [Inject] private DesktopNetworkService _network;
        [Inject] private IUIManager _ui;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.BindLinkHandler(target => _browser?.OpenInNewWindow(target));
            View.BindImageDownloadHandlers(DownloadChatImageToComputerDownloads, OpenDownloadsFolder);
            View.ChatApp.SetAddFriendHandler(ConfirmAddFriend);
            _network.Changed += OnNetworkChanged;
            OnNetworkChanged();
        }

        protected override void Minimize()
        {
            _chatService?.CloseOpenChannel();
            base.Minimize();
        }

        protected override void OnAfterHide()
        {
            _network.Changed -= OnNetworkChanged;
            if (_chatService != null)
                _chatService.CloseOpenChannel();
            if (View != null)
            {
                View.ChatApp.SetAddFriendHandler(null);
                View.BindLinkHandler(null);
                View.BindImageDownloadHandlers(null, null);
                View.UnbindService();
            }
            base.OnAfterHide();
        }

        private void ConfirmAddFriend(ChatChannel channel)
        {
            string name = _chatService.ResolveChannelTitle(channel);
            AlertPresenter.Show(_ui, "添加好友", $"确定添加「{name}」为好友吗？", () =>
            {
                if (_network.IsConnected && View != null && View.gameObject.activeInHierarchy)
                    _chatService.TryAddChannel(channel);
            });
        }

        private void OnNetworkChanged()
        {
            bool online = _network.IsConnected;
            View.SetOnline(online);
            if (online)
            {
                View.BindService(_chatService);
            }
            else
            {
                View.UnbindService();
                _chatService?.CloseOpenChannel();
            }
        }

        private void DownloadChatImageToComputerDownloads(Sprite sprite, string nameHint, Action<string> onCompleted)
        {
            DownloadChatImageAsync(sprite, nameHint, onCompleted).Forget();
        }

        private async UniTaskVoid DownloadChatImageAsync(Sprite sprite, string nameHint, Action<string> onCompleted)
        {
            if (!_network.IsConnected || sprite == null || _fileSystem == null)
            {
                onCompleted?.Invoke(null);
                return;
            }

            string spriteName = !string.IsNullOrWhiteSpace(sprite.name) ? sprite.name.Trim() : Guid.NewGuid().ToString("N");
            string imageKey = $"chat_img:{spriteName}";
            _osOverlay?.RegisterRuntimeSprite(imageKey, sprite);

            string desiredBase = string.IsNullOrWhiteSpace(nameHint) ? spriteName : nameHint.Trim();
            string subtitle = $"来自聊天下载 · {desiredBase}";

            var record = await _fileSystem.CreateImageFileAsync(
                ComputerFileSystemStore.DownloadsId,
                desiredBase,
                imageKey,
                subtitle,
                ComputerFileExtensions.Png);

            string fileName = record != null ? record.FullName : null;
            onCompleted?.Invoke(fileName);

            if (!string.IsNullOrEmpty(fileName) && _osOverlay != null)
            {
                _osOverlay.Notify(
                    "下载完成",
                    $"已保存到「我的电脑 / 下载」：{fileName}",
                    DesktopNotificationKind.Success,
                    onClicked: OpenDownloadsFolder,
                    actionHint: "点击打开下载目录",
                    duration: 4f);
            }
        }

        private void OpenDownloadsFolder()
        {
            _osOverlay?.OpenFolder(ComputerFileSystemStore.DownloadsId);
        }
    }
}
