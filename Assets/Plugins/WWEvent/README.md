# WWEvent (跨插件事件总线与状态黑板)

`WWEvent` 为 WW 插件家族提供零耦合的跨模块通信基础设施，基于 **MessagePipe + VContainer** 实现，严格分离两种通信语义：

1. **主动推送 (`IEventBus`)**：描述“刚刚发生了什么”，用于跨系统即时反应（如 `pet.fed.zip_pixel_person`、`pet.evolved.vivian_3d`、`craft.packed.*`、`story.day.advanced`）。支持强类型 `readonly struct` 与 `GameSignalEvent`。
2. **被动查询 (`IStateBlackboard`)**：描述“当前世界状态是什么”，由游戏层薄适配器直接转发读取到真实的存档 Store（如 `PetStateStore`、`StoryProgressService`、`DesktopAppStore`），不复制一份持久状态。

## 依赖关系

- `WWEvent.Runtime` 仅依赖 `MessagePipe`、`MessagePipe.VContainer`、`VContainer`。
- **不依赖任何游戏业务或其它 `WW*` 插件**（`WWDialogue`、`WWChat`、`WWCraft`、`WWItem`、`WWWeb` 等保持 100% 独立）。

## 编辑器入口

- `WW -> Event -> 事件总线编辑器 (WWEvent Studio)`（或双击任意 `EventCatalog` 资产）
  - **1. 事件目录**：统一登记 `Event` / `Flag` / `Stat` / `Signal` 与说明，并内联显示跨插件引用。
  - **2. 引用 · 联动 · 校验**：通过 `IEventReferenceProvider` 聚合 `WWDialogue` / `WWChat` / `WWWeb` / 桌宠资产中的引用，编辑轻量 `EventReactionRule` 转发规则，并执行未登记 Key / 孤立事件 / 规则死循环检查。
  - **3. 运行时监控**：Play Mode 下实时查看 `EventMonitor` 流水并支持手动输入 Key + Payload 触发测试。
