using System;
using UnityEngine;
using WWChat;

namespace DesktopGame
{
    /// <summary>
    /// DesktopWindowView wrapper hosting the real-PNG QQChatAppView inside the Desktop OS window system.
    /// </summary>
    public sealed class ChatWindowView : DesktopWindowView
    {
        [SerializeField] private QQChatAppView _chatApp;
        [SerializeField] private GameObject _offlinePanel;

        public void SetOnline(bool online) => _offlinePanel.SetActive(!online);

        public QQChatAppView ChatApp => _chatApp;

        public void BindService(ChatService service)
        {
            if (_chatApp != null)
                _chatApp.BindService(service);
        }

        public void BindImageDownloadHandlers(Action<Sprite, string, Action<string>> onDownloadImage, Action onOpenDownloadsFolder)
        {
            if (_chatApp != null)
                _chatApp.SetImageDownloadHandlers(onDownloadImage, onOpenDownloadsFolder);
        }

        public void BindLinkHandler(Action<string> onOpenLink)
        {
            if (_chatApp != null)
                _chatApp.SetLinkHandler(onOpenLink);
        }

        public void UnbindService()
        {
            if (_chatApp != null)
                _chatApp.UnbindService();
        }
    }
}
