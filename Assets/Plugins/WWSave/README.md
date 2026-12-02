# WWSave — 独立通用的原子存档与设置持久化插件

## 职责边界

- **只负责**：本地槽位与设置文件的原子写入、主备自动容错恢复（`.json` + `.bak`）、版本迁移管线（`SaveMigrations`）、有序操作队列、以及基于 `ISaveable<T>` 的状态采集/恢复编排。
- **不负责**：具体游戏业务数据结构、存档 UI 界面或事件分发；各业务 Store 仅通过 `ISaveable<T>` 注册到 `SaveSystem`。

## 核心契约与生命周期

- **`ISaveable<T>`**：定义 `SaveId`、`CaptureState()`、`RestoreState(T state)`；注册时会立刻采集一份初始快照，供 `StartNewGameAsync()` 回滚使用。
- **`IVersionedSaveable`**：声明 `DataVersion`，配合 `SaveSystem.Migrations.Register(saveId, fromVersion, migrate)` 完成逐版本 JSON 升级；遇到高于当前版本的存档将明确返回 `SaveError.IncompatibleVersion` 且不覆盖原文件。
- **`IReferenceRestorable` & `IPostRestorable`**：读档恢复严格按 **全部 `RestoreState` → 全部 `ResolveReferences` → 全部 `OnAfterRestore`** 三阶段执行，保证跨 Store 依赖在读档完成后才做联动刷新。
- **`SettingsStore`**：独立于槽位的全局配置存取（`GetAsync<T>` / `SetAsync<T>`），同样具备主备恢复与串行队列保护。

## 编辑器与测试

- **编辑器入口**：`WW/Save/存档工作台`（`SaveWorkbench`），可实时查看存档目录、槽位主备状态、操作历史与设置文件。
- **单元测试**：`Assets/Plugins/WWSave/Tests/Editor`（`WWSave.Tests.Editor`）。
