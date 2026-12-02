using System;
using System.Collections.Generic;
using UnityEditor;
using Object = UnityEngine.Object;

namespace WWEvent.Editor
{
    public enum EventReferenceDirection
    {
        Emit = 0,
        Listen = 1,
        Condition = 2
    }

    public sealed class EventReferenceUsage
    {
        public string Key { get; }
        public EventReferenceDirection Direction { get; }
        public string SystemName { get; }
        public string AssetName { get; }
        public string Detail { get; }
        public Object AssetObject { get; }

        public EventReferenceUsage(
            string key,
            EventReferenceDirection direction,
            string systemName,
            string assetName,
            string detail,
            Object assetObject = null)
        {
            Key = key?.Trim() ?? string.Empty;
            Direction = direction;
            SystemName = systemName?.Trim() ?? string.Empty;
            AssetName = assetName?.Trim() ?? string.Empty;
            Detail = detail?.Trim() ?? string.Empty;
            AssetObject = assetObject;
        }
    }

    /// <summary>
    /// Implement in any project Editor assembly to expose cross-plugin event emitters,
    /// listeners, and blackboard condition readers to WWEvent Studio without plugin coupling.
    /// </summary>
    public interface IEventReferenceProvider
    {
        int Order => 0;
        string ProviderName { get; }
        void CollectReferences(List<EventReferenceUsage> results);
    }

    public static class EventReferenceRegistry
    {
        private static readonly List<EventReferenceUsage> _usages = new List<EventReferenceUsage>();
        private static bool _initialized;

        public static IReadOnlyList<EventReferenceUsage> AllUsages
        {
            get
            {
                if (!_initialized)
                    Refresh();
                return _usages;
            }
        }

        public static void Refresh()
        {
            _initialized = true;
            _usages.Clear();

            var providers = new List<IEventReferenceProvider>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IEventReferenceProvider>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                try
                {
                    if (Activator.CreateInstance(type) is IEventReferenceProvider provider)
                        providers.Add(provider);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning($"[WWEvent] Failed to instantiate IEventReferenceProvider '{type.Name}': {ex.Message}");
                }
            }

            providers.Sort((a, b) => a.Order.CompareTo(b.Order));
            var buf = new List<EventReferenceUsage>();

            for (int i = 0; i < providers.Count; i++)
            {
                buf.Clear();
                try
                {
                    providers[i].CollectReferences(buf);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning($"[WWEvent] Provider '{providers[i].ProviderName}' threw during CollectReferences: {ex.Message}");
                    continue;
                }

                for (int j = 0; j < buf.Count; j++)
                {
                    if (buf[j] != null && !string.IsNullOrWhiteSpace(buf[j].Key))
                        _usages.Add(buf[j]);
                }
            }
        }

        public static List<EventReferenceUsage> GetUsagesForKey(string key)
        {
            var list = new List<EventReferenceUsage>();
            if (string.IsNullOrWhiteSpace(key))
                return list;

            string trimmed = key.Trim();
            var all = AllUsages;
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Key, trimmed, StringComparison.OrdinalIgnoreCase))
                    list.Add(all[i]);
            }
            return list;
        }
    }

    internal sealed class EventCatalogReactionReferenceProvider : IEventReferenceProvider
    {
        public int Order => -100;
        public string ProviderName => "WWEvent Reaction Rules";

        public void CollectReferences(List<EventReferenceUsage> results)
        {
            var guids = AssetDatabase.FindAssets("t:EventCatalog");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var catalog = AssetDatabase.LoadAssetAtPath<EventCatalog>(path);
                if (catalog == null || catalog.ReactionRules == null)
                    continue;

                for (int r = 0; r < catalog.ReactionRules.Count; r++)
                {
                    var rule = catalog.ReactionRules[r];
                    if (rule == null || !rule.Enabled)
                        continue;

                    string ruleLabel = string.IsNullOrWhiteSpace(rule.Id) ? $"Rule#{r + 1}" : rule.Id;
                    if (!string.IsNullOrWhiteSpace(rule.WhenSignalKey))
                    {
                        results.Add(new EventReferenceUsage(
                            rule.WhenSignalKey,
                            EventReferenceDirection.Listen,
                            "WWEvent",
                            catalog.name,
                            $"联动规则 {ruleLabel} 触发源 -> {rule.EmitSignalKey}",
                            catalog));
                    }

                    if (!string.IsNullOrWhiteSpace(rule.EmitSignalKey))
                    {
                        results.Add(new EventReferenceUsage(
                            rule.EmitSignalKey,
                            EventReferenceDirection.Emit,
                            "WWEvent",
                            catalog.name,
                            $"联动规则 {ruleLabel} 转发目标 (由 {rule.WhenSignalKey} 触发)",
                            catalog));
                    }
                }
            }
        }
    }
}
