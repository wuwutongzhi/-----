using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWChat;

namespace DesktopGame
{
    internal sealed class DesktopPetAndChatCoordinator
    {
        private readonly DesktopAppLauncher _launcher;
        private readonly DesktopOsOverlayHost _osOverlay;
        private readonly ComputerFileSystemStore _fileSystem;
        private readonly PetWorldStage _petStage;
        private readonly DesktopPetGrowth _petGrowth;
        private readonly ChatService _chatService;
        private DesktopView _view;
        private int _viewVersion;
        private int _lastChatUnreadCount;

        public DesktopPetAndChatCoordinator(DesktopAppLauncher launcher, DesktopOsOverlayHost osOverlay,
            ComputerFileSystemStore fileSystem, PetWorldStage petStage, DesktopPetGrowth petGrowth, ChatService chatService)
        {
            _launcher = launcher;
            _osOverlay = osOverlay;
            _fileSystem = fileSystem;
            _petStage = petStage;
            _petGrowth = petGrowth;
            _chatService = chatService;
        }

        public void Attach(DesktopView view)
        {
            _view = view;
            if (_chatService == null)
                return;

            _lastChatUnreadCount = _chatService.TotalUnreadCount;
            _chatService.ChannelsChanged += OnChatChannelsChanged;
            _launcher.ChatClosed += RefreshChatUnread;
            RefreshChatUnread();
        }

        public void Detach()
        {
            if (_chatService != null)
            {
                _chatService.ChannelsChanged -= OnChatChannelsChanged;
                _launcher.ChatClosed -= RefreshChatUnread;
            }
            _view = null;
            _viewVersion++;
        }

        public bool IsPetSummoned() => _petStage != null && _petStage.IsSummoned;

        public bool HitTestPet(Vector2 screenPos) => _petStage != null && _petStage.HitTestScreenPoint(screenPos);

        public void OnArchiveFedToPet(string fileId) => FeedPetAsync(fileId).Forget();

        private async UniTask FeedPetAsync(string fileId)
        {
            if (_launcher.Pet == null || !IsPetSummoned() || !_fileSystem.TryGetFile(fileId, out var file))
                return;
            if (file.Kind != ComputerFileKind.Archive)
            {
                OnNonArchiveRejectedByPet(fileId, DraggedItemKind.File);
                return;
            }

            int viewVersion = _viewVersion;
            var result = await _petGrowth.FeedAsync(file);
            if (_view == null || viewVersion != _viewVersion)
                return;
            if (result.Accepted)
                _launcher.Pet?.ReceiveArchiveGift(result);
            if (_osOverlay != null)
                _osOverlay.Notify(result.Accepted ? "投喂成功" : "投喂提示", result.Message,
                    result.Accepted ? DesktopNotificationKind.Success : DesktopNotificationKind.Info);
            else
                _view?.ShowToast(result.Message);
        }

        public void OnNonArchiveRejectedByPet(string _, DraggedItemKind __)
        {
            const string speech = "唔…我只能接收打包好的压缩包 (.zip) 哦，先把符合条件的素材放进文件夹打包吧~";

            _launcher.Pet?.ReactToRejectedFile(speech);
            if (_osOverlay != null)
                _osOverlay.Notify("无法投喂", "只有打包后的压缩包 (.zip) 才能喂给桌宠！", DesktopNotificationKind.Error);
            else
                _view?.ShowToast("只有打包后的压缩包 (.zip) 才能喂给桌宠！");
        }

        private void OnChatChannelsChanged()
        {
            if (_chatService == null)
                return;

            int unread = _chatService.TotalUnreadCount;
            RefreshChatUnread();

            if (unread > _lastChatUnreadCount && !_launcher.IsChatOpen && _osOverlay != null)
            {
                _osOverlay.Notify(
                    "新聊天消息",
                    $"你有 {unread} 条未读消息",
                    DesktopNotificationKind.Chat,
                    onClicked: _launcher.OpenChat,
                    actionHint: "点击查看",
                    duration: 4.5f);
            }

            _lastChatUnreadCount = unread;
        }

        private void RefreshChatUnread()
        {
            if (_view != null && _chatService != null)
                _view.SetChatUnreadCount(_chatService.TotalUnreadCount);
        }

        public Sprite ResolveChatImageSprite(string imageKey)
        {
            if (string.IsNullOrEmpty(imageKey) || _chatService?.Database == null)
                return null;

            const string prefix = "chat_img:";
            if (!imageKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;

            string spriteName = imageKey.Substring(prefix.Length);
            if (string.IsNullOrEmpty(spriteName))
                return null;

            var db = _chatService.Database;
            if (db.Threads != null)
            {
                for (int t = 0; t < db.Threads.Count; t++)
                {
                    var thread = db.Threads[t];
                    if (thread?.Blocks == null) continue;
                    for (int b = 0; b < thread.Blocks.Count; b++)
                    {
                        var block = thread.Blocks[b];
                        if (block?.Messages == null) continue;
                        for (int m = 0; m < block.Messages.Count; m++)
                        {
                            var img = block.Messages[m]?.Image;
                            if (img != null && string.Equals(img.name, spriteName, StringComparison.OrdinalIgnoreCase))
                                return img;
                        }
                    }
                }
            }

            if (db.Reactions != null)
            {
                for (int r = 0; r < db.Reactions.Count; r++)
                {
                    var react = db.Reactions[r];
                    if (react?.Replies == null) continue;
                    for (int m = 0; m < react.Replies.Count; m++)
                    {
                        var img = react.Replies[m]?.Image;
                        if (img != null && string.Equals(img.name, spriteName, StringComparison.OrdinalIgnoreCase))
                            return img;
                    }
                }
            }

            if (db.Stamps != null)
            {
                for (int s = 0; s < db.Stamps.Count; s++)
                {
                    var sp = db.Stamps[s]?.Sprite;
                    if (sp != null && string.Equals(sp.name, spriteName, StringComparison.OrdinalIgnoreCase))
                        return sp;
                }
            }

            if (db.Contacts != null)
            {
                for (int c = 0; c < db.Contacts.Count; c++)
                {
                    var contact = db.Contacts[c];
                    if (contact == null) continue;
                    if (contact.DefaultAvatar != null && string.Equals(contact.DefaultAvatar.name, spriteName, StringComparison.OrdinalIgnoreCase))
                        return contact.DefaultAvatar;
                }
            }

            return null;
        }
    }
}
