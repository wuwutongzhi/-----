using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Computer")]
    public sealed class ComputerPresenter : DesktopWindowPresenter<ComputerView>
    {
        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();
            View.ShowRoot();
            View.Home.onClick.AddListener(View.ShowRoot);
            View.Documents.onClick.AddListener(View.ShowDocuments);
            View.Downloads.onClick.AddListener(View.ShowDownloads);
            View.StartupMessage.onClick.AddListener(OpenStartupMessage);
            View.Note.onClick.AddListener(OpenNote);
            View.PetReadme.onClick.AddListener(OpenPetReadme);
        }

        protected override void OnAfterHide()
        {
            base.OnAfterHide();
            View.Home.onClick.RemoveListener(View.ShowRoot);
            View.Documents.onClick.RemoveListener(View.ShowDocuments);
            View.Downloads.onClick.RemoveListener(View.ShowDownloads);
            View.StartupMessage.onClick.RemoveListener(OpenStartupMessage);
            View.Note.onClick.RemoveListener(OpenNote);
            View.PetReadme.onClick.RemoveListener(OpenPetReadme);
        }

        private void OpenStartupMessage() => View.ShowFile(
            "我的电脑  /  开机留言.txt", "开机留言.txt",
            "桌面已经准备好了。\n\n以后，这里会住进一位新朋友。");

        private void OpenNote() => View.ShowFile(
            "我的电脑  /  文档  /  便笺.txt", "便笺.txt",
            "给桌上的小家伙留个位置。");

        private void OpenPetReadme() => View.ShowFile(
            "我的电脑  /  下载  /  桌宠说明.txt", "桌宠说明.txt",
            "桌宠尚未开放。");
    }
}
