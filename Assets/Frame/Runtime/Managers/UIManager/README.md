# UIManager

UIManager 负责 uGUI 的加载、分层、显示、隐藏、转场、输入阻挡、窗口拖拽和 View 复用。业务代码只操作 Presenter，不直接创建或销毁 UI GameObject。

## 注册

在场景的 VContainer Scope 注册 `IUIManager`。在当前或父 Scope 注册 `IResourceService`。

```csharp
using VContainer;
using VContainer.Unity;
using UnityEngine;
using WWFrame.Managers.UIManager;
using WWFrame.Services.ResourceService;

public sealed class SceneLifetimeScope : LifetimeScope
{
    [SerializeField] private UIManagerSettings _uiSettings;

    protected override void Configure(IContainerBuilder builder)
    {
        builder.Register<IResourceService, AddressablesResourceService>(Lifetime.Singleton);
        builder.RegisterUIManager(_uiSettings);
    }
}
```

`RegisterUIManager` 将 `IUIManager` 注册为该容器的单例。打开 UI 时，管理器创建 Presenter，并用当前容器填充它的 `[Inject]` 成员。Presenter 需要无参构造函数。

把 UI Prefab 加到本地 Addressables 分组，并把 Address 填入 Presenter 的 `[UIPrefab]`。

## Canvas 与层级

在 `UIManagerSettings.RootPrefab` 中引用带 `UIRoot` 的 Canvas Prefab。项目内的 `[UIManager].prefab` 可直接使用。打开 Prefab 可以查看和调整 Canvas、CanvasScaler、各层 RectTransform 和模态遮罩引用。

根 Prefab 未配置时，UIManager 按 `UIManagerSettings` 创建默认层级。默认 Canvas 使用 `Screen Space - Overlay`，参考分辨率为 1920×1080。Camera 模式在未指定相机时使用 `Camera.main`。

渲染层级从低到高：

```text
Page
BelowOverlay
AboveOverlay/HUD
AboveOverlay/Window
AboveOverlay/Drawer
Modal
Popup
Tooltip
```

| 层级 | Presenter | 用途 |
|---|---|---|
| Page | `UIPagePresenter<TView>` | 场景主页面，同一时间保留一个 |
| BelowOverlay | `UIOverlayPresenter<TView>` 且 `Above = false` | 背景、遮罩、场景特效 |
| HUD | `UIHudPresenter<TView>` | 常驻 HUD，不参与窗口拖拽与聚焦 |
| Window | `UIWindowPresenter<TView>` | 背包、设置、桌面应用等可并存窗口 |
| Drawer | `UIOverlayPresenter<TView>` 且 `Area = UIOverlayArea.Drawer` | 覆盖普通窗口的非模态抽屉 |
| Modal | `UIModalPresenter<TView>` | 单个详情层，带背景遮罩 |
| Popup | `UIPopupPresenter<TView>` | 必须依序处理的确认或提示栈 |
| Tooltip | `UITooltipPresenter<TView>` | 单个鼠标悬停摘要 |

用 `Overlay<T>()` 打开 Drawer，在 View 根节点挂载 `SlideTransition` 并绑定滑动内容即可配置进出动画。

## View 与 Presenter

View 挂在 UI Prefab 根节点：

```csharp
public sealed class InventoryView : UIView
{
    public event Action CloseRequested;
}
```

Presenter 是纯 C# 类型，通过 `[UIPrefab]` 指定加载 Key：

```csharp
[UIPrefab("InventoryView")]
public sealed class InventoryPresenter : UIWindowPresenter<InventoryView>
{
    protected override void OnBeforeShow()
    {
        View.CloseRequested += Hide;
    }

    protected override void OnAfterHide()
    {
        View.CloseRequested -= Hide;
    }
}
```

使用 Addressables 时，`[UIPrefab("InventoryView")]` 的 Key 必须与 Address 一致。Prefab 根节点缺少 `UIView` 时，显示操作会失败。

## 打开 UI

```csharp
_uiManager.Page<DesktopPagePresenter>();
_uiManager.Overlay<MainHudPresenter>();
_uiManager.Overlay<InventoryPresenter>();
_uiManager.Modal<ItemDetailPresenter>();
_uiManager.Popup<ConfirmPresenter>();
_uiManager.Tooltip<ItemTooltipPresenter>();
```

调用会立即返回 Presenter，并将实际显示流程加入 `OperationQueue`。因此可以在同一帧继续配置：

```csharp
_uiManager.Overlay<InventoryPresenter>()
    .With(parameters)
    .WithTransition(transition)
    .OnAfterShow(p => Debug.Log("opened"))
    .OnShowFailed(p => Debug.LogWarning($"无法打开 {p.GetType().Name}"));
```

链式方法及其回调保留具体的 Presenter 类型。实现 `IConfigurable<T>` 的 Presenter 可以通过 `.With(value)` 接收参数。`Configure` 在 View 绑定前执行，View 的更新放在显示回调中。

## 生命周期与订阅

主要流程：

```text
Create Presenter
-> Acquire pooled View
-> OnInitialize
-> OnBeforeShow
-> View transition
-> OnAfterShow
-> Hide
-> OnBeforeHide
-> View transition
-> OnAfterHide
-> View 返回对象池
```

Presenter 每次打开都会重新创建，View 会被对象池复用。Presenter 在 `OnBeforeShow` 绑定的按钮、R3 或事件订阅，必须在 `OnAfterHide` 对称解除。

## Window 约定

窗口 Prefab 推荐结构：

```text
WindowView
└── Container
    ├── TitleBar
    └── Content
```

使用 `UIWindowPresenter<TView>` 后，Frame 会：

- 自动查找 `Container/TitleBar` 或 `TitleBar` 并安装拖拽行为。
- 将窗口限制在屏幕范围内。
- 点击窗口时自动聚焦并置顶。

业务 Presenter 不要手动调用 `SetAsLastSibling`，也不要重复实现标题栏拖拽。

## Modal、Popup 与 Tooltip

- Modal 同时只保留一个；打开新 Modal 会替换当前 Modal。
- Modal 使用全屏背景遮罩阻挡背景点击。点击遮罩时调用 `OnBackdropClicked()`，`CloseOnBackdrop` 为 `true` 时关闭当前 Modal。该属性默认开启，可在需要保留弹窗时覆写为 `false`。
- Popup 使用堆栈，只有最上层 Popup 可交互。
- Tooltip 同时只保留一个；Tooltip Prefab 应关闭会阻挡目标的 Raycast。
- Modal 或 Popup 存在时，Page 与 Overlay 会被设置为不可交互。

## 资源与释放

UIManager 在显示队列里通过 `IResourceService.LoadAsync<GameObject>(key)` 等待 Prefab，并在场景 Scope 内按 Key 复用 View。对象池持有 Prefab 的资源租约，清空 View 时释放租约。Scope 释放管理器时会执行以下清理。

1. 停止尚未完成的 UI 操作。
2. 对活跃 Presenter 执行隐藏清理钩子。
3. 清空 Page、Overlay、Modal、Popup 和 Tooltip 状态。
4. 销毁 View 对象池并配对释放资源 Key。
5. 销毁当前 UI 根节点。

首次打开时异步加载 Prefab。池持有 Prefab 的资源句柄，池释放时归还句柄。

## 验收

- `[UIPrefab]` Key 与 Address 一致。
- Window 根节点、`Container/TitleBar` 和序列化引用完整。
- 关闭再打开不会重复触发按钮回调。
- Modal、Popup 与 Tooltip 的输入阻挡符合层级规则。
- Canvas 使用正确的场景 Camera。
- 控制台不存在加载失败或缺少 `UIView` 的错误。
