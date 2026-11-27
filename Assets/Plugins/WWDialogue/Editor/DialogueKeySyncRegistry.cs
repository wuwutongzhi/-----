using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WWDialogue.Editor
{
    /// <summary>
    /// Implement in any Editor assembly to teach WWDialogue how to sync Expression & Action dropdown keys
    /// from project-specific animation assets (e.g., Animancer libraries, Live2D, Spine, AnimatorControllers).
    /// </summary>
    public interface IDialogueKeySyncProvider
    {
        int Order { get; }
        string ProviderName { get; }
        bool CanSync(Object source);
        bool TryExtractKeys(Object source, List<DialogueKeyPreset> expressions, List<DialogueKeyPreset> actions, out string summary);
    }

    public static class DialogueKeySyncRegistry
    {
        private static List<IDialogueKeySyncProvider> _providers;

        private static List<IDialogueKeySyncProvider> Providers
        {
            get
            {
                if (_providers == null)
                {
                    _providers = new List<IDialogueKeySyncProvider>();
                    foreach (var type in TypeCache.GetTypesDerivedFrom<IDialogueKeySyncProvider>())
                    {
                        if (type.IsAbstract || type.IsInterface)
                            continue;
                        if (Activator.CreateInstance(type) is IDialogueKeySyncProvider provider)
                            _providers.Add(provider);
                    }
                    _providers.Sort((a, b) => a.Order.CompareTo(b.Order));
                }
                return _providers;
            }
        }

        public static IDialogueKeySyncProvider FindProvider(Object source)
        {
            if (!source)
                return null;

            foreach (var provider in Providers)
            {
                if (provider.CanSync(source))
                    return provider;
            }
            return null;
        }

        public static Object LoadSyncSource(DialogueCharacter character)
        {
            if (!character || string.IsNullOrWhiteSpace(character.KeySyncSourceGuid))
                return null;
            string path = AssetDatabase.GUIDToAssetPath(character.KeySyncSourceGuid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path);
        }

        public static void SetSyncSource(DialogueCharacter character, Object source)
        {
            if (!character)
                return;

            string guid = string.Empty;
            if (source)
            {
                string path = AssetDatabase.GetAssetPath(source);
                if (!string.IsNullOrEmpty(path))
                    guid = AssetDatabase.AssetPathToGUID(path);
            }

            using var serialized = new SerializedObject(character);
            serialized.FindProperty("_keySyncSourceGuid").stringValue = guid;
            Undo.SetCurrentGroupName("设置角色同步源");
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(character);
            AssetDatabase.SaveAssetIfDirty(character);
        }

        public static bool TrySyncCharacter(DialogueCharacter character, Object source, out string summary)
        {
            summary = string.Empty;
            if (!character)
            {
                summary = "角色为空。";
                return false;
            }

            source ??= LoadSyncSource(character);
            if (!source)
            {
                summary = "请先指定同步源资产（例如 AnimatorController、角色 Prefab 或自定义动画库）。";
                return false;
            }

            var provider = FindProvider(source);
            if (provider == null)
            {
                summary = $"未找到支持「{source.GetType().Name}」的同步器。可在项目中实现 IDialogueKeySyncProvider。";
                return false;
            }

            var expressions = new List<DialogueKeyPreset>();
            var actions = new List<DialogueKeyPreset>();
            if (!provider.TryExtractKeys(source, expressions, actions, out summary))
                return false;

            ApplyPresets(character, expressions, actions, source);
            return true;
        }

        public static void ApplyPresets(
            DialogueCharacter character,
            IReadOnlyList<DialogueKeyPreset> expressions,
            IReadOnlyList<DialogueKeyPreset> actions,
            Object source = null)
        {
            using var serialized = new SerializedObject(character);
            WritePresetArray(serialized.FindProperty("_expressions"), expressions);
            WritePresetArray(serialized.FindProperty("_actions"), actions);

            if (source)
            {
                string path = AssetDatabase.GetAssetPath(source);
                if (!string.IsNullOrEmpty(path))
                    serialized.FindProperty("_keySyncSourceGuid").stringValue = AssetDatabase.AssetPathToGUID(path);
            }

            Undo.SetCurrentGroupName("同步角色表情与动作键");
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(character);
            AssetDatabase.SaveAssetIfDirty(character);
        }

        private static void WritePresetArray(SerializedProperty arrayProp, IReadOnlyList<DialogueKeyPreset> presets)
        {
            arrayProp.ClearArray();
            if (presets == null)
                return;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < presets.Count; i++)
            {
                var p = presets[i];
                if (p == null || string.IsNullOrWhiteSpace(p.Key) || !seen.Add(p.Key.Trim()))
                    continue;

                int idx = arrayProp.arraySize;
                arrayProp.InsertArrayElementAtIndex(idx);
                var elem = arrayProp.GetArrayElementAtIndex(idx);
                elem.FindPropertyRelative("_key").stringValue = p.Key.Trim();
                elem.FindPropertyRelative("_displayName").stringValue = p.DisplayName?.Trim() ?? string.Empty;
            }
        }
    }

    internal sealed class AnimatorControllerKeySyncProvider : IDialogueKeySyncProvider
    {
        public int Order => 100;
        public string ProviderName => "Unity AnimatorController";

        public bool CanSync(Object source) => ExtractController(source) != null;

        public bool TryExtractKeys(Object source, List<DialogueKeyPreset> expressions, List<DialogueKeyPreset> actions, out string summary)
        {
            var controller = ExtractController(source);
            if (!controller)
            {
                summary = "未在目标资产中找到 AnimatorController。";
                return false;
            }

            var triggerNames = controller.parameters
                .Where(p => p.type == AnimatorControllerParameterType.Trigger)
                .Select(p => p.name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (string name in triggerNames)
            {
                if (name.StartsWith("Expr", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Face", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Facial", StringComparison.OrdinalIgnoreCase))
                {
                    expressions.Add(new DialogueKeyPreset(name, name));
                }
                else
                {
                    actions.Add(new DialogueKeyPreset(name, name));
                }
            }

            // If no naming prefix matched expressions, also list all triggers as expressions for convenience.
            if (expressions.Count == 0)
            {
                foreach (string name in triggerNames)
                    expressions.Add(new DialogueKeyPreset(name, name));
            }

            summary = $"已从 AnimatorController「{controller.name}」同步 {expressions.Count} 个表情键、{actions.Count} 个动作键。";
            return true;
        }

        private static AnimatorController ExtractController(Object source)
        {
            if (source is AnimatorController ac)
                return ac;
            if (source is AnimatorOverrideController aoc)
                return aoc.runtimeAnimatorController as AnimatorController;
            if (source is GameObject go)
            {
                var anim = go.GetComponentInChildren<Animator>(true);
                if (anim && anim.runtimeAnimatorController is AnimatorController ctrl)
                    return ctrl;
                if (anim && anim.runtimeAnimatorController is AnimatorOverrideController ov)
                    return ov.runtimeAnimatorController as AnimatorController;
            }
            return null;
        }
    }
}
