using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WWDialogue.Editor
{
    public enum DialogueEntryTemplate
    {
        SequentialOnce,
        DailyRandom,
        ConditionalEvent,
        StoryGlobal,
        PickupBark
    }

    public static class DialogueAssetActions
    {
        public static DialogueDatabase CreateDatabase()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "新建对话库", "DialogueDatabase", "asset", "选择保存对话库的位置（角色与会话将作为子资产收纳在库内）。");
            if (string.IsNullOrEmpty(path))
                return null;

            if (AssetPathIsOccupied(path))
            {
                EditorUtility.DisplayDialog("无法新建对话库", "此路径已有资产，请选择其他名称。", "确定");
                return null;
            }

            return CreateDatabaseAt(path);
        }

        public static DialogueDatabase CreateDatabaseAt(string path)
        {
            string folder = GetFolder(path);
            if (string.IsNullOrEmpty(folder)
                || !path.StartsWith("Assets/", StringComparison.Ordinal)
                || !string.Equals(Path.GetExtension(path), ".asset", StringComparison.OrdinalIgnoreCase)
                || !AssetDatabase.IsValidFolder(folder))
            {
                throw new ArgumentException("请选择 Assets 下已存在的目录，并使用 .asset 扩展名。", nameof(path));
            }

            if (AssetPathIsOccupied(path))
                throw new IOException($"已有资产占用路径 {path}。");

            var database = ScriptableObject.CreateInstance<DialogueDatabase>();
            AssetDatabase.CreateAsset(database, path);
            AssetDatabase.SaveAssets();
            return database;
        }

        public static DialogueCharacter CreateCharacter(DialogueDatabase database, string displayName)
        {
            string name = NormalizeName(displayName, "新角色");
            var character = CreateSubAsset<DialogueCharacter>(database, $"Char_{SanitizeName(name)}", "_displayName", name);

            using var serialized = new SerializedObject(database);
            var characters = serialized.FindProperty("_characters");
            var slot = AppendElement(characters);
            slot.objectReferenceValue = character;
            ApplyChange(serialized, "添加对话角色");
            AssetDatabase.SaveAssets();
            return character;
        }

        public static bool RemoveCharacter(DialogueDatabase database, DialogueCharacter character, bool deleteUnusedSubAsset = true)
        {
            if (!database || !character || IsCharacterUsed(database, character))
                return false;

            using var serialized = new SerializedObject(database);
            var characters = serialized.FindProperty("_characters");
            bool removed = false;
            for (int i = characters.arraySize - 1; i >= 0; i--)
            {
                var slot = characters.GetArrayElementAtIndex(i);
                if (slot.objectReferenceValue == character)
                {
                    slot.objectReferenceValue = null;
                    characters.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            ApplyChange(serialized, "移除对话角色");

            if (deleteUnusedSubAsset && IsSubAssetOf(character, database))
            {
                AssetDatabase.RemoveObjectFromAsset(character);
                Object.DestroyImmediate(character, true);
                AssetDatabase.SaveAssets();
            }

            return true;
        }

        public static DialogueConversation CreateConversation(
            DialogueDatabase database,
            string title,
            DialoguePresentationStyle defaultStyle = DialoguePresentationStyle.DialogueBox,
            bool isBlocking = true,
            bool autoAdvance = false)
        {
            string name = NormalizeName(title, "新会话");
            var conversation = CreateSubAsset<DialogueConversation>(database, $"Conv_{SanitizeName(name)}", "_title", name);
            using (var serialized = new SerializedObject(conversation))
            {
                serialized.FindProperty("_defaultStyle").intValue = (int)defaultStyle;
                serialized.FindProperty("_isBlocking").boolValue = isBlocking;
                serialized.FindProperty("_autoAdvance").boolValue = autoAdvance;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(conversation);
            AssetDatabase.SaveAssets();
            return conversation;
        }

        public static string AddEntryFromTemplate(
            DialogueDatabase database,
            DialogueCharacter owner,
            DialogueEntryTemplate template)
        {
            string groupTag;
            string title;
            int priority;
            int playLimit;
            int weight = 1;
            bool avoidRepeat = true;
            DialogueTrigger trigger;
            DialoguePresentationStyle style;
            bool isBlocking;
            bool autoAdvance;
            DialogueInterruptPolicy interruptPolicy;

            switch (template)
            {
                case DialogueEntryTemplate.SequentialOnce:
                    groupTag = "初见序列";
                    int existingSeq = database.Entries.Count(e => e != null && e.Owner == owner && e.GroupTag == groupTag);
                    title = existingSeq == 0 ? "首次对话" : $"第 {existingSeq + 1} 次对话";
                    priority = Mathf.Max(210, 300 - existingSeq * 10);
                    playLimit = 1;
                    trigger = DialogueTrigger.Click;
                    style = DialoguePresentationStyle.SpeechBubble;
                    isBlocking = false;
                    autoAdvance = false;
                    interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority;
                    break;

                case DialogueEntryTemplate.DailyRandom:
                    groupTag = "日常随机";
                    title = "日常闲聊";
                    priority = 100;
                    playLimit = 0;
                    trigger = DialogueTrigger.Click;
                    style = DialoguePresentationStyle.SpeechBubble;
                    isBlocking = false;
                    autoAdvance = false;
                    interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority;
                    break;

                case DialogueEntryTemplate.ConditionalEvent:
                    groupTag = "事件反应";
                    title = "事件后对话";
                    priority = 400;
                    playLimit = 1;
                    trigger = DialogueTrigger.Click;
                    style = DialoguePresentationStyle.DialogueBox;
                    isBlocking = true;
                    autoAdvance = false;
                    interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority;
                    break;

                case DialogueEntryTemplate.PickupBark:
                    groupTag = "轻吐槽/旁白";
                    title = "场景反馈";
                    priority = 250;
                    playLimit = 1;
                    trigger = owner == null ? DialogueTrigger.Event : DialogueTrigger.Click;
                    style = DialoguePresentationStyle.BarkSubtitle;
                    isBlocking = false;
                    autoAdvance = true;
                    interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority;
                    break;

                default:
                    groupTag = "剧情";
                    title = "剧情对话";
                    priority = 500;
                    playLimit = 1;
                    trigger = owner == null ? DialogueTrigger.Event : DialogueTrigger.Click;
                    style = DialoguePresentationStyle.DialogueBox;
                    isBlocking = true;
                    autoAdvance = false;
                    interruptPolicy = DialogueInterruptPolicy.AlwaysInterrupt;
                    break;
            }

            var conversation = CreateConversation(database, title, style, isBlocking, autoAdvance);
            string id = NewId();

            using var serialized = new SerializedObject(database);
            var entry = AppendElement(serialized.FindProperty("_entries"));
            entry.FindPropertyRelative("_id").stringValue = id;
            entry.FindPropertyRelative("_owner").objectReferenceValue = owner;
            entry.FindPropertyRelative("_groupTag").stringValue = groupTag;
            entry.FindPropertyRelative("_triggers").intValue = (int)trigger;
            entry.FindPropertyRelative("_triggerEventKey").stringValue = "";
            entry.FindPropertyRelative("_priority").intValue = priority;
            entry.FindPropertyRelative("_playLimit").intValue = playLimit;
            entry.FindPropertyRelative("_weight").intValue = weight;
            entry.FindPropertyRelative("_avoidImmediateRepeat").boolValue = avoidRepeat;
            entry.FindPropertyRelative("_interruptPolicy").intValue = (int)interruptPolicy;
            var conditions = entry.FindPropertyRelative("_conditions");
            conditions.ClearArray();
            if (template == DialogueEntryTemplate.ConditionalEvent)
            {
                var cond = AppendElement(conditions);
                cond.FindPropertyRelative("_kind").intValue = (int)DialogueConditionKind.EventCompleted;
                cond.FindPropertyRelative("_key").stringValue = "";
                cond.FindPropertyRelative("_stringValue").stringValue = "";
                cond.FindPropertyRelative("_character").objectReferenceValue = null;
                cond.FindPropertyRelative("_intValue").intValue = 0;
            }
            entry.FindPropertyRelative("_conversation").objectReferenceValue = conversation;
            ApplyChange(serialized, "新增对话入口");
            AssetDatabase.SaveAssets();
            return id;
        }

        public static string DuplicateEntry(DialogueDatabase database, string sourceEntryId)
        {
            if (!database || string.IsNullOrEmpty(sourceEntryId))
                return null;

            var source = database.FindEntryById(sourceEntryId);
            if (source == null)
                return null;

            DialogueConversation clonedConv = null;
            if (source.Conversation != null)
            {
                clonedConv = Object.Instantiate(source.Conversation);
                clonedConv.name = $"Conv_{SanitizeName(source.Conversation.Title)}_Copy";
                AssetDatabase.AddObjectToAsset(clonedConv, database);
                using (var convSo = new SerializedObject(clonedConv))
                {
                    convSo.FindProperty("_id").stringValue = NewId();
                    convSo.FindProperty("_title").stringValue = string.IsNullOrWhiteSpace(source.Conversation.Title)
                        ? "会话副本"
                        : source.Conversation.Title + " (副本)";
                    var lines = convSo.FindProperty("_lines");
                    for (int i = 0; i < lines.arraySize; i++)
                        lines.GetArrayElementAtIndex(i).FindPropertyRelative("_id").stringValue = NewId();
                    convSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            string newId = NewId();
            using var serialized = new SerializedObject(database);
            var entries = serialized.FindProperty("_entries");
            int sourceIndex = FindElementIndex(entries, sourceEntryId);
            if (sourceIndex < 0)
                return null;

            entries.InsertArrayElementAtIndex(sourceIndex + 1);
            var copy = entries.GetArrayElementAtIndex(sourceIndex + 1);
            copy.FindPropertyRelative("_id").stringValue = newId;
            if (clonedConv != null)
                copy.FindPropertyRelative("_conversation").objectReferenceValue = clonedConv;

            ApplyChange(serialized, "复制对话入口");
            AssetDatabase.SaveAssets();
            return newId;
        }

        public static bool RemoveEntry(DialogueDatabase database, string id, bool deleteUnusedSubAsset = true)
        {
            if (!database || string.IsNullOrEmpty(id))
                return false;

            var targetEntry = database.FindEntryById(id);
            var conversation = targetEntry?.Conversation;

            using var serialized = new SerializedObject(database);
            var entries = serialized.FindProperty("_entries");
            int index = FindElementIndex(entries, id);
            if (index < 0)
                return false;

            entries.DeleteArrayElementAtIndex(index);
            ApplyChange(serialized, "移除对话入口");

            if (deleteUnusedSubAsset && conversation != null && IsSubAssetOf(conversation, database) && !IsConversationUsed(database, conversation))
            {
                AssetDatabase.RemoveObjectFromAsset(conversation);
                Object.DestroyImmediate(conversation, true);
                AssetDatabase.SaveAssets();
            }

            return true;
        }

        public static string InsertLine(DialogueConversation conversation, int index, DialogueCharacter speaker)
        {
            using var serialized = new SerializedObject(conversation);
            var lines = serialized.FindProperty("_lines");
            index = Mathf.Clamp(index, 0, lines.arraySize);
            lines.InsertArrayElementAtIndex(index);
            var line = lines.GetArrayElementAtIndex(index);
            string id = NewId();
            line.FindPropertyRelative("_id").stringValue = id;
            line.FindPropertyRelative("_speaker").objectReferenceValue = speaker;
            line.FindPropertyRelative("_text").stringValue = "";
            line.FindPropertyRelative("_presentationOverride").intValue = (int)DialoguePresentationStyle.Inherit;
            line.FindPropertyRelative("_customStyleKey").stringValue = "";
            line.FindPropertyRelative("_worldAnchorKey").stringValue = "";
            line.FindPropertyRelative("_autoAdvanceDelay").floatValue = 0f;
            line.FindPropertyRelative("_expressionKey").stringValue = "";
            line.FindPropertyRelative("_actionKey").stringValue = "";
            line.FindPropertyRelative("_facingMode").intValue = (int)DialogueFacingMode.None;
            line.FindPropertyRelative("_facingTarget").objectReferenceValue = null;
            line.FindPropertyRelative("_voice").objectReferenceValue = null;
            line.FindPropertyRelative("_voiceCueId").stringValue = "";
            line.FindPropertyRelative("_soundEffect").objectReferenceValue = null;
            line.FindPropertyRelative("_soundEffectCueId").stringValue = "";
            line.FindPropertyRelative("_signalKey").stringValue = "";
            ApplyChange(serialized, "插入台词");
            return id;
        }

        public static string DuplicateLine(DialogueConversation conversation, string sourceLineId)
        {
            using var serialized = new SerializedObject(conversation);
            var lines = serialized.FindProperty("_lines");
            int index = FindElementIndex(lines, sourceLineId);
            if (index < 0)
                return null;

            lines.InsertArrayElementAtIndex(index + 1);
            var copy = lines.GetArrayElementAtIndex(index + 1);
            string newId = NewId();
            copy.FindPropertyRelative("_id").stringValue = newId;
            ApplyChange(serialized, "复制台词");
            return newId;
        }

        public static bool RemoveLine(DialogueConversation conversation, string id)
        {
            using var serialized = new SerializedObject(conversation);
            var lines = serialized.FindProperty("_lines");
            int index = FindElementIndex(lines, id);
            if (index < 0)
                return false;

            lines.DeleteArrayElementAtIndex(index);
            ApplyChange(serialized, "移除台词");
            return true;
        }

        public static bool MoveLine(DialogueConversation conversation, string id, int targetIndex)
        {
            using var serialized = new SerializedObject(conversation);
            var lines = serialized.FindProperty("_lines");
            int index = FindElementIndex(lines, id);
            if (index < 0 || targetIndex < 0 || targetIndex >= lines.arraySize || targetIndex == index)
                return false;

            lines.MoveArrayElement(index, targetIndex);
            ApplyChange(serialized, "移动台词");
            return true;
        }

        public static void AddCondition(DialogueDatabase database, string entryId, DialogueConditionKind kind = DialogueConditionKind.EventCompleted)
        {
            using var serialized = new SerializedObject(database);
            var entries = serialized.FindProperty("_entries");
            int index = FindElementIndex(entries, entryId);
            if (index < 0)
                return;

            var conditions = entries.GetArrayElementAtIndex(index).FindPropertyRelative("_conditions");
            var cond = AppendElement(conditions);
            cond.FindPropertyRelative("_kind").intValue = (int)kind;
            cond.FindPropertyRelative("_key").stringValue = "";
            cond.FindPropertyRelative("_stringValue").stringValue = "";
            cond.FindPropertyRelative("_character").objectReferenceValue = null;
            cond.FindPropertyRelative("_intValue").intValue = 0;
            ApplyChange(serialized, "添加对话条件");
        }

        public static void RemoveCondition(DialogueDatabase database, string entryId, int conditionIndex)
        {
            using var serialized = new SerializedObject(database);
            var entries = serialized.FindProperty("_entries");
            int index = FindElementIndex(entries, entryId);
            if (index < 0)
                return;

            var conditions = entries.GetArrayElementAtIndex(index).FindPropertyRelative("_conditions");
            if (conditionIndex < 0 || conditionIndex >= conditions.arraySize)
                return;

            conditions.DeleteArrayElementAtIndex(conditionIndex);
            ApplyChange(serialized, "移除对话条件");
        }

        public static void SyncSubAssetName(Object asset, string prefix, string title)
        {
            if (!asset || string.IsNullOrWhiteSpace(title))
                return;

            string dbPath = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(dbPath) || AssetDatabase.IsMainAsset(asset))
                return;

            string desired = $"{prefix}_{SanitizeName(title)}";
            if (asset.name != desired)
            {
                asset.name = desired;
                EditorUtility.SetDirty(asset);
            }
        }

        public static int CleanupOrphanSubAssets(DialogueDatabase database)
        {
            if (!database)
                return 0;

            string path = AssetDatabase.GetAssetPath(database);
            if (string.IsNullOrEmpty(path))
                return 0;

            var usedObjects = new HashSet<Object> { database };
            foreach (var c in database.Characters)
                if (c) usedObjects.Add(c);
            foreach (var e in database.Entries)
            {
                if (e == null) continue;
                if (e.Owner) usedObjects.Add(e.Owner);
                if (e.Conversation) usedObjects.Add(e.Conversation);
            }

            int removed = 0;
            var all = AssetDatabase.LoadAllAssetsAtPath(path);
            foreach (var obj in all)
            {
                if (!obj || usedObjects.Contains(obj))
                    continue;
                if (obj is DialogueCharacter || obj is DialogueConversation)
                {
                    AssetDatabase.RemoveObjectFromAsset(obj);
                    Object.DestroyImmediate(obj, true);
                    removed++;
                }
            }

            if (removed > 0)
            {
                EditorUtility.SetDirty(database);
                AssetDatabase.SaveAssets();
            }

            return removed;
        }

        public static bool IsCharacterUsed(DialogueDatabase database, DialogueCharacter character)
        {
            foreach (var entry in database.Entries)
            {
                if (entry == null) continue;
                if (entry.Owner == character)
                    return true;

                if (entry.Conditions != null)
                {
                    foreach (var cond in entry.Conditions)
                        if (cond != null && cond.Character == character)
                            return true;
                }

                if (entry.Conversation == null)
                    continue;

                foreach (var line in entry.Conversation.Lines)
                {
                    if (line != null && (line.Speaker == character || line.FacingTarget == character))
                        return true;
                }
            }

            return false;
        }

        public static bool IsConversationUsed(DialogueDatabase database, DialogueConversation conversation)
        {
            foreach (var entry in database.Entries)
            {
                if (entry != null && entry.Conversation == conversation)
                    return true;
            }
            return false;
        }

        public static bool IsSubAssetOf(Object candidate, Object mainAsset)
        {
            if (!candidate || !mainAsset || candidate == mainAsset)
                return false;
            string mainPath = AssetDatabase.GetAssetPath(mainAsset);
            return !string.IsNullOrEmpty(mainPath) &&
                   string.Equals(AssetDatabase.GetAssetPath(candidate), mainPath, StringComparison.OrdinalIgnoreCase);
        }

        private static T CreateSubAsset<T>(DialogueDatabase database, string assetName, string nameProperty, string displayName)
            where T : ScriptableObject
        {
            string databasePath = AssetDatabase.GetAssetPath(database);
            if (string.IsNullOrEmpty(databasePath))
                throw new InvalidOperationException("请先保存对话库，再添加角色或会话。");

            T asset = ScriptableObject.CreateInstance<T>();
            asset.name = assetName;
            using (var serialized = new SerializedObject(asset))
            {
                serialized.FindProperty("_id").stringValue = NewId();
                serialized.FindProperty(nameProperty).stringValue = displayName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.AddObjectToAsset(asset, database);
            EditorUtility.SetDirty(database);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static SerializedProperty AppendElement(SerializedProperty array)
        {
            int index = array.arraySize;
            array.InsertArrayElementAtIndex(index);
            return array.GetArrayElementAtIndex(index);
        }

        private static int FindElementIndex(SerializedProperty array, string id)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                if (array.GetArrayElementAtIndex(i).FindPropertyRelative("_id").stringValue == id)
                    return i;
            }
            return -1;
        }

        private static void ApplyChange(SerializedObject serialized, string undoName)
        {
            Undo.SetCurrentGroupName(undoName);
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(serialized.targetObject);
            AssetDatabase.SaveAssetIfDirty(serialized.targetObject);
        }

        private static bool AssetPathIsOccupied(string path) =>
            AssetDatabase.AssetPathExists(path) || File.Exists(path) || Directory.Exists(path);

        private static string GetFolder(string path) => Path.GetDirectoryName(path)?.Replace('\\', '/');

        private static string NormalizeName(string value, string fallback) =>
            string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

        private static string SanitizeName(string value)
        {
            string s = string.IsNullOrWhiteSpace(value) ? "Item" : value.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars())
                s = s.Replace(invalid, '_');
            return s.Replace(' ', '_');
        }

        private static string NewId() => Guid.NewGuid().ToString("N");
    }
}
