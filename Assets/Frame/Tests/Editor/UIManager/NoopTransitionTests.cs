using WWFrame.Managers.UIManager;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WWFrame;

public class NoopTransitionTests
{
    [UnityTest]
    public IEnumerator shouldCompleteImmediatelyForNoop() => UniTask.ToCoroutine(async () =>
    {
        var go = new GameObject("t", typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        IUITransition noop = new NoopTransition();

        await noop.ShowAsync(rt, CancellationToken.None);
        await noop.HideAsync(rt, CancellationToken.None);

        Assert.Pass();
        Object.DestroyImmediate(go);
    });
}
