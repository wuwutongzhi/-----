using System;
using System.Collections.Generic;

namespace WWCraft
{
    public readonly struct CraftMatchedSlice
    {
        public readonly int IngredientIndex;
        public readonly int PoolEntryIndex;
        public readonly string InstanceKey;
        public readonly string EntryId;
        public readonly int Quantity;
        public readonly bool Consume;
        public readonly object EntryPayload;

        public CraftMatchedSlice(
            int ingredientIndex,
            int poolEntryIndex,
            string instanceKey,
            string entryId,
            int quantity,
            bool consume,
            object entryPayload)
        {
            IngredientIndex = ingredientIndex;
            PoolEntryIndex = poolEntryIndex;
            InstanceKey = instanceKey ?? string.Empty;
            EntryId = entryId ?? string.Empty;
            Quantity = quantity;
            Consume = consume;
            EntryPayload = entryPayload;
        }
    }

    public readonly struct CraftMissingIngredient
    {
        public readonly int IngredientIndex;
        public readonly CraftIngredient Ingredient;
        public readonly int Required;
        public readonly int Available;
        public readonly int Missing;

        public CraftMissingIngredient(int ingredientIndex, CraftIngredient ingredient, int required, int available)
        {
            IngredientIndex = ingredientIndex;
            Ingredient = ingredient;
            Required = required;
            Available = Math.Min(required, Math.Max(0, available));
            Missing = Math.Max(0, required - Available);
        }
    }

    public sealed class CraftMatchResult
    {
        public bool Success { get; internal set; }
        public CraftRecipe Recipe { get; internal set; }
        public List<CraftMatchedSlice> MatchedSlices { get; } = new();
        public List<CraftMissingIngredient> MissingIngredients { get; } = new();
        public bool FailedExternalCondition { get; internal set; }
        public string FailedConditionKey { get; internal set; } = string.Empty;
        public bool ReachedExecutionLimit { get; internal set; }
        public bool HasExtraUnmatchedEntries { get; internal set; }
        public float Progress01 { get; internal set; }
        public string FailureReason { get; internal set; } = string.Empty;
    }

    public readonly struct CraftProducedOutput
    {
        public readonly string Id;
        public readonly int Count;
        public readonly IReadOnlyList<string> Tags;

        public CraftProducedOutput(string id, int count, IReadOnlyList<string> tags = null)
        {
            Id = id ?? string.Empty;
            Count = Math.Max(0, count);
            Tags = tags ?? Array.Empty<string>();
        }
    }

    public sealed class CraftExecutionResult
    {
        public bool Success { get; internal set; }
        public CraftRecipe Recipe { get; internal set; }
        public CraftMatchResult Match { get; internal set; }
        public List<CraftProducedOutput> ProducedOutputs { get; } = new();
        public string FailureReason { get; internal set; } = string.Empty;
    }

    public sealed class CraftChainResult
    {
        public List<CraftExecutionResult> Steps { get; } = new();
        public List<CraftEntry> FinalPool { get; } = new();
        public bool ReachedMaxDepth { get; internal set; }
        public bool CraftedAny => Steps.Count > 0;
    }

    [Serializable]
    public sealed class CraftExecutionRecord
    {
        public string RecipeId;
        public int Count;
    }

    [Serializable]
    public sealed class CraftSaveState
    {
        public List<CraftExecutionRecord> ExecutionCounts = new();
    }

    public enum CraftValidationSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2
    }

    public sealed class CraftValidationIssue
    {
        public CraftValidationSeverity Severity;
        public string RecipeId;
        public CraftRecipe Recipe;
        public string Message;
    }
}
