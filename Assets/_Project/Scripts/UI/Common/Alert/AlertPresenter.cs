using System;
using Cysharp.Threading.Tasks;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Alert")]
    public sealed class AlertPresenter : UIModalPresenter<AlertView>, IConfigurable<AlertPresenter.Message>
    {
        public readonly struct Message
        {
            public readonly string Title;
            public readonly string Body;
            public readonly Action Confirmed;

            public Message(string title, string body, Action confirmed)
            {
                Title = title;
                Body = body;
                Confirmed = confirmed;
            }
        }

        private Message _message;
        private bool _answered;

        public override bool CloseOnBackdrop => false;

        public static void Show(IUIManager ui, string title, string body, Action confirmed = null)
            => ui.Modal<AlertPresenter>().With(new Message(title, body, confirmed));

        public static void ShowPopup(IUIManager ui, string title, string body, Action confirmed = null)
            => ui.Popup<AlertPresenter>().With(new Message(title, body, confirmed));

        public void Configure(Message message) => _message = message;

        protected override void OnBeforeShow()
        {
            View.SetMessage(_message.Title, _message.Body);
            View.Cancel.onClick.AddListener(Cancel);
            View.Confirm.onClick.AddListener(Confirm);
        }

        protected override void OnAfterHide()
        {
            View.Cancel.onClick.RemoveListener(Cancel);
            View.Confirm.onClick.RemoveListener(Confirm);
        }

        private void Cancel() => Answer(false);
        private void Confirm() => Answer(true);

        private void Answer(bool confirmed)
        {
            if (_answered)
                return;

            _answered = true;
            if (confirmed && _message.Confirmed != null)
                this.OnAfterHide(_ => RunAfterHideAsync(_message.Confirmed).Forget());
            Hide();
        }

        private static async UniTaskVoid RunAfterHideAsync(Action action)
        {
            // UIManager restores background input after the hide callbacks.
            await UniTask.NextFrame();
            action();
        }
    }
}
