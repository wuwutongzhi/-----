using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using WWFrame.Managers.UIManager;
using WWFrame.Services.ResourceService;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class UIViewPoolLifecycleTests
{
    private class CountingView : UIView
    {
        public int InitCount;
        public override void OnInitializeView() => InitCount++;
        public static int DestroyCount;
        protected override void OnDestroyView() => DestroyCount++;
    }

    private GameObject _prefab;
    private GameObject _parent;
    private IResourceService _resources;
    private UIViewPool _pool;
    private int _releaseCount;

    [SetUp]
    public void SetUp()
    {
        CountingView.DestroyCount = 0;
        _prefab = new GameObject("View", typeof(RectTransform), typeof(CountingView));
        _parent = new GameObject("Parent");
        _releaseCount = 0;
        _resources = Substitute.For<IResourceService>();
        _resources.LoadAsync<GameObject>("View").Returns(_ => CreateLease(_prefab));
        _pool = new UIViewPool(_resources, _parent.transform);
    }

    [TearDown]
    public void TearDown()
    {
        _pool.Dispose();
        Object.DestroyImmediate(_prefab);
        Object.DestroyImmediate(_parent);
    }

    [Test]
    public void shouldInitializeOnceAndReuseInactiveView()
    {
        var view = (CountingView)_pool.GetAsync("View").GetAwaiter().GetResult();
        Assert.IsFalse(view.gameObject.activeSelf);
        view.gameObject.SetActive(true);
        _pool.Release(view);
        Assert.IsFalse(view.gameObject.activeSelf);
        Assert.AreSame(view, _pool.GetAsync("View").GetAwaiter().GetResult());
        Assert.AreEqual(1, view.InitCount);
        _ = _resources.Received(1).LoadAsync<GameObject>("View", Arg.Any<CancellationToken>());
    }

    [Test]
    public void shouldDestroyRentedAndIdleViewsAndReleasePrefab()
    {
        var rented = _pool.GetAsync("View").GetAwaiter().GetResult();
        var idle = _pool.GetAsync("View").GetAwaiter().GetResult();
        _pool.Release(idle);
        _pool.Dispose();

        Assert.IsTrue(rented == null);
        Assert.IsTrue(idle == null);
        Assert.AreEqual(2, CountingView.DestroyCount);
        Assert.AreEqual(1, _releaseCount);
    }

    [Test]
    public void shouldReleasePrefabWithoutAView()
    {
        _resources.LoadAsync<GameObject>("Invalid").Returns(_ => CreateLease(_parent));

        Assert.IsNull(_pool.GetAsync("Invalid").GetAwaiter().GetResult());
        Assert.AreEqual(1, _releaseCount);
    }

    [Test]
    public void shouldReleasePrefabThatFinishesAfterPoolDisposal()
    {
        var loading = new UniTaskCompletionSource<ResourceLease<GameObject>>();
        _resources.LoadAsync<GameObject>("Pending").Returns(loading.Task);
        var view = _pool.GetAsync("Pending");

        _pool.Dispose();
        loading.TrySetResult(new ResourceLease<GameObject>(_prefab, () => _releaseCount++));

        Assert.Throws<ObjectDisposedException>(() => view.GetAwaiter().GetResult());
        Assert.AreEqual(1, _releaseCount);
        Assert.AreEqual(0, CountingView.DestroyCount);
    }

    private UniTask<ResourceLease<GameObject>> CreateLease(GameObject prefab) =>
        UniTask.FromResult(new ResourceLease<GameObject>(prefab, () => _releaseCount++));
}
