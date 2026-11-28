using System;
using System.Collections.Generic;

namespace WWCraft
{
    public sealed class SystemCraftRandom : ICraftRandom
    {
        private readonly Random _rng;

        public SystemCraftRandom() => _rng = new Random();
        public SystemCraftRandom(int seed) => _rng = new Random(seed);

        public float NextFloat01() => (float)_rng.NextDouble();
    }

    public sealed class DefaultCraftOutputResolver : ICraftOutputResolver
    {
        public void ResolveOutputs(
            CraftRecipe recipe,
            CraftMatchResult match,
            ICraftRandom rng,
            object context,
            List<CraftProducedOutput> results)
        {
            if (recipe == null || recipe.Outputs == null || recipe.Outputs.Count == 0)
                return;

            var rollGroups = new Dictionary<string, List<CraftOutput>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < recipe.Outputs.Count; i++)
            {
                var output = recipe.Outputs[i];
                if (output == null || string.IsNullOrWhiteSpace(output.Id) || output.Count <= 0)
                    continue;

                if (string.IsNullOrWhiteSpace(output.RollGroup))
                {
                    float chance = Math.Clamp(output.Chance, 0f, 1f);
                    if (chance >= 1f || (chance > 0f && rng.NextFloat01() < chance))
                    {
                        results.Add(new CraftProducedOutput(
                            output.Id.Trim(),
                            output.Count,
                            output.Tags != null ? output.Tags.ToArray() : Array.Empty<string>()));
                    }
                }
                else
                {
                    string g = output.RollGroup.Trim();
                    if (!rollGroups.TryGetValue(g, out var list))
                    {
                        list = new List<CraftOutput>();
                        rollGroups[g] = list;
                    }
                    list.Add(output);
                }
            }

            foreach (var kv in rollGroups)
            {
                var group = kv.Value;
                float totalWeight = 0f;
                for (int i = 0; i < group.Count; i++)
                    totalWeight += Math.Max(0f, group[i].Weight);

                if (totalWeight <= 0f)
                    continue;

                float roll = rng.NextFloat01() * totalWeight;
                float acc = 0f;
                CraftOutput chosen = group[group.Count - 1];
                for (int i = 0; i < group.Count; i++)
                {
                    acc += Math.Max(0f, group[i].Weight);
                    if (roll < acc)
                    {
                        chosen = group[i];
                        break;
                    }
                }

                results.Add(new CraftProducedOutput(
                    chosen.Id.Trim(),
                    chosen.Count,
                    chosen.Tags != null ? chosen.Tags.ToArray() : Array.Empty<string>()));
            }
        }
    }

    /// <summary>
    /// Pure C# synthesis/crafting orchestrator supporting Manual, Auto-Chain, Batch settlement,
    /// execution limits, custom predicates/conditions/resolvers, and save-state snapshots.
    /// </summary>
    public sealed class CraftService
    {
        private readonly CraftDatabase _database;
        private readonly Dictionary<string, ICraftPredicate> _predicates = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _executionCounts = new(StringComparer.OrdinalIgnoreCase);

        public CraftDatabase Database => _database;
        public ICraftConditionEvaluator ConditionEvaluator { get; set; }
        public ICraftOutputResolver OutputResolver { get; set; }
        public ICraftRandom Random { get; set; }
        public int MaxChainDepth { get; set; } = 16;

        public event Action<CraftExecutionResult> Crafted;

        public CraftService(
            CraftDatabase database,
            ICraftConditionEvaluator conditionEvaluator = null,
            ICraftOutputResolver outputResolver = null,
            ICraftRandom random = null)
        {
            _database = database;
            ConditionEvaluator = conditionEvaluator;
            OutputResolver = outputResolver ?? new DefaultCraftOutputResolver();
            Random = random ?? new SystemCraftRandom();
        }

        public void RegisterPredicate(string key, ICraftPredicate predicate)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;
            if (predicate == null)
                _predicates.Remove(key.Trim());
            else
                _predicates[key.Trim()] = predicate;
        }

        public int GetExecutionCount(string recipeId)
        {
            if (string.IsNullOrWhiteSpace(recipeId))
                return 0;
            return _executionCounts.TryGetValue(recipeId.Trim(), out int count) ? count : 0;
        }

        public void ResetExecutionCounts()
        {
            _executionCounts.Clear();
        }

        public CraftMatchResult EvaluateRecipe(CraftRecipe recipe, IReadOnlyList<CraftEntry> pool, object context = null)
        {
            int count = recipe != null ? GetExecutionCount(recipe.Id) : 0;
            return CraftMatcher.Evaluate(recipe, pool, _predicates, ConditionEvaluator, context, count);
        }

        public CraftMatchResult EvaluateRecipeById(string recipeId, IReadOnlyList<CraftEntry> pool, object context = null)
        {
            var recipe = _database != null ? _database.GetRecipeById(recipeId) : null;
            return EvaluateRecipe(recipe, pool, context);
        }

        /// <summary>
        /// Evaluates every enabled recipe matching the optional trigger filter, sorted by priority.
        /// Useful for UI recipe lists, "missing 1 material" highlights, and diagnostics.
        /// </summary>
        public List<CraftMatchResult> QueryRecipes(
            IReadOnlyList<CraftEntry> pool,
            CraftTriggerMode? filterTrigger = null,
            object context = null,
            bool includeDisabled = false)
        {
            var results = new List<CraftMatchResult>();
            if (_database == null)
                return results;

            var ordered = _database.GetRecipesOrderedByPriority();
            for (int i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                if (r == null) continue;
                if (!includeDisabled && !r.Enabled) continue;
                if (filterTrigger.HasValue && r.TriggerMode != filterTrigger.Value) continue;

                results.Add(EvaluateRecipe(r, pool, context));
            }
            return results;
        }

        /// <summary>
        /// Finds the highest-priority recipe satisfied by the pool. If none matches, returns the closest
        /// failure diagnostic (highest Progress01) so UI can tell the player why crafting failed.
        /// </summary>
        public CraftMatchResult TryMatchBestRecipe(
            IReadOnlyList<CraftEntry> pool,
            CraftTriggerMode? filterTrigger = null,
            object context = null)
        {
            if (_database == null)
            {
                return new CraftMatchResult { FailureReason = "未配置合成数据库 (CraftDatabase)。" };
            }

            var ordered = _database.GetRecipesOrderedByPriority();
            CraftMatchResult bestFailure = null;
            int enabledCount = 0;

            for (int i = 0; i < ordered.Count; i++)
            {
                var recipe = ordered[i];
                if (recipe == null || !recipe.Enabled)
                    continue;
                if (filterTrigger.HasValue && recipe.TriggerMode != filterTrigger.Value)
                    continue;

                enabledCount++;
                var match = EvaluateRecipe(recipe, pool, context);
                if (match.Success)
                    return match;

                if (bestFailure == null ||
                    (match.HasExtraUnmatchedEntries && !bestFailure.HasExtraUnmatchedEntries) ||
                    match.Progress01 > bestFailure.Progress01)
                {
                    bestFailure = match;
                }
            }

            if (enabledCount == 0)
                return new CraftMatchResult { FailureReason = "当前没有可用的启用配方。" };

            return bestFailure ?? new CraftMatchResult { FailureReason = "当前素材不符合任何配方条件。" };
        }

        /// <summary>
        /// Executes a manual (or specific target) craft against the pool.
        /// Does not mutate the caller's pool directly; returns Match.MatchedSlices and ProducedOutputs for the host to apply.
        /// </summary>
        public CraftExecutionResult TryCraftManual(
            IReadOnlyList<CraftEntry> pool,
            string targetRecipeId = null,
            object context = null,
            bool allowAnyTriggerMode = false)
        {
            CraftMatchResult match;
            if (!string.IsNullOrWhiteSpace(targetRecipeId))
            {
                match = EvaluateRecipeById(targetRecipeId, pool, context);
            }
            else
            {
                match = TryMatchBestRecipe(
                    pool,
                    allowAnyTriggerMode ? null : CraftTriggerMode.Manual,
                    context);
            }

            return ExecuteMatched(match, context);
        }

        /// <summary>
        /// Executes all matching Batch-mode recipes once against the pool (e.g. end-of-round talent settlement).
        /// </summary>
        public List<CraftExecutionResult> ExecuteBatchSettlement(
            IReadOnlyList<CraftEntry> pool,
            object context = null)
        {
            var results = new List<CraftExecutionResult>();
            if (_database == null)
                return results;

            var workingPool = ClonePool(pool);
            var ordered = _database.GetRecipesOrderedByPriority();
            for (int i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                if (r == null || !r.Enabled || r.TriggerMode != CraftTriggerMode.Batch)
                    continue;

                var match = EvaluateRecipe(r, workingPool, context);
                if (!match.Success)
                    continue;

                var exec = ExecuteMatched(match, context);
                if (exec.Success)
                {
                    results.Add(exec);
                    ApplyExecutionToPool(workingPool, exec, null);
                }
            }
            return results;
        }

        /// <summary>
        /// Evaluates and chains Auto-mode recipes up to MaxChainDepth (e.g. 3x 1-star -> 2-star -> 3-star,
        /// or instant talent synergy settlement). Prevents infinite loops on keep-only recipes.
        /// </summary>
        public CraftChainResult ExecuteAutoCraftChain(
            IReadOnlyList<CraftEntry> initialPool,
            object context = null,
            Func<string, IReadOnlyList<string>> outputTagResolver = null)
        {
            var chain = new CraftChainResult();
            var workingPool = ClonePool(initialPool);

            if (_database == null)
            {
                chain.FinalPool.AddRange(workingPool);
                return chain;
            }

            int maxDepth = Math.Max(1, MaxChainDepth);
            var firedKeepOnlyInThisChain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int step = 0; step < maxDepth; step++)
            {
                var ordered = _database.GetRecipesOrderedByPriority();
                CraftMatchResult matched = null;

                for (int i = 0; i < ordered.Count; i++)
                {
                    var r = ordered[i];
                    if (r == null || !r.Enabled || r.TriggerMode != CraftTriggerMode.Auto)
                        continue;

                    // Prevent infinite loop when a recipe consumes nothing and already fired in this chain pass
                    if (!r.HasAnyConsumedIngredient() && firedKeepOnlyInThisChain.Contains(r.Id))
                        continue;

                    var candidate = EvaluateRecipe(r, workingPool, context);
                    if (candidate.Success)
                    {
                        matched = candidate;
                        break;
                    }
                }

                if (matched == null)
                    break;

                var exec = ExecuteMatched(matched, context);
                if (!exec.Success)
                    break;

                if (!matched.Recipe.HasAnyConsumedIngredient())
                    firedKeepOnlyInThisChain.Add(matched.Recipe.Id);

                chain.Steps.Add(exec);
                ApplyExecutionToPool(workingPool, exec, outputTagResolver);

                if (step == maxDepth - 1)
                    chain.ReachedMaxDepth = true;
            }

            chain.FinalPool.AddRange(workingPool);
            return chain;
        }

        public CraftSaveState CaptureState()
        {
            var state = new CraftSaveState();
            foreach (var kv in _executionCounts)
            {
                if (kv.Value > 0)
                {
                    state.ExecutionCounts.Add(new CraftExecutionRecord
                    {
                        RecipeId = kv.Key,
                        Count = kv.Value
                    });
                }
            }
            return state;
        }

        public void RestoreState(CraftSaveState state)
        {
            _executionCounts.Clear();
            if (state?.ExecutionCounts == null)
                return;

            for (int i = 0; i < state.ExecutionCounts.Count; i++)
            {
                var rec = state.ExecutionCounts[i];
                if (rec != null && !string.IsNullOrWhiteSpace(rec.RecipeId) && rec.Count > 0)
                    _executionCounts[rec.RecipeId.Trim()] = rec.Count;
            }
        }

        private CraftExecutionResult ExecuteMatched(CraftMatchResult match, object context)
        {
            var exec = new CraftExecutionResult
            {
                Recipe = match?.Recipe,
                Match = match
            };

            if (match == null || !match.Success || match.Recipe == null)
            {
                exec.Success = false;
                exec.FailureReason = match?.FailureReason ?? "未匹配到可用配方。";
                return exec;
            }

            string recipeId = match.Recipe.Id?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(recipeId))
            {
                _executionCounts.TryGetValue(recipeId, out int cur);
                _executionCounts[recipeId] = cur + 1;
            }

            var resolver = OutputResolver ?? new DefaultCraftOutputResolver();
            var rng = Random ?? new SystemCraftRandom();
            resolver.ResolveOutputs(match.Recipe, match, rng, context, exec.ProducedOutputs);

            exec.Success = true;
            Crafted?.Invoke(exec);
            return exec;
        }

        public static List<CraftEntry> ClonePool(IReadOnlyList<CraftEntry> pool)
        {
            var copy = new List<CraftEntry>();
            if (pool == null)
                return copy;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].Count > 0)
                    copy.Add(pool[i]);
            }
            return copy;
        }

        public static void ApplyExecutionToPool(
            List<CraftEntry> pool,
            CraftExecutionResult exec,
            Func<string, IReadOnlyList<string>> outputTagResolver)
        {
            if (pool == null || exec == null || !exec.Success)
                return;

            // 1. Deduct consumed slices
            if (exec.Match?.MatchedSlices != null)
            {
                for (int i = 0; i < exec.Match.MatchedSlices.Count; i++)
                {
                    var slice = exec.Match.MatchedSlices[i];
                    if (!slice.Consume || slice.PoolEntryIndex < 0 || slice.PoolEntryIndex >= pool.Count)
                        continue;

                    var entry = pool[slice.PoolEntryIndex];
                    pool[slice.PoolEntryIndex] = entry.WithCount(Math.Max(0, entry.Count - slice.Quantity));
                }
            }

            // Remove depleted entries
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                if (pool[i].Count <= 0)
                    pool.RemoveAt(i);
            }

            // 2. Append produced outputs so auto-chain can continue
            for (int i = 0; i < exec.ProducedOutputs.Count; i++)
            {
                var produced = exec.ProducedOutputs[i];
                if (string.IsNullOrWhiteSpace(produced.Id) || produced.Count <= 0)
                    continue;

                var tags = produced.Tags;
                if ((tags == null || tags.Count == 0) && outputTagResolver != null)
                    tags = outputTagResolver(produced.Id);

                // Merge with existing stack if same ID & no custom payload/instance key
                bool merged = false;
                for (int j = 0; j < pool.Count; j++)
                {
                    if (string.Equals(pool[j].Id, produced.Id, StringComparison.OrdinalIgnoreCase) &&
                        string.IsNullOrEmpty(pool[j].InstanceKey) &&
                        pool[j].Payload == null)
                    {
                        pool[j] = pool[j].WithCount(pool[j].Count + produced.Count);
                        merged = true;
                        break;
                    }
                }

                if (!merged)
                {
                    pool.Add(new CraftEntry(produced.Id, produced.Count, tags));
                }
            }
        }
    }
}
