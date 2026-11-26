using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWSave
{
    [CreateAssetMenu(menuName = "WWSave/Prefab Catalog")]
    public sealed class SavePrefabCatalog : ScriptableObject
    {
        [Serializable]
        private sealed class Entry
        {
            [SerializeField] internal string id;
            [SerializeField] internal PersistentEntity prefab;
        }

        [SerializeField] private List<Entry> _entries = new();

        internal PersistentEntity Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A prefab requires a stable ID.", nameof(id));
            PersistentEntity match = null;
            bool found = false;
            foreach (var entry in _entries)
            {
                if (entry == null || !string.Equals(id, entry.id, StringComparison.Ordinal))
                    continue;
                if (found)
                    throw new SaveFailure(SaveError.InvalidData, $"Prefab ID '{id}' is duplicated.");
                found = true;
                match = entry.prefab;
            }
            if (match && (match.gameObject.scene.IsValid() ||
                match.GetComponentsInChildren<PersistentEntity>(true).Length != 1))
                throw new SaveFailure(SaveError.InvalidData, $"Prefab '{id}' must have one persistent entity at its root.");
            return match;
        }
    }
}
