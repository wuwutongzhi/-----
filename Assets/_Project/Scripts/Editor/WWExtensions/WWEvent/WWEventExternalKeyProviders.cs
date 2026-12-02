using System;
using System.Collections.Generic;
using UnityEditor;
using WWAudio;
using WWChat.Editor;
using WWDialogue;
using WWDialogue.Editor;
using WWEvent;
using WWWeb.Editor;

namespace DesktopGame.Editor
{
    internal static class EventCatalogEditorLoader
    {
        public static IEnumerable<EventCatalog> LoadAllCatalogs()
        {
            var guids = AssetDatabase.FindAssets("t:EventCatalog");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var catalog = AssetDatabase.LoadAssetAtPath<EventCatalog>(path);
                if (catalog != null)
                    yield return catalog;
            }
        }

        public static void CollectAudioCueIds(Action<string, string> sink)
        {
            var guids = AssetDatabase.FindAssets("t:AudioDatabase");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var db = AssetDatabase.LoadAssetAtPath<AudioDatabase>(path);
                if (db == null || db.Cues == null)
                    continue;
                for (int c = 0; c < db.Cues.Count; c++)
                {
                    var cue = db.Cues[c];
                    if (cue != null && !string.IsNullOrWhiteSpace(cue.Id))
                        sink(cue.Id, cue.Id);
                }
            }
        }
    }

    public sealed class DesktopDialogueExternalKeyProvider : IDialogueExternalKeyProvider
    {
        public int Order => 10;
        public string ProviderName => "WWEvent Catalog -> WWDialogue";

        public void CollectEventKeys(List<DialogueKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && (def.Kind == EventKind.Event || def.Kind == EventKind.Signal) && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new DialogueKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectFlagKeys(List<DialogueKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && def.Kind == EventKind.Flag && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new DialogueKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectSignalKeys(List<DialogueKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && (def.Kind == EventKind.Signal || def.Kind == EventKind.Event) && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new DialogueKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectAudioCueKeys(List<DialogueKeyPreset> keys) =>
            EventCatalogEditorLoader.CollectAudioCueIds((id, label) => keys.Add(new DialogueKeyPreset(id, label)));
    }

    public sealed class DesktopChatExternalKeyProvider : IChatExternalKeyProvider
    {
        public int Order => 10;
        public string ProviderName => "WWEvent Catalog -> WWChat";

        public void CollectEventKeys(List<ChatKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && (def.Kind == EventKind.Event || def.Kind == EventKind.Signal) && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new ChatKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectFlagKeys(List<ChatKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && def.Kind == EventKind.Flag && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new ChatKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectStatKeys(List<ChatKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && def.Kind == EventKind.Stat && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new ChatKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectSignalKeys(List<ChatKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && (def.Kind == EventKind.Signal || def.Kind == EventKind.Event) && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new ChatKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectAudioCueKeys(List<ChatKeyPreset> keys) =>
            EventCatalogEditorLoader.CollectAudioCueIds((id, label) => keys.Add(new ChatKeyPreset(id, label)));
    }

    public sealed class DesktopWebExternalKeyProvider : IWebExternalKeyProvider
    {
        public int Order => 10;
        public string ProviderName => "WWEvent Catalog -> WWWeb";

        public void CollectConditionKeys(List<WebKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && def.Kind == EventKind.Flag && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new WebKeyPreset(def.Key, def.DisplayName));
                }
            }
        }

        public void CollectSignalKeys(List<WebKeyPreset> keys)
        {
            foreach (var catalog in EventCatalogEditorLoader.LoadAllCatalogs())
            {
                foreach (var def in catalog.Events)
                {
                    if (def != null && (def.Kind == EventKind.Signal || def.Kind == EventKind.Event) && !string.IsNullOrWhiteSpace(def.Key))
                        keys.Add(new WebKeyPreset(def.Key, def.DisplayName));
                }
            }
        }
    }
}
