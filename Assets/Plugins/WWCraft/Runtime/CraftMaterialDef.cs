using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWCraft
{
    /// <summary>
    /// Base class for project-specific material metadata stored polymorphically via [SerializeReference].
    /// </summary>
    [Serializable]
    public abstract class CraftMaterialPayload
    {
    }

    /// <summary>
    /// Project-agnostic material / item / talent definition stored directly inside CraftDatabase
    /// or inside a shared CraftMaterialLibrary.
    /// </summary>
    [Serializable]
    public sealed class CraftMaterialDef
    {
        [Tooltip("稳定且唯一的素材 ID（供配方 ExactId 精确引用与存档使用）。")]
        public string Id = "mat_new";

        [Tooltip("素材显示名称。")]
        public string DisplayName = "新素材";

        [Tooltip("分类或后缀标签（如 .fbx / .act / ★.txt / 矿石 / 火系天赋）。")]
        public string Category = string.Empty;

        [Tooltip("层级标签列表（支持点号层级如 File.Fbx / Talent.Fire.Burn）。")]
        public List<string> Tags = new();

        [Tooltip("可选预览图标（编辑器下拉框与运行时 UI 可直接复用）。")]
        public Sprite Icon;

        [Tooltip("可选强调色 / 徽章色。")]
        public Color AccentColor = new(0.28f, 0.56f, 0.86f, 1f);

        [TextArea(2, 4)]
        public string Description = string.Empty;

        [SerializeReference]
        public CraftMaterialPayload Payload;

        public T GetPayload<T>() where T : CraftMaterialPayload
        {
            return Payload as T;
        }

        public string FormatDropdownLabel()
        {
            string prefix = !string.IsNullOrWhiteSpace(Category) ? $"[{Category.Trim()}] " : string.Empty;
            string title = string.IsNullOrWhiteSpace(DisplayName) ? Id : $"{DisplayName} ({Id})";
            return prefix + title;
        }

        public CraftMaterialDef Clone(string newId)
        {
            return new CraftMaterialDef
            {
                Id = newId,
                DisplayName = DisplayName + " (副本)",
                Category = Category,
                Tags = Tags != null ? new List<string>(Tags) : new List<string>(),
                Icon = Icon,
                AccentColor = AccentColor,
                Description = Description,
                Payload = null
            };
        }
    }
}
