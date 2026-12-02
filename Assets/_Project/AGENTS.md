# 新游戏项目要求

本文件适用于 `Assets/_Project` 下的业务实现。新增功能前阅读 [桌宠新功能接入指南](.agent.md)。框架接入见 [WWFrame 接入指南](../Frame/README.md)。

开始处理 UI 之前，必须阅读并遵循 [UI 开发约定](Prefabs/UI/AGENTS.md)，包括编辑界面 Prefab、界面脚本和场景中的 UI 接入。
## 项目目录

- `Scenes` 放[启动与主菜单场景 Main.unity](Scenes/Main.unity)与[桌面玩法场景 Desktop.unity](Scenes/Desktop.unity)，`Config` 放 UI 设置、音频目录、`VContainerSettings` 和游戏配置，`Input` 放 Input Actions 资产。
- 游戏 C# 全放在 `Scripts` 下。`Scripts/Bootstrap` 放全局跨场景根 Scope（`GameLifetimeScope`）与场景导航（`SceneNavigator`），`Scripts/MainMenu` 放主菜单场景 Scope，`Scripts/Gameplay` 按玩法功能组织（含 `DesktopLifetimeScope` 与 `DesktopSession`），`Scripts/UI` 放各页面的 View 和 Presenter。
- `Art/Models`、`Art/Sprites`、`Art/Textures`、`Art/Materials`、`Art/VFX` 和 `Art/Fonts` 放美术资产。`Animation/Clips` 和 `Animation/Controllers` 放动画片段和 Animator Controller，`Audio/Music` 和 `Audio/SFX` 放音频。
- `Prefabs/Characters`、`Prefabs/Environment` 和 `Prefabs/Interactables` 放对应的可复用场景物体。`Prefabs/UI` 按页面存放界面 Prefab 和专属界面资产，与 `Scripts/UI` 中的页面命名对应。
- 模板的空目录留给新项目使用。比如宝箱模型放进 `Art/Models`，开箱动画放进 `Animation/Clips`，组装好的宝箱放进 `Prefabs/Interactables`，场景里的宝箱实例归到 `Gameplay` 下的交互物分组。

## 场景层级

- 全局常驻服务注册在 `Prefabs/Bootstrap/GameLifetimeScope.prefab`（`DesktopGame.GameLifetimeScope`，由 `Config/VContainerSettings.asset` 作为 RootLifetimeScope 自动跨场景加载）。场景列表包括 [Main.unity](Scenes/Main.unity)、[Desktop.unity](Scenes/Desktop.unity)、[CombatGame.unity](Scenes/CombatGame.unity) 与联调场景 [CraftItemPetTest.unity](Scenes/CraftItemPetTest.unity)，各场景通过 `_Context` 挂载场景级 Scope 并保留 `EventSystem` 处理界面输入。
- `Cameras` 管理相机，`Main Camera` 上保留 `AudioListener`。
- `World/Environment` 放地形、建筑和场景装饰，`World/Lighting` 放灯光和 Volume，`World/Ambience` 放环境声与常驻特效。
- `Gameplay` 按实际玩法分组；UIManager 在运行时加载界面，页面布局在对应的 Prefab 中编辑。

## 核心模块与解耦边界

- **道具 / 配方 / 桌宠三段解耦**：
  - `WWItem`（`ItemCatalog` + `DesktopFileItemPayload`）统一管理所有桌面文件道具（原料文件与 `.zip` 成品），负责文件后缀、资产引用、视觉覆盖与 `.txt` 特殊脚本校验，不依赖桌宠养成逻辑。
  - `WWCraft`（`CraftDatabase` + `DesktopPackRecipePayload`）只管合成配方（输入 `ItemId` / `Tags` → 输出产物 `ItemId` 与源文件夹消耗规则），通过 `DesktopItemCraftKeyProvider` 在编辑器对接 `WWItem`，不保存材料详情或桌宠反馈。
  - `DesktopPetGrowth`（`DesktopPetGrowthCatalog.FeedRules`）只依据吃进去的 `.zip` 文件的 `ItemId` 决定桌宠形态进化、台词、动作、技能与换装反应，不回查 `WWCraft`。
- **持久化与存档**：全局存档调度由 `GameSaveManager`（基于 `WWSave`）负责，各领域状态拆分在独立 Store（`PetStateStore`、`ComputerFileSystemStore`、`ChatSaveStore`、`DesktopAppStore`、`BrowserHistoryStore`、`BrowserResourceStore`、`XSiteLikeStore`、`XSiteFollowStore`、`StoryProgressService`）。
- **音频服务**：项目业务音频统一走 `WWAudio`（`IAudioService` + `Config/AudioDatabase.asset`）。

## 游戏目标

- 游戏标题为「桌宠」。玩家进入游戏内桌面，通过文件和模拟搜索浏览内容。
- 首版面向 Windows，使用键盘和鼠标，采用横屏布局。
- 桌面仅放「我的电脑」「桌宠」「浏览器」三个图标。桌宠角色与互动留到后续阶段，首版图标打开时显示提示。

## 业务流程

- 从 `Main` 启动并显示主界面（开始菜单，后续扩展加载存档与画廊），点击「进入游戏」切换到 `Desktop` 场景打开桌面。开始菜单只有「关机」，点击后切回 `Main` 场景并自动销毁桌面场景与会话状态。
- 任务栏显示当前打开的应用和本机时间。应用窗口支持拖动、置顶、最小化、恢复和关闭。
- 「我的电脑」左侧只有返回最外层的入口，右侧可单击打开游戏内文件和文件夹。「浏览器」提供 Google 样式的模拟搜索和搜索历史。
- 首屏以及两个应用的 Prefab 通过 `Game Local` 下的 `Game/UI/*` 加载。浏览器历史保留到本轮游戏内关机。

## 验收标准

- 从主界面进入桌面，检查三个图标和任务栏。双击打开两个应用，单击进入文件并返回最外层，提交搜索并从历史重复搜索。
- 检查任务栏切换、窗口最小化和恢复。关机后返回主界面，再次进入时窗口、任务栏条目和搜索历史均为初始状态。
- 在 Unity Play Mode 和 Windows 独立 Player 验证代表性流程，检查 1920×1080 与 1280×720 下的布局。
