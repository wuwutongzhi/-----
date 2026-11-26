using WWFrame.Managers.UIManager;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;
using WWFrame;

public class SlideTransitionTests
{
    private static SlideTransition NewSlide(out GameObject root, out RectTransform content, out Image bg)
    {
        root = TransitionTestHelpers.NewUINode("slide", typeof(SlideTransition));
        var contentGo = TransitionTestHelpers.NewUINode("content");
        content = (RectTransform)contentGo.transform;
        content.SetParent(root.transform, false);
        content.sizeDelta = new Vector2(200, 200);
        content.anchoredPosition = Vector2.zero;

        var bgGo = TransitionTestHelpers.NewUINode("bg", typeof(Image));
        bg = bgGo.GetComponent<Image>();
        bgGo.transform.SetParent(root.transform, false);

        var slide = root.GetComponent<SlideTransition>();
        TransitionTestHelpers.SetPrivate(slide, "_duration", 0.05f);
        return slide;
    }

    [UnityTest]
    public IEnumerator shouldMoveContentToHomeAndSetBgAlpha1OnShowCompleted() => UniTask.ToCoroutine(async () =>
    {
        var slide = NewSlide(out var root, out var content, out var bg);
        TransitionTestHelpers.SetPrivate(slide, "_content", content);
        TransitionTestHelpers.SetPrivate(slide, "_background", bg);

        await slide.ShowAsync((RectTransform)root.transform, CancellationToken.None);

        Assert.AreEqual(Vector2.zero, content.anchoredPosition);
        Assert.AreEqual(1f, bg.color.a, 0.001f);
        Object.DestroyImmediate(root);
    });

    [UnityTest]
    public IEnumerator shouldFadeBackgroundToDesignAlphaOnShowCompleted() => UniTask.ToCoroutine(async () =>
    {
        var slide = NewSlide(out var root, out var content, out var bg);
        bg.color = new Color(0f, 0f, 0f, 0.6f); // 半透明 dim 背景
        TransitionTestHelpers.SetPrivate(slide, "_content", content);
        TransitionTestHelpers.SetPrivate(slide, "_background", bg);

        await slide.ShowAsync((RectTransform)root.transform, CancellationToken.None);

        Assert.AreEqual(0.6f, bg.color.a, 0.001f); // 到设计 Alpha(0.6) 而非 1
        Object.DestroyImmediate(root);
    });

    [UnityTest]
    public IEnumerator shouldRestoreContentToHomeAndSetBgAlpha0OnHideCompleted() => UniTask.ToCoroutine(async () =>
    {
        var slide = NewSlide(out var root, out var content, out var bg);
        TransitionTestHelpers.SetPrivate(slide, "_content", content);
        TransitionTestHelpers.SetPrivate(slide, "_background", bg);

        await slide.HideAsync((RectTransform)root.transform, CancellationToken.None);

        Assert.AreEqual(Vector2.zero, content.anchoredPosition);
        Assert.AreEqual(0f, bg.color.a, 0.001f);
        Object.DestroyImmediate(root);
    });

    [UnityTest]
    public IEnumerator shouldSkipFadeAndMoveContentOnlyWhenBackgroundIsNull() => UniTask.ToCoroutine(async () =>
    {
        var slide = NewSlide(out var root, out var content, out var bg);
        TransitionTestHelpers.SetPrivate(slide, "_content", content);
        // 未注入 _background

        await slide.ShowAsync((RectTransform)root.transform, CancellationToken.None);

        Assert.AreEqual(Vector2.zero, content.anchoredPosition);
        Object.DestroyImmediate(root);
    });

    [UnityTest]
    public IEnumerator shouldUseRootAsMoveTargetWhenContentIsNull() => UniTask.ToCoroutine(async () =>
    {
        var slide = NewSlide(out var root, out var content, out var bg);
        var rootRt = (RectTransform)root.transform;
        rootRt.sizeDelta = new Vector2(100, 100);
        rootRt.anchoredPosition = Vector2.zero;
        // 未注入 _content, _background

        await slide.ShowAsync(rootRt, CancellationToken.None);

        Assert.AreEqual(Vector2.zero, rootRt.anchoredPosition);
        Object.DestroyImmediate(root);
    });
}
