using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WWDialogue.Editor
{
    /// <summary>
    /// Implement in any project Editor assembly to inject Event, Flag, Signal, and AudioCue keys
    /// into WWDialogue Editor dropdown pickers and static validation (zero cross-plugin references).
    /// </summary>
    public interface IDialogueExternalKeyProvider
    {
        int Order => 0;
        string ProviderName { get; }
        void CollectEventKeys(List<DialogueKeyPreset> keys) { }
        void CollectFlagKeys(List<DialogueKeyPreset> keys) { }
        void CollectSignalKeys(List<DialogueKeyPreset> keys) { }
        void CollectAudioCueKeys(List<DialogueKeyPreset> keys) { }
    }

    /// <summary>
    /// Auto-discovers all IDialogueExternalKeyProvider implementations via TypeCache.
    /// </summary>
    public static class DialogueExternalKeyRegistry
    {
        private static readonly List<DialogueKeyPreset> CachedEventKeys = new();
        private static readonly List<DialogueKeyPreset> CachedFlagKeys = new();
        private static readonly List<DialogueKeyPreset> CachedSignalKeys = new();
        private static readonly List<DialogueKeyPreset> CachedAudioCueKeys = new();
        private static bool _initialized;

        public static IReadOnlyList<DialogueKeyPreset> EventKeys { get { Ensure(); return CachedEventKeys; } }
        public static IReadOnlyList<DialogueKeyPreset> FlagKeys { get { Ensure(); return CachedFlagKeys; } }
        public static IReadOnlyList<DialogueKeyPreset> SignalKeys { get { Ensure(); return CachedSignalKeys; } }
        public static IReadOnlyList<DialogueKeyPreset> AudioCueKeys { get { Ensure(); return CachedAudioCueKeys; } }

        public static HashSet<string> GetKnownEventKeySet() => BuildSet(EventKeys);
        public static HashSet<string> GetKnownFlagKeySet() => BuildSet(FlagKeys);
        public static HashSet<string> GetKnownSignalKeySet() => BuildSet(SignalKeys);
        public static HashSet<string> GetKnownAudioCueKeySet() => BuildSet(AudioCueKeys);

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
            CachedSignalKeys.Clear();
            CachedAudioCueKeys.Clear();

            var providers = new List<IDialogueExternalKeyProvider>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IDialogueExternalKeyProvider>())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                try
                {
                    if (Activator.CreateInstance(type) is IDialogueExternalKeyProvider provider)
                        providers.Add(provider);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[WWDialogue] Failed to instantiate IDialogueExternalKeyProvider '{type.Name}': {ex.Message}");
                }
            }

            providers.Sort((a, b) => a.Order.CompareTo(b.Order));

            var eventSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var flagSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var signalSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var audioSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new List<DialogueKeyPreset>();

            for (int i = 0; i < providers.Count; i++)
            {
                var p = providers[i];
                CollectInto(p, p.CollectEventKeys, buffer, eventSeen, CachedEventKeys);
                CollectInto(p, p.CollectFlagKeys, buffer, flagSeen, CachedFlagKeys);
                CollectInto(p, p.CollectSignalKeys, buffer, signalSeen, CachedSignalKeys);
                CollectInto(p, p.CollectAudioCueKeys, buffer, audioSeen, CachedAudioCueKeys);
            }
        }

        private static void CollectInto(
            IDialogueExternalKeyProvider provider,
            Action<List<DialogueKeyPreset>> collector,
            List<DialogueKeyPreset> buffer,
            HashSet<string> seen,
            List<DialogueKeyPreset> target)
        {
            buffer.Clear();
            try
            {
                collector(buffer);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WWDialogue] Provider '{provider.ProviderName}' threw during Collect: {ex.Message}");
                return;
            }

            for (int i = 0; i < buffer.Count; i++)
            {
                var item = buffer[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Key))
                    continue;
                string key = item.Key.Trim();
                if (seen.Add(key))
                    target.Add(new DialogueKeyPreset(key, item.DisplayName));
            }
        }

        private static HashSet<string> BuildSet(IReadOnlyList<DialogueKeyPreset> presets)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < presets.Count; i++)
                set.Add(presets[i].Key);
            return set;
        }
    }
}
