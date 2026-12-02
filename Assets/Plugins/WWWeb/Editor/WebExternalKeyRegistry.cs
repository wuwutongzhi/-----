using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WWWeb.Editor
{
    public sealed class WebKeyPreset
    {
        public string Key { get; }
        public string DisplayName { get; }

        public WebKeyPreset(string key, string displayName = null)
        {
            Key = key?.Trim() ?? string.Empty;
            DisplayName = displayName?.Trim() ?? string.Empty;
        }
    }

    /// <summary>
    /// Implement in any project Editor assembly to inject Condition and Signal keys
    /// into WWWeb static validation (zero cross-plugin references).
    /// </summary>
    public interface IWebExternalKeyProvider
    {
        int Order => 0;
        string ProviderName { get; }
        void CollectConditionKeys(List<WebKeyPreset> keys) { }
        void CollectSignalKeys(List<WebKeyPreset> keys) { }
    }

    public static class WebExternalKeyRegistry
    {
        private static readonly List<WebKeyPreset> CachedConditionKeys = new();
        private static readonly List<WebKeyPreset> CachedSignalKeys = new();
        private static bool _initialized;

        public static IReadOnlyList<WebKeyPreset> ConditionKeys { get { Ensure(); return CachedConditionKeys; } }
        public static IReadOnlyList<WebKeyPreset> SignalKeys { get { Ensure(); return CachedSignalKeys; } }

        public static HashSet<string> GetKnownConditionKeySet() => BuildSet(ConditionKeys);
        public static HashSet<string> GetKnownSignalKeySet() => BuildSet(SignalKeys);

        private static void Ensure()
        {
            if (!_initialized)
                Refresh();
        }

        public static void Refresh()
        {
            _initialized = true;
            CachedConditionKeys.Clear();
            CachedSignalKeys.Clear();

            var providers = new List<IWebExternalKeyProvider>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IWebExternalKeyProvider>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                try
                {
                    if (Activator.CreateInstance(type) is IWebExternalKeyProvider p)
                        providers.Add(p);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WWWeb] Failed to instantiate IWebExternalKeyProvider '{type.Name}': {ex.Message}");
                }
            }

            providers.Sort((a, b) => a.Order.CompareTo(b.Order));
            var condSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sigSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buf = new List<WebKeyPreset>();

            for (int i = 0; i < providers.Count; i++)
            {
                var p = providers[i];
                Collect(p, p.CollectConditionKeys, buf, condSeen, CachedConditionKeys);
                Collect(p, p.CollectSignalKeys, buf, sigSeen, CachedSignalKeys);
            }
        }

        private static void Collect(
            IWebExternalKeyProvider provider,
            Action<List<WebKeyPreset>> collector,
            List<WebKeyPreset> buf,
            HashSet<string> seen,
            List<WebKeyPreset> target)
        {
            buf.Clear();
            try { collector(buf); }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WWWeb] Provider '{provider.ProviderName}' threw during Collect: {ex.Message}");
                return;
            }
            for (int i = 0; i < buf.Count; i++)
            {
                if (buf[i] != null && !string.IsNullOrWhiteSpace(buf[i].Key) && seen.Add(buf[i].Key))
                    target.Add(buf[i]);
            }
        }

        private static HashSet<string> BuildSet(IReadOnlyList<WebKeyPreset> items)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
                set.Add(items[i].Key);
            return set;
        }
    }
}
