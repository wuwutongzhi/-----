using System;
using VContainer;

namespace WWFrame.Managers.UIManager
{
    internal sealed class UIInstanceFactory
    {
        private readonly IObjectResolver _resolver;

        public UIInstanceFactory(IObjectResolver resolver)
        {
            _resolver = resolver;
        }

        // 仅提前设置 Host，View 的绑定留在后面（BindView）进行。
        // 当在 UIManager 内部、Pool.Get 之前需要返回 Presenter 时使用。
        internal UIPresenter CreatePresenter(Type presenterType, IUIElementHost host)
        {
            var presenter = (UIPresenter)Activator.CreateInstance(presenterType);
            _resolver.Inject(presenter);
            presenter.BindHost(host);
            return presenter;
        }
    }
}
