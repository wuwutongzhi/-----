using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWFrame.Managers.UIManager
{
    public abstract class UIPresenter
    {
        public enum LifecycleEvent { BeforeShow, AfterShow, ShowFailed, BeforeHide, AfterHide }

        internal UIView ViewBase { get; private set; }
        internal IUIElementHost Host { get; private set; }
        internal IUITransition TransitionOverride { get; private set; }
        internal string ResourceGroup { get; set; }

        private Dictionary<LifecycleEvent, List<Action<UIPresenter>>> _subscribers;

        // 用于稍后绑定 View（Host 已在创建时预先设置）
        internal void BindHost(IUIElementHost host) => Host = host;
        internal void BindView(UIView view) => ViewBase = view;

        internal void Subscribe(LifecycleEvent ev, Action<UIPresenter> handler)
        {
            if (handler == null) return;

            _subscribers ??= new();

            if (!_subscribers.TryGetValue(ev, out var list)) 
            { 
                list = new(); 
                _subscribers[ev] = list; 
            }

            list.Add(handler);
        }

        internal bool Fire(LifecycleEvent ev)
        {
            if (_subscribers == null || !_subscribers.TryGetValue(ev, out var list)) return true;

            var succeeded = true;
            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    list[i](this);
                }
                catch (Exception exception)
                {
                    succeeded = false;
                    Debug.LogException(exception);
                }
            }

            return succeeded;
        }

        internal void SetTransitionOverride(IUITransition t) => TransitionOverride = t;

        // 生命周期钩子
        protected internal virtual void OnInitialize() { }
        protected internal virtual void OnBeforeShow() { }
        protected internal virtual void OnAfterShow() { }
        protected internal virtual void OnBeforeHide() { }
        protected internal virtual void OnAfterHide() { }

        // 命令
        public void Hide() => Host?.RequestHide(this);
        public void Focus() => Host?.RequestFocus(this);
    }

    public abstract class UIPresenter<TView> : UIPresenter where TView : UIView
    {
        protected TView View => (TView)ViewBase;
    }
}
