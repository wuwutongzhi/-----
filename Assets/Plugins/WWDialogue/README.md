# WWDialogue 2.0 — 面向场景角色与世界互动的轻量对话插件

WWDialogue 专为 3D/2D 场景角色互动、拾取反馈、桌宠与环境叙事设计，全部在 Unity 编辑器内完成编排，无需外部表格导入。

## 核心架构与分工

| 概念 / 组件 | 挂在哪里 | 职责 |
| --- | --- | --- |
| `DialogueDatabase` | 配置资产 (`.asset`) | **单文件收纳**：角色与会话全部作为 SubAsset 折叠在数据库内，告别散落的小 `.asset` 与孤儿文件。双击即可打开三栏编辑器。 |
| `DialogueActor` / `IDialogueActor` | **只挂在真正会说话/演戏的角色身上** | 自动向 `DialogueActorRegistry` 注册（无需手动拖数组，完美兼容动态生成与换装），负责表情、动作、转身、语音与头顶锚点。 |
| `DialogueTriggerSource` (`WWDialogue/Dialogue Trigger`) | **挂在任意触发点**（拾取物、门、机关、NPC、区域） | 支持 4 种模式：**直连会话**（拾取物推荐）、**内联台词**（零资产写几句旁白/吐槽）、**角色互动池**、**事件键**。 |
| `DialogueWorldAnchor` | 场景任意 3D 位置 | 为「3D 世界空间字（米塔风格）」提供具名锚点。 |
| `DialogueSceneController` | 场景宿主物体 | 协调 `DialogueService`、自动驱动 Actor 演出、按展示形式路由给对应 `IDialoguePresentationView`，并处理非阻塞自动推进计时。 |
| `DialogueDefaultView` | 场景 UI 物体 | 内置 UI Toolkit 视图，原生支持 **底部对话框**、**内心独白**、**轻字幕/边走边聊** 三种形式切换。 |

## 编辑器核心特性（`WW/Dialogue/对话编辑器`）

- **双击资产直达**：在 Project 窗口双击 `DialogueDatabase` 或任意 `DialogueConversation` 直接打开编辑器。
- **正交规则替代死板枚举**：无硬编码的“首次/第二次/事件后”限制；通过 **分组标签（纯整理） + 优先级 + 次数上限 + 权重（全档位通用且防连续重复） + 动态条件列表（事件/前置入口/好感/自定义 Flag）** 自由组合。提供一键模板快速创建。
- **表情 & 动作与外部 Key 同步**：角色属性支持 `IDialogueKeySyncProvider` 同步表情/动作键；项目 Editor 还可实现 `IDialogueExternalKeyProvider` 注入事件键、Flag 键、信号键与音频 `CueId` 下拉及静态校验。
- **音频归口扩展**：`DialogueLine` 保留 `AudioClip` 并新增可选 `VoiceCueId` / `SoundEffectCueId`，宿主可通过 `IDialogueAudioPlayer` 统一路由到 `WWAudio` 分轨控制。
- **零噪音上下文面板**：旁白行自动隐藏表情/动作/朝向；台词列表用紧凑胶囊标签只显示已配置的演出项；支持 `Ctrl+Enter` 快速续写下一句、音频一键试听、全局搜索与点击校验结果直接跳转定位。
- **多形式混用**：会话级设置默认形式（底部框 / 头顶气泡 / 轻字幕 / 3D 空间字 / 内心独白 / 自定义载体），单句可随时覆盖，同一段对话内无缝混切。

## 职责边界与测试

- **只负责**：对话条目筛选、优先级打断、逐句演出调度、节点信号 `SignalRaised` 与进度快照（`CaptureProgress` / `RestoreProgress`）。
- **不负责**：业务状态持久化存储、跨模块事件总线本身或音频混音管理。
- **单元测试**：`Assets/Plugins/WWDialogue/Tests/Editor`（`WWDialogue.Tests.Editor`）。
