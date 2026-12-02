using WWFrame.Managers.UIManager;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VContainer;
using WWFrame.Services.ResourceService;

public class DIRegistrationTests
{
    [TestCase("Assets/_Project/Config/UIManagerSettings.asset")]
    [TestCase("Assets/_Project/Config/DesktopUIManagerSettings.asset")]
    public void shouldCreateUIRootFromConfiguredPrefab(string settingsPath)
    {
        var settings = AssetDatabase.LoadAssetAtPath<UIManagerSettings>(settingsPath);
        Assert.IsNotNull(settings);
        var prefab = settings.RootPrefab;
        Assert.IsNotNull(prefab);
        Assert.IsNotNull(prefab.AboveOverlayDrawerLayer);

        var root = UIRoot.Create(settings);
        try
        {
            Assert.AreNotSame(prefab, root);
            Assert.AreEqual(prefab.name + "(Clone)", root.name);
            Assert.AreSame(root.AboveOverlayWindowLayer.parent, root.AboveOverlayDrawerLayer.parent);
            Assert.Less(root.AboveOverlayWindowLayer.GetSiblingIndex(), root.AboveOverlayDrawerLayer.GetSiblingIndex());
            Assert.Less(root.AboveOverlayDrawerLayer.parent.GetSiblingIndex(), root.ModalLayer.GetSiblingIndex());
            Assert.IsTrue(root.PopupLayer.IsChildOf(root.transform));
            Assert.IsTrue(root.ModalBackdropButton.transform.IsChildOf(root.ModalLayer));
            Assert.AreEqual(prefab.GetComponent<Canvas>().renderMode, root.GetComponent<Canvas>().renderMode);
        }
        finally
        {
            Object.DestroyImmediate(root.gameObject);
        }
    }

    [Test]
    public void shouldCreateDrawerLayerWhenRootPrefabHasNoDrawerReference()
    {
        var prefab = UIRoot.CreateDefault();
        Object.DestroyImmediate(prefab.AboveOverlayDrawerLayer.gameObject);

        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        var serializedSettings = new SerializedObject(settings);
        serializedSettings.FindProperty("_rootPrefab").objectReferenceValue = prefab;
        serializedSettings.ApplyModifiedPropertiesWithoutUndo();

        UIRoot root = null;
        try
        {
            root = UIRoot.Create(settings);
            Assert.AreSame(root.AboveOverlayWindowLayer.parent, root.AboveOverlayDrawerLayer.parent);
            Assert.AreEqual(root.AboveOverlayWindowLayer.GetSiblingIndex() + 1, root.AboveOverlayDrawerLayer.GetSiblingIndex());
            Assert.IsNull(prefab.AboveOverlayLayer.Find("[Drawer]"));
        }
        finally
        {
            if (root != null)
                Object.DestroyImmediate(root.gameObject);
            Object.DestroyImmediate(prefab.gameObject);
            Object.DestroyImmediate(settings);
        }
    }

    [Test]
    public void shouldResolveSceneUIManagerWithRegisteredResourceService()
    {
        var builder = new ContainerBuilder();
        var settings = ScriptableObject.CreateInstance<UIManagerSettings>();
        try
        {
            builder.Register<IResourceService, AddressablesResourceService>(Lifetime.Singleton);
            builder.RegisterUIManager(settings);

            using var container = builder.Build();
            var ui = container.Resolve<IUIManager>();
            Assert.IsNotNull(ui);
            Assert.AreSame(ui, container.Resolve<IUIManager>());
        }
        finally
        {
            Object.DestroyImmediate(settings);
        }
    }
}
