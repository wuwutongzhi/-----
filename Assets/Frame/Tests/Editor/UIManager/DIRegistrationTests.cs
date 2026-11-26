using WWFrame.Managers.UIManager;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VContainer;
using WWFrame.Services.ResourceService;

public class DIRegistrationTests
{
    [Test]
    public void shouldCreateUIRootFromDemoPrefab()
    {
        var settings = AssetDatabase.LoadAssetAtPath<UIManagerSettings>(
            "Assets/Frame/Samples/OfflineAudioDemo/OfflineAudioDemoSettings.asset");
        Assert.IsNotNull(settings);
        var prefab = settings.RootPrefab;
        Assert.IsNotNull(prefab);

        var root = UIRoot.Create(settings);
        try
        {
            Assert.AreNotSame(prefab, root);
            Assert.AreEqual(prefab.name + "(Clone)", root.name);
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
