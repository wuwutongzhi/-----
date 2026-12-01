using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWItem
{
    [CreateAssetMenu(fileName = "ItemCatalog", menuName = "WWItem/物品库")]
    public sealed class ItemCatalog : ScriptableObject
    {
        [SerializeField] private List<ItemDefinition> _items = new();

        public IReadOnlyList<ItemDefinition> Items => _items;

        public bool TryGetItem(string id, out ItemDefinition item)
        {
            item = null;
            if (string.IsNullOrWhiteSpace(id))
                return false;

            string key = id.Trim();
            foreach (var entry in _items)
            {
                if (entry == null || !string.Equals(entry.Id, key, StringComparison.OrdinalIgnoreCase))
                    continue;

                item = entry;
                return true;
            }

            return false;
        }
    }
}
