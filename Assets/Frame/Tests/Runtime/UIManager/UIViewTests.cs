using WWFrame.Managers.UIManager;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using WWFrame;

public class UIViewTests
{
    private class TestView : UIView { }

    [TestCase(true)]
    [TestCase(false)]
    public void shouldRestorePointerInputWithoutChangingCanvasGroupInteractable(bool blocksRaycasts)
    {
        var go = new GameObject("v", typeof(RectTransform), typeof(CanvasGroup));
        var view = go.AddComponent<TestView>();
        var group = go.GetComponent<CanvasGroup>();
        group.blocksRaycasts = blocksRaycasts;

        view.InputEnabled = false;
        Assert.IsFalse(view.InputEnabled);
        Assert.IsFalse(group.blocksRaycasts);
        Assert.IsTrue(group.interactable);

        view.InputEnabled = true;
        Assert.IsTrue(view.InputEnabled);
        Assert.AreEqual(blocksRaycasts, group.blocksRaycasts);
        Assert.IsTrue(group.interactable);

        Object.DestroyImmediate(go);
    }

    [UnityTest]
    public IEnumerator shouldKeepModalNavigationInForegroundAndRestoreSelection() => UniTask.ToCoroutine(async () =>
    {
        var oldEventSystem = EventSystem.current;
        var events = new GameObject("Test EventSystem").AddComponent<EventSystem>();
        EventSystem.current = events;
        var background = new GameObject("Background", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
        var foreground = new GameObject("Modal", typeof(RectTransform), typeof(Button)).GetComponent<Button>();
        var navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = background };
        foreground.navigation = navigation;
        events.SetSelectedGameObject(background.gameObject);
        var scope = events.gameObject.AddComponent<UINavigationScope>();

        try
        {
            scope.SetForeground(foreground.transform);
            Assert.AreSame(foreground.gameObject, events.currentSelectedGameObject);
            Assert.AreEqual(Navigation.Mode.None, background.navigation.mode);
            Assert.IsTrue(background.IsInteractable());
            Assert.IsNull(foreground.navigation.selectOnLeft);
            events.SetSelectedGameObject(null);
            await UniTask.NextFrame(PlayerLoopTiming.PostLateUpdate);
            Assert.AreSame(foreground.gameObject, events.currentSelectedGameObject);

            scope.SetForeground(null);
            Assert.AreSame(background.gameObject, events.currentSelectedGameObject);
            Assert.AreEqual(Navigation.Mode.Automatic, background.navigation.mode);
            Assert.AreSame(background, foreground.navigation.selectOnLeft);
        }
        finally
        {
            scope.SetForeground(null);
            Object.DestroyImmediate(background.gameObject);
            Object.DestroyImmediate(foreground.gameObject);
            Object.DestroyImmediate(events.gameObject);
            if (oldEventSystem) EventSystem.current = oldEventSystem;
        }
    });

    [UnityTest]
    public IEnumerator shouldApplyTransitionOverrideToBothShowAsyncAndHideAsync() => UniTask.ToCoroutine(async () =>
    {
        var go = new GameObject("v", typeof(RectTransform), typeof(CanvasGroup));
        var view = go.AddComponent<TestView>();

        var transition = Substitute.For<IUITransition>();
        transition.ShowAsync(Arg.Any<RectTransform>(), Arg.Any<CancellationToken>()).Returns(UniTask.CompletedTask);
        transition.HideAsync(Arg.Any<RectTransform>(), Arg.Any<CancellationToken>()).Returns(UniTask.CompletedTask);

        view.Transition = transition;
        await view.ShowAsync(default);
        await view.HideAsync(default);

        _ = transition.Received(1).ShowAsync(view.RectTransform, Arg.Any<CancellationToken>());
        _ = transition.Received(1).HideAsync(view.RectTransform, Arg.Any<CancellationToken>());

        Object.DestroyImmediate(go);
    });
}
