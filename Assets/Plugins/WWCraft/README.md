# WWCraft — 独立通用的数据驱动合成、打造与天赋结算插件

## 职责边界

- **只负责**：纯配方规则匹配与产出结算（支持手动严格/包含模式、自动连锁升级、肉鸽羁绊批量结算、执行次数上限、外部条件回调 `ICraftConditionEvaluator`、自定义输出解析与 `CaptureState` / `RestoreState` 快照）。
- **不负责**：具体物品/道具的权威定义（配合 `WWItem` 使用时应启用 `UseExternalItemProviderOnly`，通过 `ICraftKeyProvider` 同步物品 ID 与标签）、背包/文件系统写入、或业务演出/状态修改。

## 核心架构

| 组件 | 职责 |
| --- | --- |
| `CraftDatabase` | **单文件主资产**：配方 SubAsset 列表（`Recipes`）+ `UseExternalItemProviderOnly` 开关（可选兼容内置 `Materials` / 共享 `ExternalLibraries`）。 |
| `CraftRecipe` / `CraftRecipePayload` | 单条合成配方 SubAsset，支持通过 `[SerializeReference] CraftRecipePayload` 挂载轻量项目载荷。 |
| `CraftEntry` / `CraftMatcher` / `CraftService` | 纯 C# 无状态回溯匹配器 + 编排器（手动、自动连锁、批量结算、进度查询、`Crafted` 事件、进度快照）。 |
| `ICraftKeyProvider` / `CraftKeyRegistry` | 编辑器自动发现扩展口，供项目把外部物品 ID、层级 Tag 与条件 Key 注入下拉框并参与静态校验。 |

## 编辑器与测试

- **编辑器入口**：`WW/Craft/合成编辑器 (WWCraft Studio)`（或双击任意 `CraftDatabase` 资产），含素材/外部物品源、配方、离线沙盒、静态校验 4 个页签。
- **示例**：`WW/Craft/示例/创建综合示例库 (装备打造 + 自动升星 + 肉鸽天赋结算)`。
- **单元测试**：`Assets/Plugins/WWCraft/Tests/Editor`（`WWCraft.Tests.Editor`）。
