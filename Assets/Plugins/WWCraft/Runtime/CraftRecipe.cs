using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWCraft
{
    /// <summary>
    /// Single synthesis / crafting / synergy recipe stored as a SubAsset inside CraftDatabase.
    /// </summary>
    public sealed class CraftRecipe : ScriptableObject
    {
        [Header("Identity")]
        public string Id = "recipe_new";
        public string DisplayName = "新配方";
        public string Group = "默认";
        [TextArea(2, 4)]
        public string Description = string.Empty;
        public bool Enabled = true;

        [Header("Execution Rules")]
        [Tooltip("优先级越高越先匹配（同优先级按数据库列表顺序）。")]
        public int Priority = 0;

        public CraftTriggerMode TriggerMode = CraftTriggerMode.Manual;
        public CraftPoolMatchMode PoolMatchMode = CraftPoolMatchMode.Contains;

        [Min(0)]
        [Tooltip("最大可执行次数；0 表示无限制，1 表示一次性结算（如隐藏天赋/首通）。")]
        public int MaxExecutions = 0;

        [Header("Ingredients & Conditions")]
        public List<CraftIngredient> Ingredients = new();
        public List<CraftConditionEntry> Conditions = new();

        [Header("Outputs")]
        public List<CraftOutput> Outputs = new();

        [Header("Custom Business Payload")]
        [SerializeReference]
        public CraftRecipePayload Payload;

        public bool HasAnyConsumedIngredient()
        {
            if (Ingredients == null)
                return false;

            for (int i = 0; i < Ingredients.Count; i++)
            {
                if (Ingredients[i] != null && Ingredients[i].Consume)
                    return true;
            }
            return false;
        }

        public T GetPayload<T>() where T : CraftRecipePayload
        {
            return Payload as T;
        }
    }
}
