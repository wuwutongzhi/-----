# WWFrame 接入指南

WWFrame 为模板提供 VContainer 组装的 UIManager 和 Addressables 资源服务。按游戏需要从 [Main.unity](../_Project/Scenes/Main.unity) 的 `_Context` 接入。目录和任务入口见 [根目录 AGENTS.md](../../AGENTS.md)。项目音频接入见 [WWAudio 手册](../Plugins/WWAudio/README.md)。

## 1. 注册框架与游戏启动入口

在 `Assets/_Project/Scripts/Bootstrap/GameLifetimeScope.cs` 创建当前游戏的 Scope，挂到 `Main` 的 `_Context`。在 Inspector 绑定 [UIManagerSettings](../_Project/Config/UIManagerSettings.asset)。UI 设置已引用框架 Canvas。使用 UI 时保留已有的 `EventSystem` 和输入模块。

```csharp
using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWFrame.Managers.UIManager;
using WWFrame.Services.ResourceService;

public sealed class GameLifetimeScope : LifetimeScope
{
    [SerializeField] private UIManagerSettings _uiSettings;

    protected override void Configure(IContainerBuilder builder)
    {
        builder.Register<IResourceService, AddressablesResourceService>(Lifetime.Singleton);
        builder.RegisterUIManager(_uiSettings);
    }
}
```

UIManager 依赖当前或父 Scope 中的 `IResourceService`。

需要在启动时打开第 2 节的首屏时，在 `Configure` 中加上 `builder.RegisterEntryPoint<GameStartup>();`，并实现 `GameStartup.cs`。

```csharp
using VContainer.Unity;
using WWFrame.Managers.UIManager;

public sealed class GameStartup : IStartable
{
    private readonly IUIManager _ui;

    public GameStartup(IUIManager ui)
    {
        _ui = ui;
    }

    public void Start()
    {
        _ui.Page<MainMenuPresenter>();
    }
}
```

Scope 决定服务的生命周期。要跨场景共享服务时，应把它们注册在跨场景存活的父 Scope，由需要它们的场景 Scope 继承。UIManager 跨场景时，还须启用 `UIManagerSettings.PersistAcrossScenes` 并为场景专用 UI 约定释放时机。

## 2. UI 从 Prefab 接到界面流程

1. 在 `Assets/_Project/Prefabs/UI/MainMenu/` 创建 `MainMenuUIView.prefab`。根节点挂载 `MainMenuUIView`，在 Prefab 内完成布局和 Inspector 绑定。
2. 把 Prefab 加到 Addressables 的 `Game Local` 组，设 Address 为 `Game/UI/MainMenu`。在 `Assets/_Project/Scripts/UI/MainMenu/` 分别创建对应脚本。
3. 在业务入口注入 `IUIManager`，调用 `Page<MainMenuPresenter>()`。窗口和弹窗按用途选择对应的 Presenter 和方法，具体规则见 [UI 开发约定](../_Project/Prefabs/UI/AGENTS.md)和 [UIManager 手册](Runtime/Managers/UIManager/README.md)。

```csharp
using WWFrame.Managers.UIManager;

public sealed class MainMenuUIView : UIView
{
}

[UIPrefab("Game/UI/MainMenu")]
public sealed class MainMenuPresenter : UIPagePresenter<MainMenuUIView>
{
}
```

显示操作会排队异步执行。打开后需要访问 View 时，在 Presenter 的显示钩子或 `OnAfterShow` 回调中处理。使用 `Hide()` 关闭，并在 `OnAfterHide` 解绑每次显示时新增的监听。View 由 UIManager 池化，Prefab 租约也由 UIManager 管理。

## 3. 通用资源加载与释放

业务动态加载 Prefab、Sprite、TextAsset 等资源时，先加入正确的本地 Addressables 组，再注入 `IResourceService`，调用 `LoadAsync<T>(key, ct)`。Key 可以是实际 Address 或 `AssetReference`。返回值是 `ResourceLease<T>`，通过 `Asset` 取资源，使用结束调用 `Dispose()`。

```csharp
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWFrame.Services.ResourceService;

public static class ResourceExample
{
    public static async UniTask<string> LoadIntroAsync(IResourceService resources, CancellationToken ct)
    {
        using var lease = await resources.LoadAsync<TextAsset>("Game/Data/Intro", ct);
        return lease.Asset.text;
    }
}
```

上例只返回已读出的文本。如果把 Sprite 交给 UI，或用 Prefab 实例化 GameObject，资源租约应至少保留到该引用解除或实例销毁。让持有者负责释放。

本地组沿用 `LocalBuildPath`、`LocalLoadPath`。进入 Player 验收前，在实际 Build Profile 中配置启动场景，按当前构建流程重新构建 Addressables 内容，从目标 Player 验证目录和资源路径。

## 验证接入

- UI 在 Prefab Mode 检查引用，再从实际入口进入 Play Mode，验证首次显示、关闭重开和相应输入。
- 通用资源验证成功加载、使用和释放，留意 Console 中的 Key、类型或引用错误。
- 框架回归测试在 Unity Test Runner 的 `WWFrame.Tests.Editor` 和 `WWFrame.Tests.Runtime`。
