using WWFrame.Managers.UIManager;
using WWFrame.Services.ResourceService;
using System.Threading;
using System.Collections;
using Cysharp.Threading.Tasks;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VContainer;
using WWFrame;

public class UIManagerFlowTests
{
    public class V : UIView { }
    [UIPrefab("UI/Sample")]
    public class P : UIPagePresenter<V> { public bool Shown; protected internal override void OnAfterShow() => Shown = true; }

    // 用于重新 Show 测试：追踪 OnAfterShow / OnInitializeView 调用次数
    public class ReshowV : UIView { public int InitCount; public override void OnInitializeView() => InitCount++; }
    [UIPrefab("UI/ReshowSample")]
    public class ReshowP : UIPagePresenter<ReshowV> { public int ShowCount; protected internal override void OnAfterShow() => ShowCount++; }

    public class PopupV : UIView { }
    [UIPrefab("UI/SamplePopup")]
    public class PopupP : UIPopupPresenter<PopupV> { public bool Shown; protected internal override void OnAfterShow() => Shown = true; }

    [UIPrefab("UI/SamplePopup")]
    public class ModalP : UIModalPresenter<PopupV>
    {
        public int BackdropClicks { get; private set; }
        protected override void OnBackdropClicked() => BackdropClicks++;
    }

    [UIPrefab("UI/SamplePopup")]
    public sealed class KeepOpenModalP : ModalP
    {
        public override bool CloseOnBackdrop => false;
    }

    public class OverlayV : UIView { }
    [UIPrefab("UI/SampleOverlay")]
    public class OverlayP : UIOverlayPresenter<OverlayV> { public bool Shown; protected internal override void OnAfterShow() => Shown = true; }

    [UIPrefab("UI/SampleOverlay")]
    public sealed class DrawerP : OverlayP
    {
        public override UIOverlayArea Area => UIOverlayArea.Drawer;
    }

    // 用于 Page 替换 (A→B) 复现的第二个 Page 类型
    public class V2 : UIView { }
    [UIPrefab("UI/Sample2")]
    public class P2 : UIPagePresenter<V2> { public bool Shown; protected internal override void OnAfterShow() => Shown = true; }

    public class HideTrackV : UIView { public static int DestroyCount; protected override void OnDestroyView() => DestroyCount++; }
    [UIPrefab("UI/HideTrack")]
    public class HideTrackP : UIPagePresenter<HideTrackV>
    {
        public bool Shown; public bool AfterHideCalled;
        protected internal override void OnAfterShow() => Shown = true;
        protected internal override void OnAfterHide() => AfterHideCalled = true;
    }

    // 用于订阅解绑规范验证：OnBeforeShow 中订阅计数器，OnAfterHide 中解绑。
    public class SubV : UIView { public System.Action OnTick; public void Tick() => OnTick?.Invoke(); }
    [UIPrefab("UI/Sub")]
    public class SubP : UIPopupPresenter<SubV>
    {
        public static int TickHandlerCalls;
        private System.Action _handler;
        public bool Shown;
        protected internal override void OnAfterShow() => Shown = true;
        protected internal override void OnBeforeShow()
        {
            _handler = () => TickHandlerCalls++;
            View.OnTick += _handler;              // 订阅池化的 View 控件
        }
        protected internal override void OnAfterHide()
        {
            View.OnTick -= _handler;              // 规范：在 OnAfterHide 中解绑
            _handler = null;
        }
    }

    [UIPrefab("UI/Sub")]
    public class FailedSubP : SubP
    {
        protected internal override void OnBeforeShow()
        {
            base.OnBeforeShow();
            throw new System.InvalidOperationException("Expected show failure");
        }
    }

    [UnityTest]
    public IEnumerator should显示失败后解除订阅并允许复用View() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sub", _subPrefab);
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var manager = new UIManager(settings, new UIInstanceFactory(Substitute.For<IObjectResolver>()), resource);
        try
        {
            var failed = false;
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("Expected show failure"));
            var broken = manager.Popup<FailedSubP>();
            broken.OnShowFailed(_ => failed = true);
            await UniTask.WaitUntil(() => failed);
            Assert.That(((SubV)broken.ViewBase).OnTick, Is.Null);

            SubP.TickHandlerCalls = 0;
            var next = manager.Popup<SubP>();
            await UniTask.WaitUntil(() => next.Shown);
            Assert.That(next.ViewBase, Is.SameAs(broken.ViewBase));
            ((SubV)next.ViewBase).Tick();
            Assert.That(SubP.TickHandlerCalls, Is.EqualTo(1));
        }
        finally { manager.Dispose(); Object.Destroy(settings); }
    });

    private static void MapPrefab(IResourceService resource, string key, GameObject prefab)
    {
        resource.LoadAsync<GameObject>(key, Arg.Any<CancellationToken>())
            .Returns(_ => UniTask.FromResult(new ResourceLease<GameObject>(prefab)));
    }

    private GameObject _prefab;
    private GameObject _prefab2;
    private GameObject _popupPrefab;
    private GameObject _overlayPrefab;
    private GameObject _reshowPrefab;
    private GameObject _hideTrackPrefab;
    private GameObject _subPrefab;

    [SetUp] public void Setup()
    {
        _prefab = new GameObject("prefab", typeof(RectTransform));
        _prefab.AddComponent<V>();

        _prefab2 = new GameObject("prefab2", typeof(RectTransform));
        _prefab2.AddComponent<V2>();

        _popupPrefab = new GameObject("popupPrefab", typeof(RectTransform));
        _popupPrefab.AddComponent<PopupV>();

        _overlayPrefab = new GameObject("overlayPrefab", typeof(RectTransform));
        _overlayPrefab.AddComponent<OverlayV>();

        _reshowPrefab = new GameObject("reshowPrefab", typeof(RectTransform));
        _reshowPrefab.AddComponent<ReshowV>();

        _hideTrackPrefab = new GameObject("hideTrackPrefab", typeof(RectTransform));
        _hideTrackPrefab.AddComponent<HideTrackV>();

        _subPrefab = new GameObject("subPrefab", typeof(RectTransform));
        _subPrefab.AddComponent<SubV>();
    }

    [TearDown] public void Teardown()
    {
        Object.DestroyImmediate(_prefab);
        Object.DestroyImmediate(_prefab2);
        Object.DestroyImmediate(_popupPrefab);
        Object.DestroyImmediate(_overlayPrefab);
        Object.DestroyImmediate(_reshowPrefab);
        Object.DestroyImmediate(_hideTrackPrefab);
        Object.DestroyImmediate(_subPrefab);
    }

    [UnityTest]
    public IEnumerator shouldReachOnShowWhenPageCalled() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);

        var manager = new UIManager(settings, factory, resource);
        var p = manager.Page<P>();

        await UniTask.WaitUntil(() => p.Shown);
        Assert.IsTrue(p.Shown);

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator shouldBecomeTopOfStackWhenPopupCalled() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);

        var manager = new UIManager(settings, factory, resource);
        var p = manager.Popup<PopupP>();

        await UniTask.WaitUntil(() => p.Shown);
        Assert.IsTrue(p.Shown);

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator shouldNotifyModalOnBackdropClickAndRespectItsCloseSetting() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        using var manager = new UIManager(settings, new UIInstanceFactory(Substitute.For<IObjectResolver>()), resource);
        try
        {
            var page = manager.Page<P>();
            await UniTask.WaitUntil(() => page.Shown);
            var keepOpen = manager.Modal<KeepOpenModalP>();
            await UniTask.WaitUntil(() => keepOpen.ViewBase != null && keepOpen.ViewBase.gameObject.activeSelf);
            var backdrop = keepOpen.ViewBase.transform.parent.Find("[ModalBackdrop]").GetComponent<Button>();

            backdrop.onClick.Invoke();
            Assert.AreEqual(1, keepOpen.BackdropClicks);
            Assert.IsTrue(keepOpen.ViewBase.gameObject.activeSelf);
            Assert.IsTrue(backdrop.gameObject.activeSelf);
            Assert.IsFalse(page.ViewBase.InputEnabled);

            var dismiss = manager.Modal<ModalP>();
            await UniTask.WaitUntil(() => dismiss.ViewBase != null && dismiss.ViewBase.gameObject.activeSelf);
            backdrop.onClick.Invoke();
            await UniTask.WaitUntil(() => !dismiss.ViewBase.gameObject.activeSelf);

            Assert.AreEqual(1, dismiss.BackdropClicks);
            Assert.AreEqual(1, keepOpen.BackdropClicks);
            Assert.IsFalse(backdrop.gameObject.activeSelf);
            Assert.IsTrue(page.ViewBase.InputEnabled);
        }
        finally
        {
            Object.Destroy(settings);
        }
    });

    [UnityTest]
    public IEnumerator shouldRestoreInputAndDiscardViewWhenModalHideFails() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        using var manager = new UIManager(settings, new UIInstanceFactory(Substitute.For<IObjectResolver>()), resource);
        try
        {
            var transition = Substitute.For<IUITransition>();
            transition.ShowAsync(Arg.Any<RectTransform>(), Arg.Any<CancellationToken>()).Returns(UniTask.CompletedTask);
            transition.HideAsync(Arg.Any<RectTransform>(), Arg.Any<CancellationToken>())
                .Returns(_ => UniTask.FromException(new System.InvalidOperationException("Expected hide transition failure")));

            var page = manager.Page<P>();
            await UniTask.WaitUntil(() => page.Shown);
            var modal = manager.Modal<ModalP>().WithTransition(transition)
                .OnAfterHide(_ => throw new System.InvalidOperationException("Expected hide callback failure"));
            await UniTask.WaitUntil(() => modal.ViewBase != null && modal.ViewBase.gameObject.activeSelf);
            var oldView = modal.ViewBase;
            var backdrop = oldView.transform.parent.Find("[ModalBackdrop]").gameObject;
            Assert.IsFalse(page.ViewBase.InputEnabled);

            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("Expected hide transition failure"));
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("Expected hide callback failure"));
            modal.Hide();
            await UniTask.NextFrame();

            Assert.IsFalse(backdrop.activeSelf);
            Assert.IsTrue(page.ViewBase.InputEnabled);
            Assert.IsTrue(page.ViewBase.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.IsTrue(oldView == null, "关闭失败的 View 应销毁");

            var reopened = manager.Modal<ModalP>();
            await UniTask.WaitUntil(() => reopened.ViewBase != null && reopened.ViewBase.gameObject.activeSelf);
            Assert.AreNotSame(oldView, reopened.ViewBase);
        }
        finally
        {
            Object.Destroy(settings);
        }
    });

    [UnityTest]
    public IEnumerator shouldFinishAnInterruptedHideOnlyOnceWhenDisposed() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        using var manager = new UIManager(settings, new UIInstanceFactory(Substitute.For<IObjectResolver>()), resource);
        try
        {
            var hiding = false;
            var transition = Substitute.For<IUITransition>();
            transition.ShowAsync(Arg.Any<RectTransform>(), Arg.Any<CancellationToken>()).Returns(UniTask.CompletedTask);
            transition.HideAsync(Arg.Any<RectTransform>(), Arg.Any<CancellationToken>()).Returns(call =>
            {
                hiding = true;
                return UniTask.Delay(30000, ignoreTimeScale: true, cancellationToken: call.Arg<CancellationToken>(),
                    cancelImmediately: true);
            });

            var before = 0;
            var after = 0;
            var page = manager.Page<P>().WithTransition(transition)
                .OnBeforeHide(_ => before++).OnAfterHide(_ => after++);
            await UniTask.WaitUntil(() => page.Shown);
            var view = page.ViewBase;
            page.Hide();
            await UniTask.WaitUntil(() => hiding);

            manager.Dispose();
            await UniTask.NextFrame();

            Assert.AreEqual(1, before);
            Assert.AreEqual(1, after);
            Assert.IsTrue(view == null);
        }
        finally
        {
            Object.Destroy(settings);
        }
    });

    [UnityTest]
    public IEnumerator shouldKeepTheCurrentPageWhileReplacementLoadsAndWhenLoadingFails() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        var requested = false;
        var loading = new UniTaskCompletionSource<ResourceLease<GameObject>>();
        resource.LoadAsync<GameObject>("UI/Sample2", Arg.Any<CancellationToken>()).Returns(_ =>
        {
            requested = true;
            return loading.Task;
        });
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        using var manager = new UIManager(settings, new UIInstanceFactory(Substitute.For<IObjectResolver>()), resource);
        try
        {
            var closed = false;
            var page = manager.Page<P>().OnAfterHide(_ => closed = true);
            await UniTask.WaitUntil(() => page.Shown);
            var oldView = page.ViewBase;
            var failed = false;
            manager.Page<P2>().OnShowFailed(_ => failed = true);
            await UniTask.WaitUntil(() => requested);

            Assert.IsTrue(oldView.gameObject.activeInHierarchy);
            Assert.IsTrue(oldView.InputEnabled);
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("Expected page load failure"));
            loading.TrySetException(new System.InvalidOperationException("Expected page load failure"));
            await UniTask.WaitUntil(() => failed);

            Assert.IsFalse(closed);
            Assert.AreSame(oldView, page.ViewBase);
            Assert.IsTrue(oldView.gameObject.activeInHierarchy);
            Assert.IsTrue(oldView.InputEnabled);
            Assert.IsTrue(oldView.GetComponent<CanvasGroup>().blocksRaycasts);
        }
        finally
        {
            Object.Destroy(settings);
        }
    });

    [UnityTest]
    public IEnumerator shouldReachOnShowWhenOverlayCalled() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/SampleOverlay", _overlayPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);

        var manager = new UIManager(settings, factory, resource);
        var p = manager.Overlay<OverlayP>();

        await UniTask.WaitUntil(() => p.Shown);
        Assert.IsTrue(p.Shown);

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator shouldShowDrawerAboveWindowAndBlockItsInputUnderModal() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/SampleOverlay", _overlayPrefab);
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var factory = new UIInstanceFactory(Substitute.For<IObjectResolver>());
        using var manager = new UIManager(null, factory, resource);

        var window = manager.Overlay<OverlayP>();
        var drawer = manager.Overlay<DrawerP>();
        await UniTask.WaitUntil(() => window.Shown && drawer.Shown);

        var windowLayer = window.ViewBase.transform.parent;
        var drawerLayer = drawer.ViewBase.transform.parent;
        Assert.AreEqual("[Drawer]", drawerLayer.name);
        Assert.AreSame(windowLayer.parent, drawerLayer.parent);
        Assert.Less(windowLayer.GetSiblingIndex(), drawerLayer.GetSiblingIndex());
        Assert.IsTrue(drawer.ViewBase.InputEnabled);
        Assert.IsTrue(window.ViewBase.InputEnabled);

        var modal = manager.Modal<ModalP>();
        await UniTask.WaitUntil(() => modal.ViewBase != null && modal.ViewBase.gameObject.activeInHierarchy);
        Assert.IsFalse(drawer.ViewBase.InputEnabled);

        modal.Hide();
        await UniTask.WaitUntil(() => !modal.ViewBase.gameObject.activeInHierarchy);
        Assert.IsTrue(drawer.ViewBase.InputEnabled);
    });

    [UnityTest]
    public IEnumerator shouldCreateNewPresenterAndReuseViewFromPoolOnReshow() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/ReshowSample", _reshowPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var p = manager.Page<ReshowP>();
        await UniTask.WaitUntil(() => p.ShowCount >= 1);
        var view1 = p.ViewBase;
        Assert.AreEqual(1, ((ReshowV)view1).InitCount, "OnInitializeView 首次 1 次");

        p.Hide();
        await UniTask.WaitUntil(() => !view1.gameObject.activeSelf);

        var p2 = manager.Page<ReshowP>();
        Assert.AreNotSame(p, p2, "fresh presenter: 新实例");
        await UniTask.WaitUntil(() => p2.ShowCount >= 1);

        Assert.AreEqual(1, p2.ShowCount, "fresh presenter: ShowCount 从 1 开始");
        Assert.AreSame(view1, p2.ViewBase, "View 从对象池复用");
        Assert.AreEqual(1, ((ReshowV)p2.ViewBase).InitCount, "OnInitializeView 为物理 1 次（不被重复调用）");

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator shouldBlockLowerPageInputAndKeepPopupActiveOnPopupShown() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var page = manager.Page<P>();
        await UniTask.WaitUntil(() => page.Shown);
        Assert.IsTrue(page.ViewBase.InputEnabled, "无弹窗时 Page 输入激活");

        var popup = manager.Popup<PopupP>();
        await UniTask.WaitUntil(() => popup.Shown);
        Assert.IsFalse(page.ViewBase.InputEnabled, "弹窗显示时 Page 输入被拦截");
        Assert.IsTrue(popup.ViewBase.InputEnabled, "最上层弹窗输入激活");

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator should在弹窗显示时阻止AboveOverlay交互() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/SampleOverlay", _overlayPrefab);
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var overlay = manager.Overlay<OverlayP>();
        await UniTask.WaitUntil(() => overlay.Shown);

        var popup = manager.Popup<PopupP>();
        await UniTask.WaitUntil(() => popup.Shown);

        Assert.IsFalse(overlay.ViewBase.InputEnabled, "弹窗显示时阻止下层 Overlay 交互");

        manager.Dispose();
    });

    // 复现：使用 Fade 转场进行 Page 替换 (A→B) 时新的 Page 是否正常显示
    [UnityTest]
    public IEnumerator shouldSwitchToNewPageOnFadeTransitionPageReplacement() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        MapPrefab(resource, "UI/Sample2", _prefab2);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var fadeGo = new GameObject("fade", typeof(RectTransform), typeof(FadeTransition));
        var fade = fadeGo.GetComponent<FadeTransition>();
        TransitionTestHelpers.SetPrivate(fade, "_duration", 0.05f);

        var a = manager.Page<P>();
        a.WithTransition(fade);
        await UniTask.WaitUntil(() => a.Shown);
        Assert.IsTrue(a.Shown, "Page A 显示");

        var b = manager.Page<P2>();
        b.WithTransition(fade);
        // 挂起保护：若 3 秒内 B 未显示则视为挂起
        await UniTask.WhenAny(UniTask.WaitUntil(() => b.Shown), UniTask.Delay(3000));
        Assert.IsTrue(b.Shown, "Page 替换后 B 应当在 3 秒内显示（未显示视为 HideAsync 挂起）");

        manager.Dispose();
        Object.DestroyImmediate(fadeGo);
    });

    [UnityTest]
    public IEnumerator shouldStackWhenOpeningSameTypePopupTwice() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/SamplePopup", _popupPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var p1 = manager.Popup<PopupP>();
        await UniTask.WaitUntil(() => p1.Shown);
        var p2 = manager.Popup<PopupP>();
        await UniTask.WaitUntil(() => p2.Shown);

        Assert.AreNotSame(p1, p2, "相同类型也创建新实例");
        Assert.IsFalse(p1.ViewBase.InputEnabled, "下层弹窗输入被拦截");
        Assert.IsTrue(p2.ViewBase.InputEnabled, "上层弹窗输入激活");

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator shouldReplaceWithNewInstanceOnSameTypePageReRequest() => UniTask.ToCoroutine(async () =>
    {
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sample", _prefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var a = manager.Page<P>();
        await UniTask.WaitUntil(() => a.Shown);
        var viewA = a.ViewBase;

        var a2 = manager.Page<P>();
        await UniTask.WaitUntil(() => a2.Shown);

        Assert.AreNotSame(a, a2, "相同类型 Page 再次请求 = 新实例（刷新）");
        Assert.AreSame(viewA, a2.ViewBase, "先前 View 返还对象池后复用");

        manager.Dispose();
    });

    [UnityTest]
    public IEnumerator shouldFireOnAfterHideAndDestroyViewOnDispose() => UniTask.ToCoroutine(async () =>
    {
        HideTrackV.DestroyCount = 0;
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/HideTrack", _hideTrackPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        var p = manager.Page<HideTrackP>();
        await UniTask.WaitUntil(() => p.Shown);

        manager.Dispose();
        await UniTask.Yield(); // 生效 Object.Destroy

        Assert.IsTrue(p.AfterHideCalled, "Dispose 时激活的 presenter 触发 OnAfterHide");
        Assert.AreEqual(1, HideTrackV.DestroyCount, "销毁池化 View 时调用 OnDestroyView");
    });

    [UnityTest]
    public IEnumerator shouldNotHaveDuplicateHandlersOnViewWidgetWhenShowHideRepeated() => UniTask.ToCoroutine(async () =>
    {
        SubP.TickHandlerCalls = 0;
        var resource = Substitute.For<IResourceService>();
        MapPrefab(resource, "UI/Sub", _subPrefab);
        var resolver = Substitute.For<IObjectResolver>();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var factory = new UIInstanceFactory(resolver);
        var manager = new UIManager(settings, factory, resource);

        // 第 1 次 Show → Hide
        var s1 = manager.Popup<SubP>();
        await UniTask.WaitUntil(() => s1.Shown);
        var view = (SubV)s1.ViewBase;
        s1.Hide();
        await UniTask.WaitUntil(() => !view.gameObject.activeSelf);

        // 第 2 次 Show（复用相同 View）→ Tick 1 次
        var s2 = manager.Popup<SubP>();
        await UniTask.WaitUntil(() => s2.Shown);
        Assert.AreSame(view, s2.ViewBase, "基于 View 对象池复用前提");

        SubP.TickHandlerCalls = 0;
        view.Tick();
        Assert.AreEqual(1, SubP.TickHandlerCalls, "先前 presenter 订阅未残留，回调仅触发 1 次");

        manager.Dispose();
    });
}
