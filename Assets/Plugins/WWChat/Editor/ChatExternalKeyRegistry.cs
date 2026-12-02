using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WWChat.Editor
{
    public sealed class ChatKeyPreset
    {
        public string Key { get; }
        public string DisplayName { get; }

        public string Label => string.IsNullOrWhiteSpace(DisplayName) || string.Equals(DisplayName, Key, StringComparison.OrdinalIgnoreCase)
            ? Key
            : $"{DisplayName} ({Key})";

        public ChatKeyPreset(string key, string displayName = null)
        {
            Key = key?.Trim() ?? string.Empty;
            DisplayName = displayName?.Trim() ?? string.Empty;
        }
    }

    /// <summary>
    /// Implement in any project Editor assembly to inject Event, Flag, Stat, Signal, AudioCue, and Attachment keys
    /// into WWChat Editor dropdown pickers and static validation (zero cross-plugin references).
    /// </summary>
    public interface IChatExternalKeyProvider
    {
        int Order => 0;
        string ProviderName { get; }
        void CollectEventKeys(List<ChatKeyPreset> keys) { }
        void CollectFlagKeys(List<ChatKeyPreset> keys) { }
        void CollectStatKeys(List<ChatKeyPreset> keys) { }
        void CollectSignalKeys(List<ChatKeyPreset> keys) { }
        void CollectAudioCueKeys(List<ChatKeyPreset> keys) { }
        void CollectAttachmentKeys(List<ChatKeyPreset> keys) { }
    }

    /// <summary>
    /// Auto-discovers all IChatExternalKeyProvider implementations via TypeCache.
    /// </summary>
    public static class ChatExternalKeyRegistry
    {
        private static readonly List<ChatKeyPreset> CachedEventKeys = new();
        private static readonly List<ChatKeyPreset> CachedFlagKeys = new();
        private static readonly List<ChatKeyPreset> CachedStatKeys = new();
        private static readonly List<ChatKeyPreset> CachedSignalKeys = new();
        private static readonly List<ChatKeyPreset> CachedAudioCueKeys = new();
        private static readonly List<ChatKeyPreset> CachedAttachmentKeys = new();
        private static bool _initialized;

        public static IReadOnlyList<ChatKeyPreset> EventKeys { get { Ensure(); return CachedEventKeys; } }
        public static IReadOnlyList<ChatKeyPreset> FlagKeys { get { Ensure(); return CachedFlagKeys; } }
        public static IReadOnlyList<ChatKeyPreset> StatKeys { get { Ensure(); return CachedStatKeys; } }
        public static IReadOnlyList<ChatKeyPreset> SignalKeys { get { Ensure(); return CachedSignalKeys; } }
        public static IReadOnlyList<ChatKeyPreset> AudioCueKeys { get { Ensure(); return CachedAudioCueKeys; } }
        public static IReadOnlyList<ChatKeyPreset> AttachmentKeys { get { Ensure(); return CachedAttachmentKeys; } }

        public static HashSet<string> GetKnownEventKeySet() => BuildSet(EventKeys);
        public static HashSet<string> GetKnownFlagKeySet() => BuildSet(FlagKeys);
        public static HashSet<string> GetKnownStatKeySet() => BuildSet(StatKeys);
        public static HashSet<string> GetKnownSignalKeySet() => BuildSet(SignalKeys);
        public static HashSet<string> GetKnownAudioCueKeySet() => BuildSet(AudioCueKeys);
        public static HashSet<string> GetKnownAttachmentKeySet() => BuildSet(AttachmentKeys);

        private static void Ensure()
        {
            if (!_initialized)
                Refresh();
        }

        public static void Refresh()
        {
            _initialized = true;
            CachedEventKeys.Clear();
            CachedFlagKeys.Clear();
            CachedStatKeys.Clear();
            CachedSignalKeys.Clear();
            CachedAudioCueKeys.Clear();
            CachedAttachmentKeys.Clear();

            var providers = new List<IChatExternalKeyProvider>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IChatExternalKeyProvider>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                try
                {
                    if (Activator.CreateInstance(type) is IChatExternalKeyProvider provider)
                        providers.Add(provider);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WWChat] Failed to instantiate IChatExternalKeyProvider '{type.Name}': {ex.Message}");
                }
            }

            providers.Sort((a, b) => a.Order.CompareTo(b.Order));

            var eventSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var flagSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var statSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var signalSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var audioSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var attachSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new List<ChatKeyPreset>();

            for (int i = 0; i < providers.Count; i++)
            {
                var p = providers[i];
                CollectInto(p, p.CollectEventKeys, buffer, eventSeen, CachedEventKeys);
                CollectInto(p, p.CollectFlagKeys, buffer, flagSeen, CachedFlagKeys);
                CollectInto(p, p.CollectStatKeys, buffer, statSeen, CachedStatKeys);
                CollectInto(p, p.CollectSignalKeys, buffer, signalSeen, CachedSignalKeys);
                CollectInto(p, p.CollectAudioCueKeys, buffer, audioSeen, CachedAudioCueKeys);
                CollectInto(p, p.CollectAttachmentKeys, buffer, attachSeen, CachedAttachmentKeys);
            }
        }

        private static void CollectInto(
            IChatExternalKeyProvider provider,
            Action<List<ChatKeyPreset>> collector,
            List<ChatKeyPreset> buffer,
            HashSet<string> seen,
            List<ChatKeyPreset> target)
        {
            buffer.Clear();
            try
            {
                collector(buffer);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WWChat] Provider '{provider.ProviderName}' threw during Collect: {ex.Message}");
                return;
            }

            for (int i = 0; i < buffer.Count; i++)
            {
                var item = buffer[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Key))
                    continue;
                if (seen.Add(item.Key))
                    target.Add(item);
            }
        }

        private static HashSet<string> BuildSet(IReadOnlyList<ChatKeyPreset> presets)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < presets.Count; i++)
                set.Add(presets[i].Key);
            return set;
        }
    }
}
