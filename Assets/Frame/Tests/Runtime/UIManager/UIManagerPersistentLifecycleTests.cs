using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VContainer;
using WWFrame.Managers.UIManager;
using WWFrame.Services.ResourceService;

public class UIManagerPersistentLifecycleTests
{
    public sealed class WindowView : UIView { }

    [UIPrefab("A", Group = "Previous")]
    public sealed class WindowA : UIWindowPresenter<WindowView> { }

    [UIPrefab("B", Group = "Previous")]
    public sealed class WindowB : UIWindowPresenter<WindowView> { }

    [UIPrefab("A", Group = "Next")]
    public sealed class WindowC : UIWindowPresenter<WindowView> { }

    private GameObject _prefab;
    private UIManagerSettings _settings;
    private UIManager _manager;
    private readonly List<string> _released = new();

    [SetUp]
    public void SetUp()
    {
        _released.Clear();
        _prefab = new GameObject("Window prefab", typeof(RectTransform), typeof(WindowView));
        _settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var resources = Substitute.For<IResourceService>();
        resources.LoadAsync<GameObject>(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(call => UniTask.FromResult(new ResourceLease<GameObject>(_prefab,
                () => _released.Add(call.ArgAt<object>(0).ToString()))));
        typeof(UIManagerSettings).GetField("_maxOpenWindows", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(_settings, 2);
        _manager = new UIManager(_settings, new UIInstanceFactory(Substitute.For<IObjectResolver>()), resources);
    }

    [TearDown]
    public void TearDown()
    {
        _manager.Dispose();
        Object.DestroyImmediate(_prefab);
        Object.DestroyImmediate(_settings);
    }

    [UnityTest]
    public IEnumerator ReservesWindowSlotsAndFocusesAnExistingWindow() => UniTask.ToCoroutine(async () =>
    {
        var first = _manager.Overlay<WindowA>();
        var second = _manager.Overlay<WindowB>();
        Assert.That(_manager.Overlay<WindowA>(), Is.SameAs(first));
        Assert.That(_manager.Overlay<WindowC>(), Is.Null);

        await UniTask.WaitUntil(() => Visible(first) && Visible(second));
        Assert.That(second.ViewBase.transform.GetSiblingIndex(), Is.GreaterThan(first.ViewBase.transform.GetSiblingIndex()));
        Assert.That(_manager.Overlay<WindowA>(), Is.SameAs(first));
        Assert.That(first.ViewBase.transform.GetSiblingIndex(), Is.GreaterThan(second.ViewBase.transform.GetSiblingIndex()));

        var firstView = first.ViewBase;
        first.Hide();
        await UniTask.WaitUntil(() => !Visible(first));
        var reopened = _manager.Overlay<WindowA>();
        await UniTask.WaitUntil(() => Visible(reopened));
        Assert.That(reopened, Is.Not.SameAs(first));
        Assert.That(reopened.ViewBase, Is.SameAs(firstView));
    });

    [UnityTest]
    public IEnumerator ReleasesClosedAndVisibleViewsOnlyInTheRequestedGroup() => UniTask.ToCoroutine(async () =>
    {
        var first = _manager.Overlay<WindowA>();
        await UniTask.WaitUntil(() => Visible(first));
        first.Hide();
        await UniTask.WaitUntil(() => !Visible(first));

        var previousHidden = 0;
        var second = _manager.Overlay<WindowB>().OnAfterHide(_ => previousHidden++);
        var third = _manager.Overlay<WindowC>();
        await UniTask.WaitUntil(() => Visible(second) && Visible(third));
        var cachedView = first.ViewBase;
        var activeView = second.ViewBase;

        await _manager.ReleaseGroupAsync("Previous");
        await UniTask.NextFrame();

        Assert.That(previousHidden, Is.EqualTo(1));
        Assert.That(cachedView == null, Is.True);
        Assert.That(activeView == null, Is.True);
        Assert.That(Visible(third), Is.True);
        CollectionAssert.AreEquivalent(new[] { "A", "B" }, _released);

        var reopened = _manager.Overlay<WindowA>();
        await UniTask.WaitUntil(() => Visible(reopened));
        Assert.That(reopened.ViewBase, Is.Not.SameAs(third.ViewBase));
        Assert.That(second.ViewBase == null, Is.True);
    });

    private static bool Visible(UIPresenter presenter)
        => presenter != null && presenter.ViewBase != null && presenter.ViewBase.gameObject.activeSelf;
}
