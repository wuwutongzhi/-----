namespace WWFrame.Managers.UIManager
{
    internal interface IUIElementHost
    {
        void RequestHide(UIPresenter element);
        void RequestFocus(UIPresenter element);
    }

    /// <summary>
    /// 用于向 Presenter 注入参数的接口。<see cref="Configure"/> 会在 View 绑定前同步调用。
    /// </summary>
    /// <remarks>
    /// <b>注意：</b> <c>Configure</c> 中请勿访问 View —— 因为在调用时 View 可能尚未绑定。
    /// 仅保存传入的 params，对 View 的访问应在 <c>OnInitialize</c>/<c>OnBeforeShow</c> 中进行。
    /// </remarks>
    public interface IConfigurable<in TParams>
    {
        void Configure(TParams parameters);
    }
}
