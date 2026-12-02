# WWItem — 独立通用的物品/道具字典插件

## 职责边界

- **只负责**：作为项目内所有物品/道具静态定义的唯一事实源（`Id`、`DisplayName`、`Category`、`Icon`、`Description`、`Tags`、以及通过 `[SerializeReference] ItemPayload` 扩展的业务属性），提供高性能运行时查询与编辑器校验。
- **不负责**：合成配方规则（由 `WWCraft` 负责）、背包/文件系统实例存储（由业务 Store + `WWSave` 负责）、或具体角色/桌宠对物品的行为反应。

## 核心 API

- **`ItemCatalog`** (`ScriptableObject`)：
  - `TryGetItem(id, out item)` / `HasItem(id)`：带字典缓存的 O(1) 忽略大小写查询；编辑器改动后自动刷新，运行时动态修改列表后可调用 `InvalidateCache()`。
  - `GetItemsByCategory(category)`：按分类查询物品。
  - `GetItemsByTag(tag, matchHierarchy: true)`：按标签查询，默认支持层级前缀匹配（例如物品带 `file/code/shader` 可被 `file` 或 `file/code` 命中）。
  - `CollectDistinctCategories()` / `CollectAllTags(includeParents: true)`：汇总全库分类与标签，便于业务或其他插件编辑器做筛选与下拉同步。
- **`ItemDefinition`**：
  - `GetPayload<T>()`：读取强类型业务扩展 Payload。
  - `HasTag(tag, matchHierarchy: true)`：检查物品是否匹配指定标签或层级父标签。
  - `IsValidId(id)`：校验 ID 格式（字母/数字/`.`/`_`/`-`）。
- **`ItemPayload`**：抽象基类，业务侧继承并标记 `[Serializable]` 后即可在物品编辑器中自动发现并挂载，重写 `CollectValidationIssues` 可参与静态校验。

## 编辑器与测试

- **编辑器入口**：`WW/Item/物品编辑器`，或双击任意 `ItemCatalog` 资产；支持关键字搜索、分类下拉筛选、一键复制/校验。
- **单元测试**：`Assets/Plugins/WWItem/Tests/Editor`（`WWItem.Tests.Editor`）。
