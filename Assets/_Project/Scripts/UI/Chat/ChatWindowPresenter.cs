using VContainer;
using WWChat;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Chat")]
    public sealed class ChatWindowPresenter : DesktopWindowPresenter<ChatWindowView>
    {
        [Inject] private ChatService _chatService;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            if (_chatService != null)
                View.BindService(_chatService);
        }

        protected override void Minimize()
        {
            _chatService?.CloseOpenChannel();
            base.Minimize();
        }

        protected override void OnAfterHide()
        {
            if (_chatService != null)
                _chatService.CloseOpenChannel();
            if (View != null)
                View.UnbindService();
            base.OnAfterHide();
        }
    }
}
