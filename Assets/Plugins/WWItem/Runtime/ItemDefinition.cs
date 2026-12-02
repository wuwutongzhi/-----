using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWItem
{
    [Serializable]
    public abstract class ItemPayload
    {
        public virtual void CollectValidationIssues(ICollection<string> issues) { }
    }

    [Serializable]
    public sealed class ItemDefinition
    {
        public string Id;
        public string DisplayName;
        public string Category;
        public Sprite Icon;
        [TextArea(3, 8)] public string Description;
        public List<string> Tags = new();
        [SerializeReference] public ItemPayload Payload;

        public T GetPayload<T>() where T : ItemPayload => Payload as T;

        public bool HasTag(string tag, bool matchHierarchy = true)
        {
            if (Tags == null || Tags.Count == 0 || string.IsNullOrWhiteSpace(tag))
                return false;

            string target = tag.Trim();
            for (int i = 0; i < Tags.Count; i++)
            {
                string raw = Tags[i];
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                string candidate = raw.Trim();
                if (string.Equals(candidate, target, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (matchHierarchy &&
                    candidate.Length > target.Length &&
                    candidate[target.Length] == '/' &&
                    candidate.StartsWith(target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsValidId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return false;

            foreach (char character in id)
            {
                if (character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z')
                    or (>= '0' and <= '9') or '_' or '-' or '.')
                    continue;
                return false;
            }

            return true;
        }
    }
}
