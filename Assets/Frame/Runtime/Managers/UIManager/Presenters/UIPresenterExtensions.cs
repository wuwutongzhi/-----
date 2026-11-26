using System;
using UnityEngine;

namespace WWFrame.Managers.UIManager
{
    public static class UIPresenterExtensions
    {
        public static T OnBeforeShow<T>(this T presenter, Action<T> callback) where T : UIPresenter
            => Listen(presenter, UIPresenter.LifecycleEvent.BeforeShow, callback);

        public static T OnAfterShow<T>(this T presenter, Action<T> callback) where T : UIPresenter
            => Listen(presenter, UIPresenter.LifecycleEvent.AfterShow, callback);

        public static T OnShowFailed<T>(this T presenter, Action<T> callback) where T : UIPresenter
            => Listen(presenter, UIPresenter.LifecycleEvent.ShowFailed, callback);

        public static T OnBeforeHide<T>(this T presenter, Action<T> callback) where T : UIPresenter
            => Listen(presenter, UIPresenter.LifecycleEvent.BeforeHide, callback);

        public static T OnAfterHide<T>(this T presenter, Action<T> callback) where T : UIPresenter
            => Listen(presenter, UIPresenter.LifecycleEvent.AfterHide, callback);

        public static T WithTransition<T>(this T presenter, IUITransition transition) where T : UIPresenter
        {
            presenter.SetTransitionOverride(transition);
            return presenter;
        }

        /// <summary>在绑定 View 前同步传入参数。访问 View 请使用显示生命周期回调。</summary>
        public static T With<T, TParams>(this T presenter, TParams parameters) where T : UIPresenter
        {
            if (presenter is IConfigurable<TParams> configurable)
            {
                configurable.Configure(parameters);
            }
            else
            {
                Debug.LogWarning($"[UIManager] {presenter.GetType().Name} 未实现 IConfigurable<{typeof(TParams).Name}>，无法应用 With(...) 参数。");
            }

            return presenter;
        }

        private static T Listen<T>(T presenter, UIPresenter.LifecycleEvent lifecycle, Action<T> callback)
            where T : UIPresenter
        {
            if (callback != null)
                presenter.Subscribe(lifecycle, _ => callback(presenter));

            return presenter;
        }
    }
}
