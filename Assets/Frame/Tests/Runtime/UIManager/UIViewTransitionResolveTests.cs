using WWFrame.Managers.UIManager;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WWFrame;

public class UIViewTransitionResolveTests
{
    private sealed class ResolveTestView : UIView { }

    [UnityTest]
    public IEnumerator shouldResolveAttachedTransitionComponent() => UniTask.ToCoroutine(async () =>
    {
        var go = TransitionTestHelpers.NewUINode("view", typeof(CanvasGroup), typeof(FadeTransition), typeof(ResolveTestView));
        var cg = go.GetComponent<CanvasGroup>();
        cg.alpha = 0f;
        var fade = go.GetComponent<FadeTransition>();
        TransitionTestHelpers.SetPrivate(fade, "_duration", 0.05f);
        var view = go.GetComponent<ResolveTestView>();

        await view.ShowAsync(CancellationToken.None);

        Assert.AreEqual(1f, cg.alpha, 0.001f); // 已应用组件转场
        Object.DestroyImmediate(go);
    });

    [UnityTest]
    public IEnumerator shouldCompleteImmediatelyWithNoopWhenNoTransitionComponent() => UniTask.ToCoroutine(async () =>
    {
        var go = TransitionTestHelpers.NewUINode("view", typeof(CanvasGroup), typeof(ResolveTestView));
        var view = go.GetComponent<ResolveTestView>();

        await view.ShowAsync(CancellationToken.None); // 无异常即时完成

        Assert.Pass();
        Object.DestroyImmediate(go);
    });
}
