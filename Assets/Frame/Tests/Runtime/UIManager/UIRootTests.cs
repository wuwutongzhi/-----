using WWFrame.Managers.UIManager;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using WWFrame;

public class UIRootTests
{
    [Test]
    public void shouldCreateDefaultLayersInRenderingOrder()
    {
        var root = UIRoot.CreateDefault();
        try
        {
            Assert.AreEqual(0, root.PageLayer.GetSiblingIndex());
            Assert.AreEqual(1, root.BelowOverlayLayer.GetSiblingIndex());
            Assert.AreSame(root.AboveOverlayHudLayer.parent, root.AboveOverlayWindowLayer.parent);
            Assert.AreEqual(2, root.AboveOverlayHudLayer.parent.GetSiblingIndex());
            Assert.Less(root.AboveOverlayHudLayer.GetSiblingIndex(), root.AboveOverlayWindowLayer.GetSiblingIndex());
            Assert.AreSame(root.AboveOverlayWindowLayer.parent, root.AboveOverlayDrawerLayer.parent);
            Assert.Less(root.AboveOverlayWindowLayer.GetSiblingIndex(), root.AboveOverlayDrawerLayer.GetSiblingIndex());
            Assert.AreEqual(3, root.ModalLayer.GetSiblingIndex());
            Assert.AreEqual(4, root.PopupLayer.GetSiblingIndex());
            Assert.AreEqual(5, root.TooltipLayer.GetSiblingIndex());
        }
        finally
        {
            Object.DestroyImmediate(root.gameObject);
        }
    }

    [Test]
    public void shouldConfigureCanvasScalerWithScaleWithScreenSizeExpandAndReferenceResolution()
    {
        var root = UIRoot.CreateDefault(new Vector2(1080, 1920));
        var scaler = root.GetComponent<CanvasScaler>();

        Assert.AreEqual(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
        Assert.AreEqual(CanvasScaler.ScreenMatchMode.Expand, scaler.screenMatchMode);
        Assert.AreEqual(new Vector2(1080, 1920), scaler.referenceResolution);

        Object.DestroyImmediate(root.gameObject);
    }

    [TestCase(RenderMode.ScreenSpaceOverlay)]
    [TestCase(RenderMode.ScreenSpaceCamera)]
    public void should根据设置配置Canvas渲染模式(RenderMode renderMode)
    {
        GameObject cameraGO = null;
        if (renderMode == RenderMode.ScreenSpaceCamera)
        {
            cameraGO = new GameObject("[TestMainCamera]", typeof(Camera));
            cameraGO.tag = "MainCamera";
        }

        var root = UIRoot.CreateDefault(renderMode: renderMode);
        try
        {
            var canvas = root.GetComponent<Canvas>();

            Assert.AreEqual(renderMode, canvas.renderMode);
            if (renderMode == RenderMode.ScreenSpaceCamera)
                Assert.AreSame(Camera.main, canvas.worldCamera);
        }
        finally
        {
            Object.DestroyImmediate(root.gameObject);
            if (cameraGO != null)
                Object.DestroyImmediate(cameraGO);
        }
    }
}
