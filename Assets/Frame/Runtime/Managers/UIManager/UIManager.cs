using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWFrame.Services.ResourceService;

namespace WWFrame.Managers.UIManager
{
    public sealed class UIManager : IUIManager, IUIElementHost, IDisposable
    {
        private readonly UIInstanceFactory _factory;
        private readonly IResourceService _resources;
        private readonly UIRoot _root;
        private readonly UINavigationScope _navigation;
        private readonly OperationQueue _queue = new();
        private readonly List<UIPresenter> _popups = new();
        private readonly List<UIPresenter> _overlays = new();
        private readonly HashSet<UIPresenter> _active = new();
        private readonly HashSet<UIPresenter> _showStarted = new();
        private readonly Dictionary<Type, UIPresenter> _openWindows = new();
        private readonly int _maxOpenWindows;
        private UIPresenter _currentPage;
        private UIPresenter _currentModal;
        private UIPresenter _currentTooltip;
        private UIPresenter _hiding;
        private UIViewPool _pool;
        private GameObject _popupBackdrop;
        private bool _disposed;

        internal UIManager(UIManagerSettings settings, UIInstanceFactory factory, IResourceService resources)
        {
            _factory = factory;
            _resources = resources;
            _maxOpenWindows = settings != null ? settings.MaxOpenWindows : 0;
            _root = UIRoot.Create(settings);
            _navigation = _root.gameObject.AddComponent<UINavigationScope>();
            if (Application.isPlaying && settings != null && settings.PersistAcrossScenes)
                UnityEngine.Object.DontDestroyOnLoad(_root.gameObject);
            _root.ModalBackdropButton.gameObject.SetActive(false);
            _root.ModalBackdropButton.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            _root.ModalBackdropButton.onClick.AddListener(() =>
            {
                if (_currentModal is IModalBackdropHandler handler)
                    handler.HandleBackdropClick();
                else
                    _currentModal?.Hide();
            });
        }

        private UIViewPool Pool => _pool ??= new UIViewPool(_resources, _root.transform);

        public T Page<T>() where T : UIPresenter => EnqueueShow<T>(ShowPageAsync);
        public T Popup<T>() where T : UIPresenter => EnqueueShow<T>(ShowPopupAsync);
        public T Modal<T>() where T : UIPresenter => EnqueueShow<T>(ShowModalAsync);
        public T Tooltip<T>() where T : UIPresenter => EnqueueShow<T>(ShowTooltipAsync);
        public T Overlay<T>() where T : UIPresenter
        {
            var type = typeof(T);
            if (_maxOpenWindows == 0 || !typeof(IWindowPresenter).IsAssignableFrom(type))
                return EnqueueShow<T>(ShowOverlayAsync);

            if (_openWindows.TryGetValue(type, out var existing))
            {
                existing.Focus();
                return (T)existing;
            }

            return _openWindows.Count < _maxOpenWindows
                ? EnqueueShow<T>(ShowOverlayAsync, reserveWindow: true)
                : null;
        }

        public UniTask ReleaseGroupAsync(string group)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UIManager));
            if (string.IsNullOrWhiteSpace(group)) throw new ArgumentException("A UI group is required.", nameof(group));

            return _queue.EnqueueAndWait(() =>
            {
                var grouped = new List<UIPresenter>();
                foreach (var presenter in _active)
                    if (presenter.ResourceGroup == group) grouped.Add(presenter);

                foreach (var presenter in grouped)
                {
                    TeardownPresenter(presenter);
                    _active.Remove(presenter);
                    RemoveFromLayers(presenter);
                    _pool?.Release(presenter.ViewBase);
                }

                _pool?.ReleaseGroup(group);
                RefreshInputBlocking();
            });
        }

        private T EnqueueShow<T>(Func<UIPresenter, CancellationToken, UniTask> show, bool reserveWindow = false)
            where T : UIPresenter
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UIManager));
            var presenter = (T)_factory.CreatePresenter(typeof(T), this);
            if (reserveWindow) _openWindows.Add(typeof(T), presenter);
            _queue.Enqueue(async ct =>
            {
                // 调用者在本次调用返回后设置参数和生命周期回调。
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
                await show(presenter, ct);
            }, _ => HandleShowFailed(presenter));
            return presenter;
        }

        private async UniTask AcquireViewAsync(UIPresenter presenter, CancellationToken ct)
        {
            var registration = UIPrefabKeyResolver.GetRegistration(presenter.GetType());
            presenter.ResourceGroup = registration.Group ?? string.Empty;
            var view = await Pool.GetAsync(registration.Key, presenter.ResourceGroup, ct);
            if (view == null)
                throw new InvalidOperationException(
                    $"[UIManager] '{registration.Key}' View 加载失败（没有 Prefab 或缺少 UIView）。 ({presenter.GetType().Name})");

            presenter.BindView(view);
            presenter.OnInitialize();
            _active.Add(presenter);
        }

        private async UniTask ShowPageAsync(UIPresenter presenter, CancellationToken ct)
        {
            // 同一页面的刷新会复用原来的 View。
            if (_currentPage?.GetType() == presenter.GetType())
            {
                await HideAsync(_currentPage, ct);
            }

            await AcquireViewAsync(presenter, ct);
            if (_currentPage != null)
                await HideAsync(_currentPage, ct);

            _currentPage = presenter;
            await ShowAsync(presenter, _root.PageLayer, ct);
        }

        private async UniTask ShowOverlayAsync(UIPresenter presenter, CancellationToken ct)
        {
            await AcquireViewAsync(presenter, ct);
            var above = (presenter as IOverlayPlacement)?.Above ?? true;
            var area = (presenter as IOverlayPlacement)?.Area ?? UIOverlayArea.Window;
            var layer = above ? area switch
            {
                UIOverlayArea.HUD => _root.AboveOverlayHudLayer,
                UIOverlayArea.Floating => _root.AboveOverlayFloatingLayer,
                UIOverlayArea.Drawer => _root.AboveOverlayDrawerLayer,
                _ => _root.AboveOverlayWindowLayer
            } : _root.BelowOverlayLayer;
            _overlays.Add(presenter);
            await ShowAsync(presenter, layer, ct, installWindowBehaviour: presenter is IWindowPresenter);
        }

        private async UniTask ShowPopupAsync(UIPresenter presenter, CancellationToken ct)
        {
            await AcquireViewAsync(presenter, ct);
            _popups.Add(presenter);
            await ShowAsync(presenter, _root.PopupLayer, ct);
        }

        private async UniTask ShowModalAsync(UIPresenter presenter, CancellationToken ct)
        {
            if (_currentModal != null)
                await HideAsync(_currentModal, ct);

            await AcquireViewAsync(presenter, ct);
            _currentModal = presenter;
            await ShowAsync(presenter, _root.ModalLayer, ct);
        }

        private async UniTask ShowTooltipAsync(UIPresenter presenter, CancellationToken ct)
        {
            if (_currentTooltip != null)
                await HideAsync(_currentTooltip, ct);

            await AcquireViewAsync(presenter, ct);
            _currentTooltip = presenter;
            await ShowAsync(presenter, _root.TooltipLayer, ct);
        }

        private static void InstallWindowBehaviour(UIPresenter presenter)
        {
            var root = presenter.ViewBase.RectTransform;
            var focus = root.GetComponent<UIWindowFocus>() ?? root.gameObject.AddComponent<UIWindowFocus>();
            focus.Initialize(root);

            var titleBar = root.Find("Container/TitleBar") ?? root.Find("TitleBar");
            if (titleBar == null) return;

            var draggable = titleBar.GetComponent<UIDraggable>() ?? titleBar.gameObject.AddComponent<UIDraggable>();
            draggable.Initialize(root);
        }

        private async UniTask ShowAsync(
            UIPresenter presenter, Transform layer, CancellationToken ct, bool installWindowBehaviour = false)
        {
            presenter.ViewBase.RectTransform.SetParent(layer, false);
            if (installWindowBehaviour) InstallWindowBehaviour(presenter);
            if (_currentModal == presenter) _root.ModalBackdropButton.gameObject.SetActive(true);

            presenter.ViewBase.gameObject.SetActive(true); // 激活从对象池中取出的未激活 View
            presenter.ViewBase.Transition = presenter.TransitionOverride;
            _showStarted.Add(presenter);
            presenter.OnBeforeShow();
            RefreshInputBlocking();
            presenter.Fire(UIPresenter.LifecycleEvent.BeforeShow);
            await presenter.ViewBase.ShowAsync(ct);
            ct.ThrowIfCancellationRequested();
            presenter.OnAfterShow();
            presenter.Fire(UIPresenter.LifecycleEvent.AfterShow);
        }

        private async UniTask HideAsync(UIPresenter presenter, CancellationToken ct)
        {
            _hiding = presenter;
            var reusable = false;
            try
            {
                var beforeHideSucceeded = TryRunHideHook(presenter.OnBeforeHide);
                beforeHideSucceeded &= presenter.Fire(UIPresenter.LifecycleEvent.BeforeHide);
                ct.ThrowIfCancellationRequested();
                await presenter.ViewBase.HideAsync(ct);
                ct.ThrowIfCancellationRequested();
                reusable = beforeHideSucceeded;
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                Debug.LogException(exception);
            }
            finally
            {
                // Dispose 接管已取消的界面清理。
                if (!_disposed)
                {
                    reusable &= TeardownPresenter(presenter);
                    if (!_disposed && _active.Remove(presenter))
                    {
                        RemoveFromLayers(presenter);
                        if (reusable) Pool.Release(presenter.ViewBase);
                        else Pool.Discard(presenter.ViewBase);
                        RefreshInputBlocking();
                    }
                    _hiding = null;
                }
            }
        }

        private void RefreshInputBlocking()
        {
            var hasPopup = _popups.Count > 0;
            var blocksBackground = hasPopup || _currentModal != null;
            if (hasPopup) _popupBackdrop ??= _root.CreatePopupBackdrop();
            if (_popupBackdrop != null) _popupBackdrop.SetActive(hasPopup);

            if (_currentPage != null)
                _currentPage.ViewBase.InputEnabled = !blocksBackground;

            foreach (var overlay in _overlays)
                overlay.ViewBase.InputEnabled = !blocksBackground;

            for (int i = 0; i < _popups.Count; i++)
                _popups[i].ViewBase.InputEnabled = i == _popups.Count - 1;

            if (_currentModal != null)
                _currentModal.ViewBase.InputEnabled = !hasPopup;

            var foreground = hasPopup ? _popups[_popups.Count - 1] : _currentModal;
            _navigation.SetForeground(foreground?.ViewBase.RectTransform);
        }

        void IUIElementHost.RequestHide(UIPresenter presenter)
        {
            // Dispose 正在统一 teardown，回调中的 Hide 不得重新入队或修改活跃集合。
            if (_disposed) return;
            _queue.Enqueue(ct => _active.Contains(presenter) ? HideAsync(presenter, ct) : UniTask.CompletedTask);
        }

        void IUIElementHost.RequestFocus(UIPresenter presenter)
        {
            if (!_active.Contains(presenter) || presenter is not IWindowPresenter) return;
            presenter.ViewBase.GetComponent<UIWindowFocus>()?.Focus();
        }

        private void HandleShowFailed(UIPresenter presenter)
        {
            // OnBeforeShow 可能只执行了一部分；归还 View 前先撤销本次订阅。
            var reusable = _showStarted.Remove(presenter);
            if (reusable)
            {
                reusable = TryRunHideHook(presenter.OnBeforeHide);
                reusable &= TryRunHideHook(presenter.OnAfterHide);
            }
            _active.Remove(presenter);
            RemoveFromLayers(presenter);

            if (presenter.ViewBase != null)
            {
                if (reusable) Pool.Release(presenter.ViewBase);
                else Pool.Discard(presenter.ViewBase);
            }

            presenter.Fire(UIPresenter.LifecycleEvent.ShowFailed);
            RefreshInputBlocking();
        }

        private void RemoveFromLayers(UIPresenter presenter)
        {
            var type = presenter.GetType();
            if (_openWindows.TryGetValue(type, out var window) && window == presenter)
                _openWindows.Remove(type);
            if (_currentPage == presenter) _currentPage = null;
            if (_currentModal == presenter) _currentModal = null;
            if (_currentTooltip == presenter) _currentTooltip = null;
            if (_currentModal == null) _root.ModalBackdropButton.gameObject.SetActive(false);
            _popups.Remove(presenter);
            _overlays.Remove(presenter);
        }

        private bool TeardownPresenter(UIPresenter presenter)
        {
            if (!_showStarted.Remove(presenter)) return true;

            var succeeded = true;
            if (_hiding != presenter)
            {
                succeeded = TryRunHideHook(presenter.OnBeforeHide);
                succeeded &= presenter.Fire(UIPresenter.LifecycleEvent.BeforeHide);
            }
            succeeded &= TryRunHideHook(presenter.OnAfterHide);
            return presenter.Fire(UIPresenter.LifecycleEvent.AfterHide) && succeeded;
        }

        private static bool TryRunHideHook(Action hook)
        {
            try
            {
                hook();
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _queue.CancelAndClear();
            if (_navigation) _navigation.SetForeground(null);

            // 活跃 Presenter 的 teardown：不执行过渡动画，同步触发 OnBeforeHide -> OnAfterHide（注销订阅）。
            foreach (var presenter in _active)
                TeardownPresenter(presenter);

            _hiding = null;
            _active.Clear();
            _showStarted.Clear();
            _currentPage = null;
            _currentModal = null;
            _currentTooltip = null;
            _popups.Clear();
            _overlays.Clear();
            _openWindows.Clear();

            _pool?.Dispose();
            if (_root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_root.gameObject);
                else UnityEngine.Object.DestroyImmediate(_root.gameObject);
            }
        }
    }

    internal interface IOverlayPlacement
    {
        bool Above { get; }
        UIOverlayArea Area { get; }
    }

    public static class UIManagerVContainerExtensions
    {
        /// <summary>
        /// 将 UIManager 注册到容器中。
        /// 当前容器或父容器需要注册 <see cref="IResourceService"/>。
        /// </summary>
        public static void RegisterUIManager(this IContainerBuilder builder, UIManagerSettings settings)
        {
            builder.RegisterInstance(settings);
            builder.Register<UIInstanceFactory>(Lifetime.Singleton);
            builder.Register<UIManager>(Lifetime.Singleton).As<IUIManager>();
        }
    }
}
