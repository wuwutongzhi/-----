using Cysharp.Threading.Tasks;

namespace WWFrame.Managers.UIManager
{
    public interface IUIManager
    {
        T Page<T>() where T : UIPresenter;
        T Popup<T>() where T : UIPresenter;
        T Modal<T>() where T : UIPresenter;
        T Tooltip<T>() where T : UIPresenter;
        T Overlay<T>() where T : UIPresenter;
        UniTask ReleaseGroupAsync(string group);
    }
}
