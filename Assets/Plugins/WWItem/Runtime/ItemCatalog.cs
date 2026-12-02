using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWItem
{
    [CreateAssetMenu(fileName = "ItemCatalog", menuName = "WWItem/物品库")]
    public sealed class ItemCatalog : ScriptableObject
    {
        [SerializeField] private List<ItemDefinition> _items = new();

        private Dictionary<string, ItemDefinition> _lookup;

        public IReadOnlyList<ItemDefinition> Items => _items;

        public void InvalidateCache() => _lookup = null;

        public bool HasItem(string id) => TryGetItem(id, out _);

        public bool TryGetItem(string id, out ItemDefinition item)
        {
            item = null;
            if (string.IsNullOrWhiteSpace(id))
                return false;

            EnsureLookup();
            return _lookup.TryGetValue(id.Trim(), out item);
        }

        public void GetItemsByCategory(string category, List<ItemDefinition> results)
        {
            if (results == null || _items == null)
                return;

            string target = category?.Trim() ?? string.Empty;
            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry == null)
                    continue;

                string entryCategory = entry.Category?.Trim() ?? string.Empty;
                if (string.Equals(entryCategory, target, StringComparison.OrdinalIgnoreCase))
                    results.Add(entry);
            }
        }

        public List<ItemDefinition> GetItemsByCategory(string category)
        {
            var results = new List<ItemDefinition>();
            GetItemsByCategory(category, results);
            return results;
        }

        public void GetItemsByTag(string tag, List<ItemDefinition> results, bool matchHierarchy = true)
        {
            if (results == null || _items == null || string.IsNullOrWhiteSpace(tag))
                return;

            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry != null && entry.HasTag(tag, matchHierarchy))
                    results.Add(entry);
            }
        }

        public List<ItemDefinition> GetItemsByTag(string tag, bool matchHierarchy = true)
        {
            var results = new List<ItemDefinition>();
            GetItemsByTag(tag, results, matchHierarchy);
            return results;
        }

        public List<string> CollectDistinctCategories()
        {
            var categories = new List<string>();
            if (_items == null)
                return categories;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Category))
                    continue;

                string trimmed = entry.Category.Trim();
                if (seen.Add(trimmed))
                    categories.Add(trimmed);
            }

            categories.Sort(StringComparer.OrdinalIgnoreCase);
            return categories;
        }

        public List<string> CollectAllTags(bool includeParents = true)
        {
            var tagSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_items != null)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    var tags = _items[i]?.Tags;
                    if (tags == null)
                        continue;

                    for (int t = 0; t < tags.Count; t++)
                        AddTag(tags[t], tagSet, includeParents);
                }
            }

            var list = new List<string>(tagSet);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        private void OnEnable() => InvalidateCache();
        private void OnValidate() => InvalidateCache();

        private void EnsureLookup()
        {
            if (_lookup != null)
                return;

            _lookup = new Dictionary<string, ItemDefinition>(StringComparer.OrdinalIgnoreCase);
            if (_items == null)
                return;

            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
                    continue;

                string key = entry.Id.Trim();
                if (!_lookup.ContainsKey(key))
                    _lookup.Add(key, entry);
            }
        }

        private static void AddTag(string rawTag, HashSet<string> tagSet, bool includeParents)
        {
            if (string.IsNullOrWhiteSpace(rawTag))
                return;

            string trimmed = rawTag.Trim();
            tagSet.Add(trimmed);
            if (!includeParents)
                return;

            int slash = trimmed.IndexOf('/');
            while (slash > 0)
            {
                tagSet.Add(trimmed.Substring(0, slash));
                slash = trimmed.IndexOf('/', slash + 1);
            }
        }
    }
}
