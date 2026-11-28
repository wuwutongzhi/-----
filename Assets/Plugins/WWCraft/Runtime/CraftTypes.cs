using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWCraft
{
    public enum CraftTriggerMode
    {
        [InspectorName("手动触发 (Manual)")]
        Manual = 0,

        [InspectorName("自动即时合成 (Auto)")]
        Auto = 1,

        [InspectorName("时机/阶段结算 (Batch)")]
        Batch = 2
    }

    public enum CraftPoolMatchMode
    {
        [InspectorName("包含模式 (允许存在多余素材)")]
        Contains = 0,

        [InspectorName("严格模式 (仅限配方所需素材)")]
        ExactPool = 1
    }

    public enum CraftIngredientMatchMode
    {
        [InspectorName("精确 ID (ExactId)")]
        ExactId = 0,

        [InspectorName("按标签 (ByTag)")]
        ByTag = 1,

        [InspectorName("自定义谓词 (CustomPredicate)")]
        CustomPredicate = 2
    }

    /// <summary>
    /// Hierarchical dot-separated tag utilities (e.g. "Talent.Fire.Burn" matches "Talent.Fire").
    /// </summary>
    public static class CraftTagUtility
    {
        public static string Normalize(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }

        public static bool MatchesTag(string candidateTag, string requiredTag)
        {
            if (string.IsNullOrWhiteSpace(requiredTag) || string.IsNullOrWhiteSpace(candidateTag))
                return false;

            string cand = candidateTag.Trim();
            string req = requiredTag.Trim();
            if (cand.Length < req.Length)
                return false;

            if (!cand.StartsWith(req, StringComparison.OrdinalIgnoreCase))
                return false;

            return cand.Length == req.Length || cand[req.Length] == '.';
        }

        public static bool EntryHasTag(IReadOnlyList<string> entryTags, string requiredTag)
        {
            if (entryTags == null || entryTags.Count == 0 || string.IsNullOrWhiteSpace(requiredTag))
                return false;

            for (int i = 0; i < entryTags.Count; i++)
            {
                if (MatchesTag(entryTags[i], requiredTag))
                    return true;
            }
            return false;
        }

        public static int GetHierarchyDepth(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return 0;

            int depth = 1;
            string trimmed = tag.Trim();
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (trimmed[i] == '.')
                    depth++;
            }
            return depth;
        }
    }

    /// <summary>
    /// Runtime input element fed into WWCraft. Completely decoupled from concrete item/file/talent classes.
    /// </summary>
    public readonly struct CraftEntry
    {
        public readonly string InstanceKey;
        public readonly string Id;
        public readonly IReadOnlyList<string> Tags;
        public readonly int Count;
        public readonly object Payload;

        public CraftEntry(
            string id,
            int count = 1,
            IReadOnlyList<string> tags = null,
            string instanceKey = null,
            object payload = null)
        {
            Id = id?.Trim() ?? string.Empty;
            Count = Math.Max(0, count);
            Tags = tags ?? Array.Empty<string>();
            InstanceKey = instanceKey ?? string.Empty;
            Payload = payload;
        }

        public bool HasTag(string requiredTag) => CraftTagUtility.EntryHasTag(Tags, requiredTag);

        public CraftEntry WithCount(int nextCount)
        {
            return new CraftEntry(Id, nextCount, Tags, InstanceKey, Payload);
        }
    }

    [Serializable]
    public sealed class CraftIngredient
    {
        [Tooltip("匹配方式：精确 ID、层级 Tag 或自定义谓词。")]
        public CraftIngredientMatchMode MatchMode = CraftIngredientMatchMode.ExactId;

        [Tooltip("目标素材 ID、Tag（支持层级如 Talent.Fire）或自定义谓词 Key。")]
        public string TargetKey = string.Empty;

        [Min(1)]
        [Tooltip("所需数量。")]
        public int Count = 1;

        [Tooltip("按标签/谓词匹配时，勾选后要求每份来自不同素材 ID（如集齐 3 个不同火系天赋）。")]
        public bool DistinctById;

        [Tooltip("勾选后合成成功会消耗该素材；取消勾选则仅检查拥有（如天赋羁绊、模具、保留源文件）。")]
        public bool Consume = true;

        [Tooltip("可选扩展参数（供自定义谓词使用）。")]
        public string CustomParameter = string.Empty;

        public CraftIngredient Clone()
        {
            return new CraftIngredient
            {
                MatchMode = MatchMode,
                TargetKey = TargetKey,
                Count = Count,
                DistinctById = DistinctById,
                Consume = Consume,
                CustomParameter = CustomParameter
            };
        }
    }

    [Serializable]
    public sealed class CraftOutput
    {
        [Tooltip("产出物 ID（供业务层发装备/生成文件/触发天赋，或在自动连锁中作为下一轮输入）。")]
        public string Id = string.Empty;

        [Min(1)]
        public int Count = 1;

        [Tooltip("可选产出标签（自动连锁合成时自动带入下一轮输入池）。")]
        public List<string> Tags = new();

        [Range(0f, 1f)]
        [Tooltip("独立概率（RollGroup 为空时生效；1 表示必出）。")]
        public float Chance = 1f;

        [Tooltip("留空表示独立判定；填写相同组名表示组内按 Weight 权重互斥抽取 1 项。")]
        public string RollGroup = string.Empty;

        [Min(0f)]
        [Tooltip("同 RollGroup 内的抽取权重。")]
        public float Weight = 1f;

        public CraftOutput Clone()
        {
            return new CraftOutput
            {
                Id = Id,
                Count = Count,
                Tags = Tags != null ? new List<string>(Tags) : new List<string>(),
                Chance = Chance,
                RollGroup = RollGroup,
                Weight = Weight
            };
        }
    }

    [Serializable]
    public sealed class CraftConditionEntry
    {
        [Tooltip("外部条件 Key（如 workbench_forge、player_level_gte、has_flag）。")]
        public string Key = string.Empty;

        [Tooltip("条件参数（可选）。")]
        public string Parameter = string.Empty;

        [Tooltip("勾选后对条件结果取反。")]
        public bool Negate;

        public CraftConditionEntry Clone()
        {
            return new CraftConditionEntry
            {
                Key = Key,
                Parameter = Parameter,
                Negate = Negate
            };
        }
    }

    /// <summary>
    /// Base class for project-specific recipe metadata stored polymorphically via [SerializeReference].
    /// </summary>
    [Serializable]
    public abstract class CraftRecipePayload
    {
    }
}
