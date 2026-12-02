using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WWCraft.Editor
{
    /// <summary>
    /// Descriptor of a project material / item / talent injected into WWCraft Studio dropdowns.
    /// </summary>
    public sealed class CraftMaterialDescriptor
    {
        public string Id;
        public string DisplayName;
        public string Category;
        public string Extension;
        public List<string> Tags = new();
        public Sprite PreviewSprite;
        public Color AccentColor = new(0.28f, 0.56f, 0.86f, 1f);
        public string SourceProvider;

        public string FormatDropdownLabel()
        {
            string prefix = !string.IsNullOrWhiteSpace(Extension)
                ? $"[{Extension}] "
                : (!string.IsNullOrWhiteSpace(Category) ? $"[{Category}] " : string.Empty);
            string title = string.IsNullOrWhiteSpace(DisplayName) ? Id : $"{DisplayName} ({Id})";
            return prefix + title;
        }
    }

    public sealed class CraftConditionKeyDescriptor
    {
        public string Key;
        public string DisplayName;
        public string ParameterHint;

        public string FormatDropdownLabel()
        {
            if (string.IsNullOrWhiteSpace(DisplayName) || string.Equals(DisplayName, Key, StringComparison.OrdinalIgnoreCase))
                return Key;
            return $"{DisplayName} ({Key})";
        }
    }

    /// <summary>
    /// Implement in any project Editor assembly to inject game-specific materials, tags, and condition keys
    /// into WWCraft Studio dropdown pickers and static validation (mirrors WWDialogue's IDialogueKeySyncProvider).
    /// </summary>
    public interface ICraftKeyProvider
    {
        int Order { get; }
        string ProviderName { get; }
        void CollectMaterials(List<CraftMaterialDescriptor> materials);
        void CollectTags(List<string> tags);
        void CollectConditionKeys(List<CraftConditionKeyDescriptor> conditionKeys) { }
        bool TryOpenProviderSource() => false;
    }

    /// <summary>
    /// Auto-discovers all ICraftKeyProvider implementations via TypeCache.
    /// </summary>
    public static class CraftKeyRegistry
    {
        private static readonly List<CraftMaterialDescriptor> CachedMaterials = new();
        private static readonly List<string> CachedTags = new();
        private static readonly List<CraftConditionKeyDescriptor> CachedConditionKeys = new();
        private static readonly Dictionary<string, CraftMaterialDescriptor> MaterialById = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, CraftConditionKeyDescriptor> ConditionKeyById = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<ICraftKeyProvider> CachedProviders = new();
        private static bool _initialized;

        public static IReadOnlyList<ICraftKeyProvider> Providers
        {
            get
            {
                if (!_initialized) Refresh();
                return CachedProviders;
            }
        }

        public static bool OpenFirstProviderSource()
        {
            if (!_initialized) Refresh();
            for (int i = 0; i < CachedProviders.Count; i++)
            {
                if (CachedProviders[i].TryOpenProviderSource())
                    return true;
            }
            return false;
        }

        public static IReadOnlyList<CraftMaterialDescriptor> Materials
        {
            get
            {
                if (!_initialized) Refresh();
                return CachedMaterials;
            }
        }

        public static IReadOnlyList<string> Tags
        {
            get
            {
                if (!_initialized) Refresh();
                return CachedTags;
            }
        }

        public static IReadOnlyList<CraftConditionKeyDescriptor> ConditionKeys
        {
            get
            {
                if (!_initialized) Refresh();
                return CachedConditionKeys;
            }
        }

        public static bool TryGetConditionKey(string key, out CraftConditionKeyDescriptor descriptor)
        {
            if (!_initialized) Refresh();
            if (string.IsNullOrWhiteSpace(key))
            {
                descriptor = null;
                return false;
            }
            return ConditionKeyById.TryGetValue(key.Trim(), out descriptor);
        }

        public static HashSet<string> GetKnownConditionKeySet()
        {
            if (!_initialized) Refresh();
            return new HashSet<string>(ConditionKeyById.Keys, StringComparer.OrdinalIgnoreCase);
        }

        public static bool TryGetMaterial(string id, out CraftMaterialDescriptor descriptor)
        {
            if (!_initialized) Refresh();
            if (string.IsNullOrWhiteSpace(id))
            {
                descriptor = null;
                return false;
            }
            return MaterialById.TryGetValue(id.Trim(), out descriptor);
        }

        public static HashSet<string> GetKnownMaterialIdSet()
        {
            if (!_initialized) Refresh();
            return new HashSet<string>(MaterialById.Keys, StringComparer.OrdinalIgnoreCase);
        }

        public static HashSet<string> GetKnownTagSet()
        {
            if (!_initialized) Refresh();
            return new HashSet<string>(CachedTags, StringComparer.OrdinalIgnoreCase);
        }

        public static void Refresh()
        {
            _initialized = true;
            CachedMaterials.Clear();
            CachedTags.Clear();
            CachedConditionKeys.Clear();
            MaterialById.Clear();
            ConditionKeyById.Clear();
            CachedProviders.Clear();

            var providers = new List<ICraftKeyProvider>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<ICraftKeyProvider>())
            {
                if (type.IsAbstract || type.IsInterface)
                    continue;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                try
                {
                    if (Activator.CreateInstance(type) is ICraftKeyProvider provider)
                        providers.Add(provider);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WWCraft] Failed to instantiate ICraftKeyProvider '{type.Name}': {ex.Message}");
                }
            }

            providers.Sort((a, b) => a.Order.CompareTo(b.Order));
            CachedProviders.AddRange(providers);

            var tagSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rawMaterials = new List<CraftMaterialDescriptor>();
            var rawTags = new List<string>();
            var rawConditions = new List<CraftConditionKeyDescriptor>();

            for (int i = 0; i < providers.Count; i++)
            {
                var p = providers[i];
                rawMaterials.Clear();
                rawTags.Clear();
                rawConditions.Clear();

                try
                {
                    p.CollectMaterials(rawMaterials);
                    p.CollectTags(rawTags);
                    p.CollectConditionKeys(rawConditions);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WWCraft] Provider '{p.ProviderName}' threw during Collect: {ex.Message}");
                    continue;
                }

                for (int c = 0; c < rawConditions.Count; c++)
                {
                    var cond = rawConditions[c];
                    if (cond == null || string.IsNullOrWhiteSpace(cond.Key))
                        continue;

                    cond.Key = cond.Key.Trim();
                    if (!ConditionKeyById.ContainsKey(cond.Key))
                    {
                        ConditionKeyById[cond.Key] = cond;
                        CachedConditionKeys.Add(cond);
                    }
                }

                for (int m = 0; m < rawMaterials.Count; m++)
                {
                    var desc = rawMaterials[m];
                    if (desc == null || string.IsNullOrWhiteSpace(desc.Id))
                        continue;

                    desc.Id = desc.Id.Trim();
                    if (string.IsNullOrWhiteSpace(desc.SourceProvider))
                        desc.SourceProvider = p.ProviderName;

                    if (!MaterialById.ContainsKey(desc.Id))
                    {
                        MaterialById[desc.Id] = desc;
                        CachedMaterials.Add(desc);
                    }

                    if (desc.Tags != null)
                    {
                        for (int t = 0; t < desc.Tags.Count; t++)
                            AddTagWithParents(desc.Tags[t], tagSet);
                    }
                }

                for (int t = 0; t < rawTags.Count; t++)
                    AddTagWithParents(rawTags[t], tagSet);
            }

            CachedTags.AddRange(tagSet);
            CachedTags.Sort(StringComparer.OrdinalIgnoreCase);
        }

        private static void AddTagWithParents(string rawTag, HashSet<string> tagSet)
        {
            if (string.IsNullOrWhiteSpace(rawTag))
                return;

            string trimmed = rawTag.Trim();
            tagSet.Add(trimmed);

            // Also register parent prefixes so hierarchical matching is selectable (e.g. "File.Txt" -> "File")
            int dot = trimmed.LastIndexOf('.');
            while (dot > 0)
            {
                string parent = trimmed.Substring(0, dot);
                tagSet.Add(parent);
                dot = parent.LastIndexOf('.');
            }
        }
    }
}
