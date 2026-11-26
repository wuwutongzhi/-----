using WWFrame.Managers.UIManager;
using System.Collections.Generic;
using NUnit.Framework;
using WWFrame;

public class PresenterLifecycleTests
{
    private class V : UIView { }
    [UIPrefab("UI/Sample")]
    private class P : UIPagePresenter<V> { }

    [Test]
    public void shouldCallOnAfterShowSubscribersOnAfterShowFired()
    {
        var p = new P();
        var called = false;
        p.OnAfterShow(_ => called = true);

        p.Fire(UIPresenter.LifecycleEvent.AfterShow);

        Assert.IsTrue(called);
    }

    [Test]
    public void shouldCallOnBeforeShowSubscribersOnBeforeShowFired()
    {
        var p = new P();
        var called = false;
        p.OnBeforeShow(_ => called = true);

        p.Fire(UIPresenter.LifecycleEvent.BeforeShow);

        Assert.IsTrue(called);
    }

    [Test]
    public void shouldCallOnBeforeHideSubscribersOnBeforeHideFired()
    {
        var p = new P();
        var called = false;
        p.OnBeforeHide(_ => called = true);

        p.Fire(UIPresenter.LifecycleEvent.BeforeHide);

        Assert.IsTrue(called);
    }
}
