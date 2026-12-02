using System;
using System.Collections.Generic;

namespace WWCraft
{
    /// <summary>
    /// Static validator for CraftDatabase: detects duplicate IDs, missing keys,
    /// infinite auto-craft risks, and potential A -> B -> A auto-craft cycles.
    /// </summary>
    public static class CraftValidator
    {
        public static List<CraftValidationIssue> Validate(
            CraftDatabase database,
            ISet<string> externalMaterialIds = null,
            ISet<string> externalTags = null,
            ISet<string> externalConditionKeys = null)
        {
            var issues = new List<CraftValidationIssue>();
            if (database == null)
            {
                issues.Add(new CraftValidationIssue
                {
                    Severity = CraftValidationSeverity.Error,
                    Message = "CraftDatabase 资产为空。"
                });
                return issues;
            }

            if (database.UseExternalItemProviderOnly && database.Materials != null && database.Materials.Count > 0)
            {
                issues.Add(new CraftValidationIssue
                {
                    Severity = CraftValidationSeverity.Warning,
                    Message = $"当前合成库已启用「仅外部物品源模式」，但仍残留 {database.Materials.Count} 条内置素材，建议迁出或清理以免职责重叠。"
                });
            }

            // Build merged known ID / Tag sets from built-in materials + external libraries + optional provider sets
            var knownMaterialIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var knownTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var seenMatIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (database.Materials != null)
            {
                for (int i = 0; i < database.Materials.Count; i++)
                {
                    var m = database.Materials[i];
                    if (m == null) continue;
                    string mid = m.Id?.Trim() ?? string.Empty;
                    if (string.IsNullOrEmpty(mid))
                    {
                        issues.Add(new CraftValidationIssue
                        {
                            Severity = CraftValidationSeverity.Error,
                            Message = $"内置素材列表第 {i + 1} 项「{m.DisplayName}」的 ID 为空。"
                        });
                    }
                    else if (!seenMatIds.Add(mid))
                    {
                        issues.Add(new CraftValidationIssue
                        {
                            Severity = CraftValidationSeverity.Error,
                            Message = $"内置素材存在重复 ID：「{mid}」。"
                        });
                    }
                }
            }

            var allMaterials = database.CollectAllMaterials();
            for (int i = 0; i < allMaterials.Count; i++)
                knownMaterialIds.Add(allMaterials[i].Id.Trim());

            var allDbTags = database.CollectAllTags();
            for (int i = 0; i < allDbTags.Count; i++)
                knownTags.Add(allDbTags[i]);

            if (externalMaterialIds != null)
            {
                foreach (var id in externalMaterialIds)
                    knownMaterialIds.Add(id);
            }

            if (externalTags != null)
            {
                foreach (var tag in externalTags)
                    knownTags.Add(tag);
            }

            var recipes = database.Recipes;
            if (recipes == null || recipes.Count == 0)
            {
                issues.Add(new CraftValidationIssue
                {
                    Severity = CraftValidationSeverity.Info,
                    Message = "数据库内暂无配方。"
                });
                return issues;
            }

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                if (r == null)
                {
                    issues.Add(new CraftValidationIssue
                    {
                        Severity = CraftValidationSeverity.Error,
                        Message = $"配方列表第 {i + 1} 项为空引用 (Missing SubAsset)。"
                    });
                    continue;
                }

                string id = r.Id?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(id))
                {
                    issues.Add(new CraftValidationIssue
                    {
                        Severity = CraftValidationSeverity.Error,
                        Recipe = r,
                        RecipeId = id,
                        Message = $"配方「{r.DisplayName}」的 ID 为空。"
                    });
                }
                else if (!seenIds.Add(id))
                {
                    issues.Add(new CraftValidationIssue
                    {
                        Severity = CraftValidationSeverity.Error,
                        Recipe = r,
                        RecipeId = id,
                        Message = $"存在重复的配方 ID：「{id}」。"
                    });
                }

                if (r.Ingredients == null || r.Ingredients.Count == 0)
                {
                    issues.Add(new CraftValidationIssue
                    {
                        Severity = CraftValidationSeverity.Warning,
                        Recipe = r,
                        RecipeId = id,
                        Message = $"配方「{r.DisplayName}」未配置任何原料条件。"
                    });
                }
                else
                {
                    for (int j = 0; j < r.Ingredients.Count; j++)
                    {
                        var ing = r.Ingredients[j];
                        if (ing == null) continue;
                        string key = CraftTagUtility.Normalize(ing.TargetKey);
                        if (string.IsNullOrEmpty(key))
                        {
                            issues.Add(new CraftValidationIssue
                            {
                                Severity = CraftValidationSeverity.Error,
                                Recipe = r,
                                RecipeId = id,
                                Message = $"配方「{r.DisplayName}」的第 {j + 1} 条原料未填写 TargetKey。"
                            });
                        }
                        else if (ing.MatchMode == CraftIngredientMatchMode.ExactId &&
                                 knownMaterialIds != null && knownMaterialIds.Count > 0 &&
                                 !knownMaterialIds.Contains(key))
                        {
                            issues.Add(new CraftValidationIssue
                            {
                                Severity = CraftValidationSeverity.Warning,
                                Recipe = r,
                                RecipeId = id,
                                Message = $"配方「{r.DisplayName}」引用的素材 ID「{key}」不在当前注入的素材库中。"
                            });
                        }
                        else if (ing.MatchMode == CraftIngredientMatchMode.ByTag &&
                                 knownTags != null && knownTags.Count > 0 &&
                                 !MatchesAnyKnownTag(knownTags, key))
                        {
                            issues.Add(new CraftValidationIssue
                            {
                                Severity = CraftValidationSeverity.Warning,
                                Recipe = r,
                                RecipeId = id,
                                Message = $"配方「{r.DisplayName}」引用的标签「{key}」未在当前注入的标签库中出现。"
                            });
                        }
                    }
                }

                // External condition key validation
                if (r.Conditions != null && r.Conditions.Count > 0)
                {
                    for (int c = 0; c < r.Conditions.Count; c++)
                    {
                        var cond = r.Conditions[c];
                        if (cond == null) continue;
                        string condKey = cond.Key?.Trim() ?? string.Empty;
                        if (string.IsNullOrEmpty(condKey))
                        {
                            issues.Add(new CraftValidationIssue
                            {
                                Severity = CraftValidationSeverity.Error,
                                Recipe = r,
                                RecipeId = id,
                                Message = $"配方「{r.DisplayName}」的第 {c + 1} 条外部条件未填写 Key。"
                            });
                        }
                        else if (externalConditionKeys != null && externalConditionKeys.Count > 0 && !externalConditionKeys.Contains(condKey))
                        {
                            issues.Add(new CraftValidationIssue
                            {
                                Severity = CraftValidationSeverity.Warning,
                                Recipe = r,
                                RecipeId = id,
                                Message = $"配方「{r.DisplayName}」引用的外部条件 Key「{condKey}」未在已注册的 Provider 中出现。"
                            });
                        }
                    }
                }

                // Infinite loop guard warning: Auto-trigger + consumes nothing + unlimited executions
                if (r.Enabled &&
                    r.TriggerMode == CraftTriggerMode.Auto &&
                    r.MaxExecutions == 0 &&
                    !r.HasAnyConsumedIngredient())
                {
                    issues.Add(new CraftValidationIssue
                    {
                        Severity = CraftValidationSeverity.Warning,
                        Recipe = r,
                        RecipeId = id,
                        Message = $"配方「{r.DisplayName}」为自动触发、全不消耗原料且无次数上限：建议设置 MaxExecutions = 1，避免重复结算。"
                    });
                }
            }

            DetectAutoCraftCycles(recipes, issues);
            return issues;
        }

        private static bool MatchesAnyKnownTag(ISet<string> knownTags, string requiredTag)
        {
            foreach (var t in knownTags)
            {
                if (CraftTagUtility.MatchesTag(t, requiredTag))
                    return true;
            }
            return false;
        }

        private static void DetectAutoCraftCycles(IReadOnlyList<CraftRecipe> recipes, List<CraftValidationIssue> issues)
        {
            // Build directed graph: ExactId input -> output ID for enabled Auto recipes
            var graph = new Dictionary<string, List<(string toId, CraftRecipe recipe)>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                if (r == null || !r.Enabled || r.TriggerMode != CraftTriggerMode.Auto)
                    continue;
                if (r.Ingredients == null || r.Outputs == null)
                    continue;

                for (int a = 0; a < r.Ingredients.Count; a++)
                {
                    var ing = r.Ingredients[a];
                    if (ing == null || ing.MatchMode != CraftIngredientMatchMode.ExactId || string.IsNullOrWhiteSpace(ing.TargetKey))
                        continue;

                    string fromId = ing.TargetKey.Trim();
                    if (!graph.TryGetValue(fromId, out var edges))
                    {
                        edges = new List<(string, CraftRecipe)>();
                        graph[fromId] = edges;
                    }

                    for (int b = 0; b < r.Outputs.Count; b++)
                    {
                        var outItem = r.Outputs[b];
                        if (outItem == null || string.IsNullOrWhiteSpace(outItem.Id))
                            continue;
                        edges.Add((outItem.Id.Trim(), r));
                    }
                }
            }

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var inStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var reportedRecipes = new HashSet<CraftRecipe>();

            foreach (var node in graph.Keys)
            {
                if (!visited.Contains(node))
                    DfsCycle(node, graph, visited, inStack, reportedRecipes, issues);
            }
        }

        private static void DfsCycle(
            string node,
            Dictionary<string, List<(string toId, CraftRecipe recipe)>> graph,
            HashSet<string> visited,
            HashSet<string> inStack,
            HashSet<CraftRecipe> reportedRecipes,
            List<CraftValidationIssue> issues)
        {
            visited.Add(node);
            inStack.Add(node);

            if (graph.TryGetValue(node, out var edges))
            {
                for (int i = 0; i < edges.Count; i++)
                {
                    var (next, recipe) = edges[i];
                    if (inStack.Contains(next))
                    {
                        if (reportedRecipes.Add(recipe))
                        {
                            issues.Add(new CraftValidationIssue
                            {
                                Severity = CraftValidationSeverity.Warning,
                                Recipe = recipe,
                                RecipeId = recipe.Id,
                                Message = $"检测到潜在自动合成环路：配方「{recipe.DisplayName}」({node} → {next}) 可能形成循环触发。"
                            });
                        }
                    }
                    else if (!visited.Contains(next))
                    {
                        DfsCycle(next, graph, visited, inStack, reportedRecipes, issues);
                    }
                }
            }

            inStack.Remove(node);
        }
    }
}
