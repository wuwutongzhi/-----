using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWCraft
{
    /// <summary>
    /// Single-file database storing built-in Materials + CraftRecipe SubAssets (+ optional shared MaterialLibraries).
    /// Matches WWDialogue / WWChat single-asset self-contained architecture.
    /// </summary>
    [CreateAssetMenu(fileName = "CraftDatabase", menuName = "WWCraft/Craft Database")]
    public sealed class CraftDatabase : ScriptableObject
    {
        [SerializeField] private string _databaseName = "默认合成库";
        [SerializeField, Tooltip("启用后，编辑器仅使用外部 ICraftKeyProvider（如 WWItem）提供的物品，隐藏内置素材新增入口以防重复建道具。")]
        private bool _useExternalItemProviderOnly;
        [SerializeField] private List<CraftMaterialDef> _materials = new();
        [SerializeField] private List<CraftMaterialLibrary> _externalLibraries = new();
        [SerializeField] private List<CraftRecipe> _recipes = new();

        public string DatabaseName
        {
            get => _databaseName;
            set => _databaseName = value ?? string.Empty;
        }

        public bool UseExternalItemProviderOnly
        {
            get => _useExternalItemProviderOnly;
            set => _useExternalItemProviderOnly = value;
        }

        public IReadOnlyList<CraftMaterialDef> Materials => _materials;
        public IReadOnlyList<CraftMaterialLibrary> ExternalLibraries => _externalLibraries;
        public IReadOnlyList<CraftRecipe> Recipes => _recipes;

        public List<CraftMaterialDef> MutableMaterials => _materials;
        public List<CraftMaterialLibrary> MutableExternalLibraries => _externalLibraries;
        internal List<CraftRecipe> MutableRecipes => _recipes;

        // ==================== Materials API ====================

        public CraftMaterialDef GetMaterialById(string materialId)
        {
            if (string.IsNullOrWhiteSpace(materialId))
                return null;

            string target = materialId.Trim();
            if (_materials != null)
            {
                for (int i = 0; i < _materials.Count; i++)
                {
                    var m = _materials[i];
                    if (m != null && string.Equals(m.Id, target, StringComparison.OrdinalIgnoreCase))
                        return m;
                }
            }

            if (_externalLibraries != null)
            {
                for (int l = 0; l < _externalLibraries.Count; l++)
                {
                    var lib = _externalLibraries[l];
                    if (lib == null) continue;
                    var found = lib.GetMaterialById(target);
                    if (found != null)
                        return found;
                }
            }

            return null;
        }

        /// <summary>
        /// Returns all materials from built-in list + attached external shared libraries (deduplicated by ID; built-in takes priority).
        /// </summary>
        public List<CraftMaterialDef> CollectAllMaterials()
        {
            var result = new List<CraftMaterialDef>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_materials != null)
            {
                for (int i = 0; i < _materials.Count; i++)
                {
                    var m = _materials[i];
                    if (m == null || string.IsNullOrWhiteSpace(m.Id))
                        continue;
                    if (seen.Add(m.Id.Trim()))
                        result.Add(m);
                }
            }

            if (_externalLibraries != null)
            {
                for (int l = 0; l < _externalLibraries.Count; l++)
                {
                    var lib = _externalLibraries[l];
                    if (lib == null || lib.Materials == null) continue;
                    for (int i = 0; i < lib.Materials.Count; i++)
                    {
                        var m = lib.Materials[i];
                        if (m == null || string.IsNullOrWhiteSpace(m.Id))
                            continue;
                        if (seen.Add(m.Id.Trim()))
                            result.Add(m);
                    }
                }
            }

            return result;
        }

        public List<string> CollectAllTags()
        {
            var tagSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allMats = CollectAllMaterials();
            for (int i = 0; i < allMats.Count; i++)
            {
                var tags = allMats[i].Tags;
                if (tags == null) continue;
                for (int t = 0; t < tags.Count; t++)
                    AddTagWithParents(tags[t], tagSet);
            }

            if (_recipes != null)
            {
                for (int i = 0; i < _recipes.Count; i++)
                {
                    var r = _recipes[i];
                    if (r?.Outputs == null) continue;
                    for (int o = 0; o < r.Outputs.Count; o++)
                    {
                        var outTags = r.Outputs[o]?.Tags;
                        if (outTags == null) continue;
                        for (int t = 0; t < outTags.Count; t++)
                            AddTagWithParents(outTags[t], tagSet);
                    }
                }
            }

            var list = new List<string>(tagSet);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public List<string> CollectDistinctMaterialCategories()
        {
            var categories = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_materials == null)
                return categories;

            for (int i = 0; i < _materials.Count; i++)
            {
                var m = _materials[i];
                if (m == null) continue;
                string c = string.IsNullOrWhiteSpace(m.Category) ? "未分类" : m.Category.Trim();
                if (seen.Add(c))
                    categories.Add(c);
            }
            return categories;
        }

        public string GenerateUniqueMaterialId(string basePrefix = "mat")
        {
            string prefix = string.IsNullOrWhiteSpace(basePrefix) ? "mat" : basePrefix.Trim();
            for (int i = 1; i < 10000; i++)
            {
                string candidate = $"{prefix}_{i}";
                if (GetMaterialById(candidate) == null)
                    return candidate;
            }
            return $"{prefix}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
        }

        public bool MoveMaterial(int fromIndex, int toIndex)
        {
            if (_materials == null || fromIndex < 0 || toIndex < 0 ||
                fromIndex >= _materials.Count || toIndex >= _materials.Count || fromIndex == toIndex)
                return false;

            var item = _materials[fromIndex];
            _materials.RemoveAt(fromIndex);
            _materials.Insert(toIndex, item);
            return true;
        }

        // ==================== Recipes API ====================

        public CraftRecipe GetRecipeById(string recipeId)
        {
            if (string.IsNullOrWhiteSpace(recipeId) || _recipes == null)
                return null;

            string trimmed = recipeId.Trim();
            for (int i = 0; i < _recipes.Count; i++)
            {
                var r = _recipes[i];
                if (r != null && string.Equals(r.Id, trimmed, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
            return null;
        }

        public List<CraftRecipe> GetRecipesOrderedByPriority()
        {
            var result = new List<CraftRecipe>();
            if (_recipes == null || _recipes.Count == 0)
                return result;

            var indexed = new List<(CraftRecipe recipe, int index)>(_recipes.Count);
            for (int i = 0; i < _recipes.Count; i++)
            {
                if (_recipes[i] != null)
                    indexed.Add((_recipes[i], i));
            }

            indexed.Sort((a, b) =>
            {
                int cmp = b.recipe.Priority.CompareTo(a.recipe.Priority);
                return cmp != 0 ? cmp : a.index.CompareTo(b.index);
            });

            for (int i = 0; i < indexed.Count; i++)
                result.Add(indexed[i].recipe);

            return result;
        }

        public List<string> CollectDistinctGroups()
        {
            var groups = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_recipes == null)
                return groups;

            for (int i = 0; i < _recipes.Count; i++)
            {
                var r = _recipes[i];
                if (r == null) continue;
                string g = string.IsNullOrWhiteSpace(r.Group) ? "默认" : r.Group.Trim();
                if (seen.Add(g))
                    groups.Add(g);
            }
            return groups;
        }

        public string GenerateUniqueRecipeId(string basePrefix = "recipe")
        {
            string prefix = string.IsNullOrWhiteSpace(basePrefix) ? "recipe" : basePrefix.Trim();
            for (int i = 1; i < 10000; i++)
            {
                string candidate = $"{prefix}_{i}";
                if (GetRecipeById(candidate) == null)
                    return candidate;
            }
            return $"{prefix}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
        }

        public void AddRecipeReference(CraftRecipe recipe)
        {
            if (recipe == null)
                return;
            _recipes ??= new List<CraftRecipe>();
            if (!_recipes.Contains(recipe))
                _recipes.Add(recipe);
        }

        public bool RemoveRecipeReference(CraftRecipe recipe)
        {
            return _recipes != null && _recipes.Remove(recipe);
        }

        public bool MoveRecipe(int fromIndex, int toIndex)
        {
            if (_recipes == null || fromIndex < 0 || toIndex < 0 ||
                fromIndex >= _recipes.Count || toIndex >= _recipes.Count || fromIndex == toIndex)
                return false;

            var item = _recipes[fromIndex];
            _recipes.RemoveAt(fromIndex);
            _recipes.Insert(toIndex, item);
            return true;
        }

        private static void AddTagWithParents(string rawTag, HashSet<string> tagSet)
        {
            if (string.IsNullOrWhiteSpace(rawTag))
                return;

            string trimmed = rawTag.Trim();
            tagSet.Add(trimmed);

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
