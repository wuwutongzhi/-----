using System.Collections.Generic;

namespace WWCraft
{
    /// <summary>
    /// Custom per-entry matcher used when CraftIngredient.MatchMode == CustomPredicate.
    /// </summary>
    public interface ICraftPredicate
    {
        bool Matches(in CraftEntry entry, CraftIngredient ingredient, object context);
    }

    /// <summary>
    /// Evaluates external recipe-level conditions (e.g. workbench proximity, level, flag, currency).
    /// </summary>
    public interface ICraftConditionEvaluator
    {
        bool Evaluate(string conditionKey, string parameter, object context);
    }

    /// <summary>
    /// Deterministic/injectable RNG for chance & weighted roll-group outputs.
    /// </summary>
    public interface ICraftRandom
    {
        /// <summary>Returns a value in [0, 1).</summary>
        float NextFloat01();
    }

    /// <summary>
    /// Resolves a recipe's configured outputs into concrete produced items.
    /// </summary>
    public interface ICraftOutputResolver
    {
        void ResolveOutputs(CraftRecipe recipe, CraftMatchResult match, ICraftRandom rng, object context, List<CraftProducedOutput> results);
    }
}
