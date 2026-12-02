using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace WWCraft.Tests
{
    public sealed class WWCraftEngineTests
    {
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private CraftDatabase CreateDb(params CraftRecipe[] recipes)
        {
            var db = ScriptableObject.CreateInstance<CraftDatabase>();
            _created.Add(db);
            for (int i = 0; i < recipes.Length; i++)
                db.AddRecipeReference(recipes[i]);
            return db;
        }

        private CraftRecipe CreateRecipe(string id, string name = null)
        {
            var r = ScriptableObject.CreateInstance<CraftRecipe>();
            r.Id = id;
            r.DisplayName = name ?? id;
            _created.Add(r);
            return r;
        }

        [Test]
        public void Backtracking_ResolvesExactIdAndTagOverlapWithoutGreedyFailure()
        {
            // Pool has [fire_core (Fire), fire_shard (Fire)].
            // Recipe puts ByTag(Fire) BEFORE ExactId(fire_core) - greedy matching would fail, backtracking must succeed.
            var recipe = CreateRecipe("fire_blade");
            recipe.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ByTag, TargetKey = "Element.Fire", Count = 1 });
            recipe.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "fire_core", Count = 1 });

            var pool = new List<CraftEntry>
            {
                new("fire_core", 1, new[] { "Element.Fire.Core" }),
                new("fire_shard", 1, new[] { "Element.Fire.Shard" })
            };

            var res = CraftMatcher.Evaluate(recipe, pool);
            Assert.IsTrue(res.Success);
            Assert.AreEqual(2, res.MatchedSlices.Count);
        }

        [Test]
        public void ExactPool_RejectsExtraItems_WhileContains_AllowsExtraItems()
        {
            var exactRecipe = CreateRecipe("pack_exact");
            exactRecipe.PoolMatchMode = CraftPoolMatchMode.ExactPool;
            exactRecipe.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "fbx_vivian", Count = 1 });
            exactRecipe.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "act_dance", Count = 1 });

            var poolWithJunk = new List<CraftEntry>
            {
                new("fbx_vivian", 1, new[] { "File.Fbx" }),
                new("act_dance", 1, new[] { "File.Act" }),
                new("random_note", 1, new[] { "File.Txt" })
            };

            var exactFail = CraftMatcher.Evaluate(exactRecipe, poolWithJunk);
            Assert.IsFalse(exactFail.Success);
            Assert.IsTrue(exactFail.HasExtraUnmatchedEntries);

            var exactPoolOnly = new List<CraftEntry>
            {
                new("fbx_vivian", 1, new[] { "File.Fbx" }),
                new("act_dance", 1, new[] { "File.Act" })
            };
            Assert.IsTrue(CraftMatcher.Evaluate(exactRecipe, exactPoolOnly).Success);

            exactRecipe.PoolMatchMode = CraftPoolMatchMode.Contains;
            Assert.IsTrue(CraftMatcher.Evaluate(exactRecipe, poolWithJunk).Success);
        }

        [Test]
        public void HierarchicalTag_AndDistinctById_SupportsRoguelikeTalentSynergy()
        {
            var synergy = CreateRecipe("synergy_inferno");
            synergy.TriggerMode = CraftTriggerMode.Auto;
            synergy.MaxExecutions = 1;
            synergy.Ingredients.Add(new CraftIngredient
            {
                MatchMode = CraftIngredientMatchMode.ByTag,
                TargetKey = "Talent.Fire",
                Count = 3,
                DistinctById = true,
                Consume = false
            });
            synergy.Outputs.Add(new CraftOutput { Id = "ultimate_inferno", Count = 1 });

            var db = CreateDb(synergy);
            var service = new CraftService(db);

            // 3 stacks of the SAME fire talent should NOT satisfy DistinctById = true
            var duplicatePool = new List<CraftEntry>
            {
                new("talent_fireball", 3, new[] { "Talent.Fire.Projectile" })
            };
            var fail = service.EvaluateRecipe(synergy, duplicatePool);
            Assert.IsFalse(fail.Success);
            Assert.AreEqual(1, fail.MissingIngredients.Count);
            Assert.AreEqual(2, fail.MissingIngredients[0].Missing);

            // 3 distinct fire talents satisfy and trigger once without consuming
            var distinctPool = new List<CraftEntry>
            {
                new("talent_fireball", 1, new[] { "Talent.Fire.Projectile" }),
                new("talent_burn", 1, new[] { "Talent.Fire.Dot" }),
                new("talent_nova", 1, new[] { "Talent.Fire.Aoe" })
            };

            var chain = service.ExecuteAutoCraftChain(distinctPool);
            Assert.AreEqual(1, chain.Steps.Count);
            Assert.AreEqual("ultimate_inferno", chain.Steps[0].ProducedOutputs[0].Id);
            // Original 3 talents kept + 1 ultimate added = 4 entries
            Assert.AreEqual(4, chain.FinalPool.Count);

            // Second run must NOT re-trigger because MaxExecutions == 1
            var chain2 = service.ExecuteAutoCraftChain(distinctPool);
            Assert.AreEqual(0, chain2.Steps.Count);
        }

        [Test]
        public void AutoCraftChain_UpgradesStar1ToStar3_AndSavesExecutionCounts()
        {
            var r1 = CreateRecipe("star1_to_2");
            r1.TriggerMode = CraftTriggerMode.Auto;
            r1.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "unit_s1", Count = 3, Consume = true });
            r1.Outputs.Add(new CraftOutput { Id = "unit_s2", Count = 1 });

            var r2 = CreateRecipe("star2_to_3");
            r2.TriggerMode = CraftTriggerMode.Auto;
            r2.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "unit_s2", Count = 3, Consume = true });
            r2.Outputs.Add(new CraftOutput { Id = "unit_s3", Count = 1 });

            var db = CreateDb(r1, r2);
            var service = new CraftService(db);

            // 9 x star1 -> 3 x star2 -> 1 x star3 (4 total craft steps)
            var chain = service.ExecuteAutoCraftChain(new List<CraftEntry> { new("unit_s1", 9) });
            Assert.AreEqual(4, chain.Steps.Count);
            Assert.AreEqual(1, chain.FinalPool.Count);
            Assert.AreEqual("unit_s3", chain.FinalPool[0].Id);
            Assert.AreEqual(1, chain.FinalPool[0].Count);

            var saved = service.CaptureState();
            var restoredService = new CraftService(db);
            restoredService.RestoreState(saved);
            Assert.AreEqual(3, restoredService.GetExecutionCount("star1_to_2"));
            Assert.AreEqual(1, restoredService.GetExecutionCount("star2_to_3"));
        }

        [Test]
        public void Validator_FlagsKeepOnlyUnlimitedAutoCraft_AndCycles()
        {
            var rA = CreateRecipe("loop_a");
            rA.TriggerMode = CraftTriggerMode.Auto;
            rA.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "mat_a", Count = 1, Consume = true });
            rA.Outputs.Add(new CraftOutput { Id = "mat_b", Count = 1 });

            var rB = CreateRecipe("loop_b");
            rB.TriggerMode = CraftTriggerMode.Auto;
            rB.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "mat_b", Count = 1, Consume = true });
            rB.Outputs.Add(new CraftOutput { Id = "mat_a", Count = 1 });

            var keepInfinite = CreateRecipe("keep_inf");
            keepInfinite.TriggerMode = CraftTriggerMode.Auto;
            keepInfinite.MaxExecutions = 0;
            keepInfinite.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "mat_x", Count = 1, Consume = false });

            var db = CreateDb(rA, rB, keepInfinite);
            var issues = CraftValidator.Validate(db);

            Assert.IsTrue(issues.Exists(i => i.Recipe == keepInfinite && i.Severity == CraftValidationSeverity.Warning));
            Assert.IsTrue(issues.Exists(i => (i.Recipe == rA || i.Recipe == rB) && i.Message.Contains("环路")));
        }

        [Test]
        public void Validator_ChecksExternalOnlyMode_And_ConditionKeys()
        {
            var r = CreateRecipe("cond_recipe");
            r.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "item_a", Count = 1 });
            r.Outputs.Add(new CraftOutput { Id = "item_out", Count = 1 });
            r.Conditions.Add(new CraftConditionEntry { Key = "" });
            r.Conditions.Add(new CraftConditionEntry { Key = "unknown_flag", Parameter = "true" });

            var db = CreateDb(r);
            db.UseExternalItemProviderOnly = true;
            db.MutableMaterials.Add(new CraftMaterialDef { Id = "legacy_mat", DisplayName = "残留内置素材" });

            var knownConds = new HashSet<string> { "pet.form", "story.day" };
            var issues = CraftValidator.Validate(db, new HashSet<string> { "item_a" }, null, knownConds);

            Assert.IsTrue(issues.Exists(i => i.Severity == CraftValidationSeverity.Warning && i.Message.Contains("仅外部物品源模式")));
            Assert.IsTrue(issues.Exists(i => i.Recipe == r && i.Severity == CraftValidationSeverity.Error && i.Message.Contains("未填写 Key")));
            Assert.IsTrue(issues.Exists(i => i.Recipe == r && i.Severity == CraftValidationSeverity.Warning && i.Message.Contains("unknown_flag")));
        }
    }
}
