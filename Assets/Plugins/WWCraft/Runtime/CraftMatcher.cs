using System;
using System.Collections.Generic;

namespace WWCraft
{
    /// <summary>
    /// Stateless rule matcher with strictness-ordered backtracking.
    /// Avoids greedy conflicts between ExactId and ByTag ingredients,
    /// supports DistinctById, Consume/Keep, and Contains vs ExactPool modes.
    /// </summary>
    public static class CraftMatcher
    {
        private const int MaxBacktrackSteps = 4096;

        public static CraftMatchResult Evaluate(
            CraftRecipe recipe,
            IReadOnlyList<CraftEntry> pool,
            IReadOnlyDictionary<string, ICraftPredicate> predicates = null,
            ICraftConditionEvaluator conditionEvaluator = null,
            object context = null,
            int currentExecutionCount = 0)
        {
            var result = new CraftMatchResult { Recipe = recipe };

            if (recipe == null)
            {
                result.FailureReason = "配方为空。";
                return result;
            }

            if (!recipe.Enabled)
            {
                result.FailureReason = $"配方「{recipe.DisplayName}」未启用。";
                return result;
            }

            if (recipe.MaxExecutions > 0 && currentExecutionCount >= recipe.MaxExecutions)
            {
                result.ReachedExecutionLimit = true;
                result.FailureReason = $"配方「{recipe.DisplayName}」已达到最大执行次数上限 ({recipe.MaxExecutions})。";
                return result;
            }

            // 1. Check external recipe-level conditions first
            if (recipe.Conditions != null && recipe.Conditions.Count > 0)
            {
                for (int i = 0; i < recipe.Conditions.Count; i++)
                {
                    var cond = recipe.Conditions[i];
                    if (cond == null || string.IsNullOrWhiteSpace(cond.Key))
                        continue;

                    bool raw = conditionEvaluator != null && conditionEvaluator.Evaluate(cond.Key.Trim(), cond.Parameter ?? string.Empty, context);
                    bool passed = cond.Negate ? !raw : raw;
                    if (!passed)
                    {
                        result.FailedExternalCondition = true;
                        result.FailedConditionKey = cond.Key;
                        result.FailureReason = $"未满足外部条件：{cond.Key}";
                        return result;
                    }
                }
            }

            // 2. Collect active ingredients
            var activeIndices = new List<int>();
            if (recipe.Ingredients != null)
            {
                for (int i = 0; i < recipe.Ingredients.Count; i++)
                {
                    var ing = recipe.Ingredients[i];
                    if (ing != null && ing.Count > 0)
                        activeIndices.Add(i);
                }
            }

            int poolCount = pool?.Count ?? 0;
            if (activeIndices.Count == 0)
            {
                if (recipe.PoolMatchMode == CraftPoolMatchMode.ExactPool && HasAnyPositiveCount(pool))
                {
                    result.HasExtraUnmatchedEntries = true;
                    result.FailureReason = "严格模式：存在配方未要求的多余素材。";
                    return result;
                }

                result.Success = true;
                result.Progress01 = 1f;
                return result;
            }

            // 3. Sort ingredients from most constrained to least constrained
            activeIndices.Sort((a, b) => CompareIngredientStrictness(recipe.Ingredients[a], recipe.Ingredients[b]));

            // 4. Precompute matching candidate pool indices per ingredient
            var candidatesBySlot = new List<int>[activeIndices.Count];
            for (int slot = 0; slot < activeIndices.Count; slot++)
            {
                var ing = recipe.Ingredients[activeIndices[slot]];
                var list = new List<int>();
                for (int p = 0; p < poolCount; p++)
                {
                    var entry = pool[p];
                    if (entry.Count <= 0)
                        continue;
                    if (MatchesEntry(entry, ing, predicates, context))
                        list.Add(p);
                }
                candidatesBySlot[slot] = list;
            }

            // 5. Try backtracking assignment (with ExactPool check if enabled)
            var remaining = new int[poolCount];
            for (int p = 0; p < poolCount; p++)
                remaining[p] = Math.Max(0, pool[p].Count);

            var workingSlices = new List<CraftMatchedSlice>();
            int budget = MaxBacktrackSteps;
            bool requireExactPool = recipe.PoolMatchMode == CraftPoolMatchMode.ExactPool;

            if (TryAssignSlot(0, recipe, activeIndices, candidatesBySlot, pool, remaining, workingSlices, requireExactPool, ref budget))
            {
                result.Success = true;
                result.Progress01 = 1f;
                result.MatchedSlices.AddRange(workingSlices);
                return result;
            }

            // 6. If ExactPool failed, check whether Contains would have succeeded (to give an exact diagnostic!)
            if (requireExactPool)
            {
                for (int p = 0; p < poolCount; p++)
                    remaining[p] = Math.Max(0, pool[p].Count);
                workingSlices.Clear();
                budget = MaxBacktrackSteps;

                if (TryAssignSlot(0, recipe, activeIndices, candidatesBySlot, pool, remaining, workingSlices, requireExactPool: false, ref budget))
                {
                    result.HasExtraUnmatchedEntries = true;
                    result.Progress01 = 1f;
                    result.MatchedSlices.AddRange(workingSlices);
                    result.FailureReason = "严格模式：包含配方以外的多余素材。";
                    return result;
                }
            }

            // 7. Compute per-ingredient missing diagnostics and progress ratio
            ComputeMissingDiagnostics(recipe, activeIndices, candidatesBySlot, pool, result);
            return result;
        }

        private static bool TryAssignSlot(
            int slot,
            CraftRecipe recipe,
            List<int> activeIndices,
            List<int>[] candidatesBySlot,
            IReadOnlyList<CraftEntry> pool,
            int[] remaining,
            List<CraftMatchedSlice> workingSlices,
            bool requireExactPool,
            ref int budget)
        {
            if (budget <= 0)
                return false;

            if (slot >= activeIndices.Count)
            {
                if (!requireExactPool)
                    return true;

                for (int i = 0; i < remaining.Length; i++)
                {
                    if (remaining[i] > 0)
                        return false;
                }
                return true;
            }

            int ingredientIndex = activeIndices[slot];
            var ing = recipe.Ingredients[ingredientIndex];
            var candidates = candidatesBySlot[slot];
            var usedDistinctIds = ing.DistinctById ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;

            return TryAllocateForIngredient(
                slot,
                ingredientIndex,
                ing,
                candidates,
                0,
                ing.Count,
                usedDistinctIds,
                recipe,
                activeIndices,
                candidatesBySlot,
                pool,
                remaining,
                workingSlices,
                requireExactPool,
                ref budget);
        }

        private static bool TryAllocateForIngredient(
            int slot,
            int ingredientIndex,
            CraftIngredient ing,
            List<int> candidates,
            int candPos,
            int needed,
            HashSet<string> usedDistinctIds,
            CraftRecipe recipe,
            List<int> activeIndices,
            List<int>[] candidatesBySlot,
            IReadOnlyList<CraftEntry> pool,
            int[] remaining,
            List<CraftMatchedSlice> workingSlices,
            bool requireExactPool,
            ref int budget)
        {
            if (needed == 0)
            {
                return TryAssignSlot(slot + 1, recipe, activeIndices, candidatesBySlot, pool, remaining, workingSlices, requireExactPool, ref budget);
            }

            if (candPos >= candidates.Count || budget <= 0)
                return false;

            budget--;

            // Quick pruning: check if total available in remaining candidates can possibly satisfy needed
            int maxPossible = 0;
            for (int c = candPos; c < candidates.Count; c++)
            {
                int idx = candidates[c];
                int avail = remaining[idx];
                if (avail <= 0) continue;
                if (ing.DistinctById)
                {
                    if (!usedDistinctIds.Contains(pool[idx].Id))
                        maxPossible += 1;
                }
                else
                {
                    maxPossible += avail;
                }
            }
            if (maxPossible < needed)
                return false;

            int entryIdx = candidates[candPos];
            int available = remaining[entryIdx];
            var entry = pool[entryIdx];
            bool canUseDistinct = !ing.DistinctById || !usedDistinctIds.Contains(entry.Id);

            if (available > 0 && canUseDistinct)
            {
                int maxTake = ing.DistinctById ? 1 : Math.Min(available, needed);
                for (int take = maxTake; take >= 1; take--)
                {
                    remaining[entryIdx] -= take;
                    if (ing.DistinctById)
                        usedDistinctIds.Add(entry.Id);
                    workingSlices.Add(new CraftMatchedSlice(
                        ingredientIndex,
                        entryIdx,
                        entry.InstanceKey,
                        entry.Id,
                        take,
                        ing.Consume,
                        entry.Payload));

                    if (TryAllocateForIngredient(
                        slot,
                        ingredientIndex,
                        ing,
                        candidates,
                        candPos + 1,
                        needed - take,
                        usedDistinctIds,
                        recipe,
                        activeIndices,
                        candidatesBySlot,
                        pool,
                        remaining,
                        workingSlices,
                        requireExactPool,
                        ref budget))
                    {
                        return true;
                    }

                    workingSlices.RemoveAt(workingSlices.Count - 1);
                    if (ing.DistinctById)
                        usedDistinctIds.Remove(entry.Id);
                    remaining[entryIdx] += take;
                }
            }

            // Try skipping this candidate entry (needed for overlapping Tag/ExactId backtracking)
            return TryAllocateForIngredient(
                slot,
                ingredientIndex,
                ing,
                candidates,
                candPos + 1,
                needed,
                usedDistinctIds,
                recipe,
                activeIndices,
                candidatesBySlot,
                pool,
                remaining,
                workingSlices,
                requireExactPool,
                ref budget);
        }

        private static void ComputeMissingDiagnostics(
            CraftRecipe recipe,
            List<int> activeIndices,
            List<int>[] candidatesBySlot,
            IReadOnlyList<CraftEntry> pool,
            CraftMatchResult result)
        {
            int totalRequired = 0;
            int totalSatisfied = 0;
            var remaining = new int[pool?.Count ?? 0];
            for (int p = 0; p < remaining.Length; p++)
                remaining[p] = Math.Max(0, pool[p].Count);

            for (int slot = 0; slot < activeIndices.Count; slot++)
            {
                int ingIdx = activeIndices[slot];
                var ing = recipe.Ingredients[ingIdx];
                var candidates = candidatesBySlot[slot];

                int matched = 0;
                var distinctIds = ing.DistinctById ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;

                for (int c = 0; c < candidates.Count && matched < ing.Count; c++)
                {
                    int entryIdx = candidates[c];
                    int avail = remaining[entryIdx];
                    if (avail <= 0) continue;

                    if (ing.DistinctById)
                    {
                        if (!distinctIds.Add(pool[entryIdx].Id))
                            continue;
                        remaining[entryIdx] -= 1;
                        matched += 1;
                    }
                    else
                    {
                        int take = Math.Min(avail, ing.Count - matched);
                        remaining[entryIdx] -= take;
                        matched += take;
                    }
                }

                totalRequired += ing.Count;
                totalSatisfied += matched;

                if (matched < ing.Count)
                {
                    result.MissingIngredients.Add(new CraftMissingIngredient(ingIdx, ing, ing.Count, matched));
                }
            }

            result.Progress01 = totalRequired > 0 ? (float)totalSatisfied / totalRequired : 0f;

            if (result.MissingIngredients.Count > 0)
            {
                var first = result.MissingIngredients[0];
                string target = string.IsNullOrWhiteSpace(first.Ingredient.TargetKey) ? "(未指定)" : first.Ingredient.TargetKey;
                string modeLabel = first.Ingredient.MatchMode switch
                {
                    CraftIngredientMatchMode.ByTag => $"标签 [{target}]",
                    CraftIngredientMatchMode.CustomPredicate => $"条件 [{target}]",
                    _ => $"素材 [{target}]"
                };
                result.FailureReason = result.MissingIngredients.Count == 1
                    ? $"缺少 {modeLabel} ×{first.Missing}"
                    : $"缺少 {modeLabel} ×{first.Missing} 等 {result.MissingIngredients.Count} 项条件";
            }
            else
            {
                result.FailureReason = "素材组合存在冲突，无法同时满足所有条件。";
            }
        }

        private static bool MatchesEntry(
            in CraftEntry entry,
            CraftIngredient ingredient,
            IReadOnlyDictionary<string, ICraftPredicate> predicates,
            object context)
        {
            string target = CraftTagUtility.Normalize(ingredient.TargetKey);
            switch (ingredient.MatchMode)
            {
                case CraftIngredientMatchMode.ExactId:
                    return !string.IsNullOrEmpty(target) &&
                           string.Equals(entry.Id, target, StringComparison.OrdinalIgnoreCase);

                case CraftIngredientMatchMode.ByTag:
                    return !string.IsNullOrEmpty(target) && entry.HasTag(target);

                case CraftIngredientMatchMode.CustomPredicate:
                    if (predicates != null && !string.IsNullOrEmpty(target) && predicates.TryGetValue(target, out var pred) && pred != null)
                        return pred.Matches(entry, ingredient, context);
                    return false;

                default:
                    return false;
            }
        }

        private static int CompareIngredientStrictness(CraftIngredient a, CraftIngredient b)
        {
            int scoreA = GetStrictnessScore(a);
            int scoreB = GetStrictnessScore(b);
            return scoreB.CompareTo(scoreA);
        }

        private static int GetStrictnessScore(CraftIngredient ing)
        {
            if (ing == null) return 0;
            return ing.MatchMode switch
            {
                CraftIngredientMatchMode.ExactId => 1000,
                CraftIngredientMatchMode.CustomPredicate => 600 + (ing.DistinctById ? 50 : 0),
                CraftIngredientMatchMode.ByTag => 100 + CraftTagUtility.GetHierarchyDepth(ing.TargetKey) * 20 + (ing.DistinctById ? 10 : 0),
                _ => 0
            };
        }

        private static bool HasAnyPositiveCount(IReadOnlyList<CraftEntry> pool)
        {
            if (pool == null) return false;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].Count > 0)
                    return true;
            }
            return false;
        }
    }
}
