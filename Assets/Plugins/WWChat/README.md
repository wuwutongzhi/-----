# WWChat — 面向桌面/手机拟真聊天的 Unity 独立插件

WWChat 专为 **LINE / JINE（主播女孩重度依赖）/ 贴纸互动养成** 风格的聊天应用设计：支持私聊与多人群聊、未读小红点、最新消息自动上浮、发送时间戳、已读回执、正在输入中、撤回演出、3选1文字选项与表情包贴纸回复，所有数据以单文件 SubAsset 收纳，全部在 Unity 编辑器内可视化编排与实时试播。

## 快速体验

1. 在 Unity 菜单点击 **Tools → WWChat → 创建示例聊天库 (私聊+群聊+3选1+表情包)**。
2. 自动打开 **WWChat Studio** 编辑器后，直接点右上角 **▶ 实时试播**（无需进入 Play Mode）：
   - 左侧可实时看到**未读小红点**、**最新消息自动上浮**和**发送时间**；
   - 点击「薇薇安」私聊或「反舌鸟摸鱼群」群聊体验 3选1 回复、表情包回复、撤回演出和空闲自由发表情触发反应。

## 核心架构

- **`ChatDatabase`**：单文件 SubAsset 收纳所有 `ChatContact`（支持多情绪头像变体）、`ChatStamp`（支持情绪分类 Tag 与解锁状态）、`ChatChannel`（私聊/群聊）、`ChatThread`（主动剧情流，扁平块结构支持无限分支/汇合与超时追问）和 `ChatReaction`（玩家空闲时主动发表情的自由反应池）。
- **`ChatService`**：纯 C# 多频道并发状态机，负责 `GetOrderedChannels()` 自动上浮排序、`TotalUnreadCount` 与单频道未读计数、`IChatClock` 发送时间戳、已读/正在输入/撤回/超时计时、以及 `CaptureState()` / `RestoreState()` 完整存档。
- **`ChatController` + `ChatDefaultView`**：开箱即用的场景宿主与 UI Toolkit 聊天窗口视图；接入自定义 UI（如桌面窗口 App）时直接订阅 `ChatService` 事件即可。
