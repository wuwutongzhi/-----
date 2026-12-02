# 新游戏项目要求

本文件适用于 `Assets/_Project` 下的业务实现。新增功能前阅读 [桌宠新功能接入指南](.agent.md)。框架接入见 [WWFrame 接入指南](../Frame/README.md)。

开始处理 UI 之前，必须阅读并遵循 [UI 开发约定](Prefabs/UI/AGENTS.md)，包括编辑界面 Prefab、界面脚本和场景中的 UI 接入。

## 项目目录与程序集

- `Scenes` 放[启动与主菜单场景 Main.unity](Scenes/Main.unity)、[桌面玩法场景 Desktop.unity](Scenes/Desktop.unity)、[战斗场景 CombatGame.unity](Scenes/CombatGame.unity)与联调场景 [CraftItemPetTest.unity](Scenes/CraftItemPetTest.unity)；`Config` 放 UI 设置、音频目录、`VContainerSettings` 和游戏配置；`Input` 放 Input Actions 资产。
- 业务 C# 代码位于 `Scripts` 下，单元测试位于 `Tests/Editor` 下，共划分 4 个程序集：
  - `DesktopGame.Runtime`（[DesktopGame.Runtime.asmdef](Scripts/DesktopGame.Runtime.asmdef)）：主游戏运行时代码，含 `Scripts/Bootstrap`（`GameLifetimeScope` 与 `SceneNavigator`）、`Scripts/Events`（`DesktopEventBridge` 与 `DesktopGameBlackboard`）、`Scripts/Save`、`Scripts/MainMenu`、`Scripts/Gameplay` 及 `Scripts/UI`。
  - `DesktopGame.MiniGame`（[DesktopGame.MiniGame.asmdef](Scripts/MiniGame/DesktopGame.MiniGame.asmdef)）：独立小游戏脚本（`Scripts/MiniGame`）。
  - `DesktopGame.Editor`（[DesktopGame.Editor.asmdef](Scripts/Editor/DesktopGame.Editor.asmdef)）：编辑器工具、Inspector 及各 `WW*` 插件扩展（`Scripts/Editor`）。
  - `DesktopGame.Tests.Editor`（[DesktopGame.Tests.Editor.asmdef](Tests/Editor/DesktopGame.Tests.Editor.asmdef)）：EditMode 单元测试（`Tests/Editor`），通过 [AssemblyInfo.cs](Scripts/AssemblyInfo.cs) 访问内部类型。
- `Art/Models`、`Art/Sprites`、`Art/Textures`、`Art/Materials`、`Art/VFX` 和 `Art/Fonts` 放美术资产；`Animation/Clips` 和 `Animation/Controllers` 放动画片段和 Animator Controller；`Audio/Music` 和 `Audio/SFX` 放音频。
- `Prefabs/Characters`、`Prefabs/Environment` 和 `Prefabs/Interactables` 放对应的可复用场景物体；`Prefabs/UI` 按页面存放界面 Prefab 和专属界面资产，与 `Scripts/UI` 中的页面命名对应。

## 场景层级与依赖注入约定

- 全局常驻服务注册在 `Prefabs/Bootstrap/GameLifetimeScope.prefab`（`DesktopGame.GameLifetimeScope`，由 `Config/VContainerSettings.asset` 作为 RootLifetimeScope 自动跨场景加载）。各场景通过 `_Context` 挂载场景级 Scope（如 `MainMenuLifetimeScope`、`DesktopLifetimeScope`、`CombatGameLifetimeScope`），并保留 `EventSystem` 处理界面输入。
- **DI 卫生准则**：禁止在 Presenter 或业务服务中注入 `IObjectResolver` 调用 `TryResolve` 作为 Service Locator。所有可选/兜底服务必须由 Root 或场景 Scope（Composition Root）统一保证注册；业务类与 Presenter 通过明确的构造函数或 `[Inject]` 字段接收依赖。
- `Cameras` 管理相机，`Main Camera` 上保留 `AudioListener`；`World/Environment`、`World/Lighting`、`World/Ambience` 放场景环境资产；UIManager 在运行时加载界面（桌宠悬浮浮层使用通用的 `UIOverlayArea.Floating`）。

## 核心模块与解耦边界

- **道具 / 配方 / 桌宠三段解耦**：
  - `WWItem`（`ItemCatalog` + `DesktopFileItemPayload`）统一管理所有桌面文件道具（原料文件与 `.zip` 成品），负责文件后缀、资产引用、视觉覆盖与 `.txt` 特殊脚本校验，不依赖桌宠养成逻辑。迁移程序集时已在 Payload 类保留 `[MovedFrom]` 以确保 `[SerializeReference]` 资产兼容。
  - `WWCraft`（`CraftDatabase` + `DesktopPackRecipePayload`）只管合成配方（输入 `ItemId` / `Tags` → 输出产物 `ItemId` 与源文件夹消耗规则），通过 `DesktopItemCraftKeyProvider` 在编辑器对接 `WWItem`，不保存材料详情或桌宠反馈。
  - `DesktopPetGrowth`（`DesktopPetGrowthCatalog.FeedRules`）只依据吃进去的 `.zip` 文件的 `ItemId` 决定桌宠形态进化、台词、动作、技能与换装反应，不回查 `WWCraft`。
- **虚拟文件系统拆分（`Scripts/Save`）**：
  - [ComputerFileSystemStore](Scripts/Save/ComputerFileSystemStore.cs) 负责文件夹/文件 CRUD、剪贴板与 `WWSave` 状态存取；数据模型与扩展名工具在 [ComputerFileSystemTypes](Scripts/Save/ComputerFileSystemTypes.cs)，无损后缀变形在 [ComputerFileMorpher](Scripts/Save/ComputerFileMorpher.cs)，桌面网格坐标分配在 [DesktopGridAllocator](Scripts/Save/DesktopGridAllocator.cs)，内置初始文件与迁移规则在 [ComputerDefaultFilesCatalog](Scripts/Save/ComputerDefaultFilesCatalog.cs)。
- **桌面 OS 浮层协同（`Scripts/UI/Desktop`）**：
  - [DesktopOsOverlayHost](Scripts/UI/Desktop/DesktopOsOverlayHost.cs) 作为外观门面，将媒体解析、右键菜单、重命名/目录选择器弹窗与跨窗口拖拽投喂分别委托给 [DesktopMediaResolver](Scripts/UI/Desktop/DesktopMediaResolver.cs)、[DesktopContextMenuController](Scripts/UI/Desktop/DesktopContextMenuController.cs)、[DesktopModalDialogController](Scripts/UI/Desktop/DesktopModalDialogController.cs) 与 [DesktopDragDropController](Scripts/UI/Desktop/DesktopDragDropController.cs)。
- **持久化与存档**：全局存档调度由 `GameSaveManager`（基于 `WWSave`）负责，各领域状态拆分在独立 Store（`PetStateStore`、`ComputerFileSystemStore`、`ChatSaveStore`、`DesktopAppStore`、`BrowserHistoryStore`、`BrowserResourceStore`、`XSiteLikeStore`、`XSiteFollowStore`、`StoryProgressService`）。
- **音频服务**：项目业务音频统一走 `WWAudio`（`IAudioService` + `Config/AudioDatabase.asset`）。

## 核心玩法与业务流程

- 从 `Main.unity` 启动进入主菜单（新建游戏、读取存档槽、自动/手动存档模式设置），进入 `Desktop.unity` 后展开虚拟桌面操作系统。
- **桌面应用与窗口**：支持「我的电脑」「浏览器」「聊天」「桌宠」「3D 舞台」「图库」「视频播放器」「文本编辑器」「小游戏/战斗入口」等应用；窗口支持拖动、缩放、置顶、最小化、最大化/还原与任务栏切换。
- **核心循环**：玩家通过「我的电脑」与「浏览器」（模拟搜索、网盘下载、匿名论坛、新闻与动态流）获取文件与素材，利用改后缀变形或文本脚本编译得到素材，放入文件夹打包为 `.zip` 压缩包，再拖拽投喂给桌宠触发形态进化、语音/动作解锁、壁纸改造及剧情里程碑推进；对话与聊天通过 `WWDialogue`、`WWChat` 与 `DesktopEventBridge` / `DesktopGameBlackboard` 联动。
- **关机与读档**：从开始菜单「关机」返回 `Main.unity` 时自动销毁桌面场景级 Scope 与临时会话；跨场景持久化进度由 `GameSaveManager` 与各 Store 统一管理。

## 验收标准

- **EditMode 自动化测试**：运行 Unity Test Runner 的 `DesktopGame.Tests.Editor`（以及 `WWFrame.Tests.Editor`、`WWItem.Tests.Editor`、`WWCraft.Tests.Editor`、`WWEvent.Tests.Editor`、`WWSave.Tests.Editor`），确保全部用例通过且 Console 无报错。
- **Play Mode 与 Player 验证**：覆盖主菜单读档/新建、进入桌面打开应用与文件夹拖拽、文件改后缀变形、打包投喂桌宠进化、任务栏切换与关机返回主界面流程，并在 1920×1080 与 1280×720 下核对布局。
