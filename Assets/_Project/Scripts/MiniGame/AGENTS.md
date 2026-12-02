# 小游戏开发约定

- 本对话只做项目内独立运行的小游戏。入口统一用 `Assets/_Project/Scene/MiniGame/Desktop_Minigame.unity`。需要额外场景时放在同一个目录。
- C# 放在 `Assets/_Project/Scripts/MiniGame/`。每款游戏一个子目录。`Desktop/` 只放小游戏共用的图标和开关窗口逻辑。
- 每款游戏通过小游戏桌面的独立图标启动。鼠标左键单击时保持桌面，双击才打开游戏窗口。同一游戏只开一个窗口，关闭后从初始状态重开。
- 用可在 Prefab Mode 编辑的 uGUI Prefab 布局，放在 `Assets/_Project/Prefabs/UI/MiniGame/` 下，按用途或游戏分类。窗口负责开关，规则和运行状态由各游戏自己管理。
- 桌面图标保存游戏窗口 Prefab 的资源地址。双击时通过项目的 `IResourceService` 加载，窗口销毁后释放对应的 `ResourceLease`。游戏专属素材随窗口 Prefab 引用。
- 小游戏独立于正式桌面的入口、窗口服务、存档、剧情和其他业务系统。正式接入另行安排。
- 每次先做一个可玩的最小循环。验证集中在本次游戏的实际玩法和受影响的双击、打开、关闭、重开流程。
