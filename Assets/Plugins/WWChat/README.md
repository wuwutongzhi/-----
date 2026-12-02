# WWChat — 面向桌面/手机拟真聊天的 Unity 独立插件

WWChat 专为 **LINE / JINE（主播女孩重度依赖）/ 贴纸互动养成** 风格的聊天应用设计：支持私聊与多人群聊、未读小红点、最新消息自动上浮、发送时间戳、已读回执、正在输入中、撤回演出、3选1文字选项与表情包贴纸回复，所有数据以单文件 SubAsset 收纳，全部在 Unity 编辑器内可视化编排与实时试播。

## 快速体验

1. 在 Unity 菜单点击 **`WW/Chat/示例/创建示例聊天库 (私聊+群聊+3选1+表情包)`**。
2. 自动打开 **WWChat Studio**（`WW/Chat/聊天编辑器`）后，直接点右上角 **▶ 实时试播**（无需进入 Play Mode）：
   - 左侧可实时看到**未读小红点**、**最新消息自动上浮**和**发送时间**；
   - 点击「薇薇安」私聊或「反舌鸟摸鱼群」群聊体验 3选1 回复、表情包回复、撤回演出和空闲自由发表情触发反应。

## 核心架构与扩展口

- **`ChatDatabase`**：单文件 SubAsset 收纳所有 `ChatContact`、`ChatStamp`、`ChatChannel`、`ChatThread`（支持 `AutoDeliverWhenEligible` 轮询推送与 `TriggerEventKey` 外部事件主动触发）和 `ChatReaction`。
- **`ChatService`**：纯 C# 多频道并发状态机，支持 `TryTriggerEvent(eventKey)`、`IChatExternalContext`（读写 Flag/Stat 与派发 `OnSignal`）、`IChatAudioPlayer`（可选 `SoundCueId` + `AudioClip` 回退路由到 `WWAudio`）、以及 `CaptureState()` / `RestoreState()` 完整存档。
- **通用附件消息（`ChatMessageKind.Attachment`）**：通过 `ChatAttachmentData` 携带透明 `Key` / `Title` / `Subtitle` / `Category` / `Icon`，零耦合 `WWItem` 或业务文件系统。
- **编辑器外部 Key 同步**：项目 Editor 可实现 `IChatExternalKeyProvider` 注入事件、Flag、Stat、Signal、AudioCue 与附件 Key 下拉与静态校验。
- **`ChatController` + `ChatDefaultView`**：开箱即用的场景宿主与 UI Toolkit 聊天窗口视图；接入自定义 UI（如桌面窗口 App）时直接订阅 `ChatService` 事件即可。

## 职责边界与测试

- **只负责**：多频道消息状态机、打字/已读/撤回/选项/表情包/附件卡片消息流与纯数据快照。
- **不负责**：世界状态真相存储、文件下载落地逻辑、音频混音管理或跨模块事件总线本身。
- **单元测试**：`Assets/Plugins/WWChat/Tests/Editor`（`WWChat.Tests.Editor`）。
