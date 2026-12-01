# UI 开发约定

涉及运行时界面、Prefab、View、Presenter、输入或界面资源时，先读本文件和 [UIManager 手册](../../../Frame/Runtime/Managers/UIManager/README.md)。服务和启动的注册方式见 [WWFrame 接入指南](../../../Frame/README.md)。

## 目录与职责

- 以设置弹窗为例，Prefab 放在 `Assets/_Project/Prefabs/UI/Settings/`，命名为 `SettingsUIView.prefab`，根节点挂载 `SettingsUIView`。View 和 `SettingsPresenter` 放在 `Assets/_Project/Scripts/UI/Settings/`。已有界面沿用原有命名。
- View 管理 Inspector 引用、显示和输入。Presenter 负责业务动作、依赖和显示生命周期。
- 主页面、窗口和弹窗分别制作成可在 Prefab Mode 编辑的 Prefab。Canvas 层级和统一遮罩由 `UIManagerSettings.RootPrefab` 提供。
- 窗口 Prefab 的共享标题栏、节点命名和浮层归属见 [桌宠新功能接入指南](../../.agent.md)。

## 加载与显示

- 将界面 Prefab 加入本地 Addressables 的 `Game Local` 或业务所属的本地组。项目 Address 使用 `Game/UI/<功能名>`，与 Presenter 上的 `[UIPrefab(...)]` 完全一致。
- 经 `IUIManager` 打开界面。全屏页面用 `Page<T>()`，HUD 和可并存窗口用 `Overlay<T>()` 及对应 Presenter，单个模态层用 `Modal<T>()`，需要按栈处理的提示用 `Popup<T>()`。
- 使用 Presenter 的 `Hide()` 关闭界面。View 会被复用，每次显示时新增的按钮回调和事件订阅应在 `OnAfterHide` 解除。
- 对跨场景存活的 UIManager，用 `[UIPrefab(..., Group = "...")]` 标记只属于某个场景或流程的界面，并在离开时调用 `ReleaseGroupAsync`。这里的 Group 由 UIManager 使用。

## 输入与验收

- 可编辑的 TMP 输入框使用 `DesktopTextInput`，并在 Prefab 将 `Transition` 设为 `None`。背景色由界面配置，按压和选中时保持稳定，鼠标悬停时通过桌面光标服务显示 I 形光标。运行时生成的输入框也挂载同一组件。
- 业务禁用使用 `Button.interactable`。全桌面模态的背景压暗和输入阻挡由 UIManager 处理。装饰和文字默认关闭 `Raycast Target`，需要接收或阻挡输入的元素按需开启。
- 窗口内模态用覆盖对应区域的遮罩统一压暗背景并拦截指针。背景有独立 `CanvasGroup` 时可在打开期间关闭 `blocksRaycasts`，同时暂停背景 `Selectable.navigation`，把 `EventSystem` 焦点移入浮层。关闭时恢复射线、导航和仍有效的原焦点。`CanvasGroup.interactable = false` 会把子控件切到禁用配色，留给整组确实需要业务禁用的情况。
- 验收窗口内模态时，打开前后对照背景按钮的默认、选中和禁用样式，确认画面差异来自统一遮罩。分别验证鼠标点击、滚轮和键盘提交无法触发背景操作，以及关闭后背景恢复输入。
- 在 Prefab Mode 检查布局、缩放和绑定。接入实际场景后，在 Play Mode 验证首次打开、关闭重开及对应输入。弹窗检查背景点击与焦点，资源组变动检查退出后的清理。
