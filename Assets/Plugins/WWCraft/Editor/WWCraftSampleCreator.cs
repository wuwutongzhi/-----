using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WWCraft.Editor
{
    public static class WWCraftSampleCreator
    {
        [MenuItem("WW/Craft/示例/创建综合示例库 (装备打造 + 自动升星 + 肉鸽天赋结算)", false, 119)]
        public static void CreateComprehensiveSample()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "创建 WWCraft 综合示例库",
                "WWCraft_SampleDatabase",
                "asset",
                "选择示例 CraftDatabase 资产的保存位置",
                "Assets");

            if (string.IsNullOrEmpty(path))
                return;

            var db = ScriptableObject.CreateInstance<CraftDatabase>();
            db.DatabaseName = "WWCraft 综合示例库";
            AssetDatabase.CreateAsset(db, path);

            // Seed built-in materials so the sample works 100% standalone in any project
            db.MutableMaterials.AddRange(new[]
            {
                new CraftMaterialDef { Id = "iron_ore", DisplayName = "铁矿石", Category = "矿石", Tags = new List<string> { "Material.Ore" }, AccentColor = new Color(0.55f, 0.60f, 0.68f, 1f) },
                new CraftMaterialDef { Id = "fire_essence", DisplayName = "烈焰精华", Category = "元素", Tags = new List<string> { "Element.Fire" }, AccentColor = new Color(0.92f, 0.36f, 0.18f, 1f) },
                new CraftMaterialDef { Id = "tool_hammer", DisplayName = "锻造锤", Category = "工具", Tags = new List<string> { "Tool.Smith" }, AccentColor = new Color(0.76f, 0.62f, 0.28f, 1f) },
                new CraftMaterialDef { Id = "weapon_flame_sword", DisplayName = "烈焰长剑", Category = "装备", Tags = new List<string> { "Weapon.Sword", "Element.Fire" }, AccentColor = new Color(0.95f, 0.45f, 0.20f, 1f) },
                new CraftMaterialDef { Id = "kobold_s1", DisplayName = "一星狗头人", Category = "单位", Tags = new List<string> { "Unit.Kobold", "Tier.1" }, AccentColor = new Color(0.45f, 0.72f, 0.42f, 1f) },
                new CraftMaterialDef { Id = "kobold_s2", DisplayName = "二星狗头人", Category = "单位", Tags = new List<string> { "Unit.Kobold", "Tier.2" }, AccentColor = new Color(0.30f, 0.62f, 0.90f, 1f) },
                new CraftMaterialDef { Id = "kobold_s3", DisplayName = "三星狗头人王", Category = "单位", Tags = new List<string> { "Unit.Kobold", "Tier.3" }, AccentColor = new Color(0.95f, 0.74f, 0.18f, 1f) },
                new CraftMaterialDef { Id = "talent_fireball", DisplayName = "天赋：火球连发", Category = "火系天赋", Tags = new List<string> { "Talent.Fire.Projectile" }, AccentColor = new Color(0.92f, 0.32f, 0.22f, 1f) },
                new CraftMaterialDef { Id = "talent_burn", DisplayName = "天赋：炽热灼烧", Category = "火系天赋", Tags = new List<string> { "Talent.Fire.Dot" }, AccentColor = new Color(0.92f, 0.32f, 0.22f, 1f) },
                new CraftMaterialDef { Id = "talent_nova", DisplayName = "天赋：爆炎新星", Category = "火系天赋", Tags = new List<string> { "Talent.Fire.Aoe" }, AccentColor = new Color(0.92f, 0.32f, 0.22f, 1f) },
                new CraftMaterialDef { Id = "talent_ultimate_fire_lord", DisplayName = "终极羁绊：炎魔觉醒", Category = "终极天赋", Tags = new List<string> { "Talent.Ultimate" }, AccentColor = new Color(0.82f, 0.24f, 0.86f, 1f) }
            });

            // 1. RPG Equipment Forging (Manual + Contains + Keep Hammer)
            var forgeSword = ScriptableObject.CreateInstance<CraftRecipe>();
            forgeSword.Id = "forge_flame_sword";
            forgeSword.name = forgeSword.Id;
            forgeSword.DisplayName = "打造：烈焰长剑";
            forgeSword.Group = "装备打造";
            forgeSword.Description = "需要铁矿×3、任意火系精华×1，且持有锻造锤（不消耗）。";
            forgeSword.TriggerMode = CraftTriggerMode.Manual;
            forgeSword.PoolMatchMode = CraftPoolMatchMode.Contains;
            forgeSword.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "iron_ore", Count = 3, Consume = true });
            forgeSword.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ByTag, TargetKey = "Element.Fire", Count = 1, Consume = true });
            forgeSword.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "tool_hammer", Count = 1, Consume = false });
            forgeSword.Outputs.Add(new CraftOutput { Id = "weapon_flame_sword", Count = 1, Tags = new List<string> { "Weapon.Sword", "Element.Fire" } });
            AddSubAsset(db, forgeSword);

            // 2. Auto Star-Up Chain (Auto + 3x 1-star -> 2-star -> 3-star)
            var star1To2 = ScriptableObject.CreateInstance<CraftRecipe>();
            star1To2.Id = "auto_kobold_s2";
            star1To2.name = star1To2.Id;
            star1To2.DisplayName = "自动升星：二星狗头人";
            star1To2.Group = "自动升星";
            star1To2.TriggerMode = CraftTriggerMode.Auto;
            star1To2.PoolMatchMode = CraftPoolMatchMode.Contains;
            star1To2.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "kobold_s1", Count = 3, Consume = true });
            star1To2.Outputs.Add(new CraftOutput { Id = "kobold_s2", Count = 1, Tags = new List<string> { "Unit.Kobold", "Tier.2" } });
            AddSubAsset(db, star1To2);

            var star2To3 = ScriptableObject.CreateInstance<CraftRecipe>();
            star2To3.Id = "auto_kobold_s3";
            star2To3.name = star2To3.Id;
            star2To3.DisplayName = "自动升星：三星狗头人王";
            star2To3.Group = "自动升星";
            star2To3.Priority = 10;
            star2To3.TriggerMode = CraftTriggerMode.Auto;
            star2To3.PoolMatchMode = CraftPoolMatchMode.Contains;
            star2To3.Ingredients.Add(new CraftIngredient { MatchMode = CraftIngredientMatchMode.ExactId, TargetKey = "kobold_s2", Count = 3, Consume = true });
            star2To3.Outputs.Add(new CraftOutput { Id = "kobold_s3", Count = 1, Tags = new List<string> { "Unit.Kobold", "Tier.3" } });
            AddSubAsset(db, star2To3);

            // 3. Roguelike Talent Synergy Settlement (Auto + DistinctById + Keep + One-Shot)
            var talentSynergy = ScriptableObject.CreateInstance<CraftRecipe>();
            talentSynergy.Id = "synergy_fire_lord";
            talentSynergy.name = talentSynergy.Id;
            talentSynergy.DisplayName = "天赋羁绊：炎魔觉醒 (3不同火天赋)";
            talentSynergy.Group = "肉鸽天赋结算";
            talentSynergy.Description = "集齐 3 个不同的火系天赋后自动结算一次，不消耗原天赋，解锁终极被动。";
            talentSynergy.TriggerMode = CraftTriggerMode.Auto;
            talentSynergy.PoolMatchMode = CraftPoolMatchMode.Contains;
            talentSynergy.MaxExecutions = 1;
            talentSynergy.Ingredients.Add(new CraftIngredient
            {
                MatchMode = CraftIngredientMatchMode.ByTag,
                TargetKey = "Talent.Fire",
                Count = 3,
                DistinctById = true,
                Consume = false
            });
            talentSynergy.Outputs.Add(new CraftOutput { Id = "talent_ultimate_fire_lord", Count = 1, Tags = new List<string> { "Talent.Ultimate" } });
            AddSubAsset(db, talentSynergy);

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            WWCraftEditorWindow.Open(db);
        }

        private static void AddSubAsset(CraftDatabase db, CraftRecipe recipe)
        {
            AssetDatabase.AddObjectToAsset(recipe, db);
            db.AddRecipeReference(recipe);
            EditorUtility.SetDirty(recipe);
        }
    }
}
