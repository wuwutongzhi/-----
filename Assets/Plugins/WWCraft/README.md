# WWCraft — 独立通用的数据驱动合成、打造与天赋结算插件

WWCraft 是一个完全独立、可直接导出复用的纯 C# 合成规则引擎 + UI Toolkit 编辑器插件，单文件收纳素材库与配方库，零业务耦合，统一覆盖：
- **手动打包 / 装备打造**（支持严格模式 `ExactPool` 与包含模式 `Contains`）
- **自动即时合成与连锁升级**（如 3 合 1 升星、超武自动合成，内置循环与无限触发防护）
- **肉鸽天赋 / 羁绊结算**（支持层级 Tag 如 `Talent.Fire.Burn`、`DistinctById` 要求不同种、不消耗原素材 `Consume = false`、一次性上限 `MaxExecutions = 1`）

## 核心架构

| 组件 | 职责 |
| --- | --- |
| `CraftDatabase` | **单文件主资产**：内置通用素材表 (`Materials`) + 配方 SubAsset (`Recipes`) + 可选共享素材库引用 (`ExternalLibraries`)。 |
| `CraftMaterialDef` / `CraftMaterialPayload` | 跨项目通用素材定义（`Id` / 分类 / 层级 `Tags` / `Icon` / 强调色），支持通过 `[SerializeReference] CraftMaterialPayload` 挂载各项目专属素材属性。 |
| `CraftMaterialLibrary` | 可选的独立共享素材库资产，供大型多库项目跨 `CraftDatabase` 共享素材。 |
| `CraftRecipe` / `CraftRecipePayload` | 单条合成配方 SubAsset，支持通过 `[SerializeReference] CraftRecipePayload` 挂载项目专属产出/演出数据。 |
| `CraftEntry` / `CraftMatcher` / `CraftService` | 纯 C# 无状态回溯匹配器 + 状态机（支持手动、自动连锁、阶段结算、进度反查与 `CaptureState`/`RestoreState` 存档）。 |
| `ICraftKeyProvider` | 可选编辑器扩展接口，供已有外部配表（Excel/Luban 等）的大型项目把外部素材 ID 与标签同步进下拉框。 |

## 编辑器入口（一站式 4 Tab）

- 菜单：`Tools → WWCraft → 合成编辑器 (WWCraft Studio)`（或直接双击任意 `CraftDatabase` 资产）：
  - **素材库**：管理内置素材 ID、分类、标签、图标与自定义 `MaterialPayload`，可选挂载共享 `CraftMaterialLibrary`。
  - **配方**：原料与产出直接下拉选择素材库中的 ID/Tag，并支持挂载自定义 `RecipePayload`。
  - **沙盒**：免 Play Mode 实时试算手动打包、自动连锁与阶段结算。
  - **校验**：静态检查重复 ID、引用缺失、无限触发风险与自动合成环路。
- 示例：`Tools → WWCraft → 创建综合示例库 (装备打造 + 自动升星 + 肉鸽天赋结算)`。
