using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WWDialogue.Editor
{
    public static class DialogueAssetActions
    {
        public static DialogueDatabase CreateDatabase()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "新建对话库", "DialogueDatabase", "asset", "选择保存对话库的位置。");
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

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
            {
                throw new IOException($"已有资产占用路径 {path}。");
            }

            var database = ScriptableObject.CreateInstance<DialogueDatabase>();
            SaveNewAsset(database, path);
            return database;
        }

        public static DialogueCharacter CreateCharacter(DialogueDatabase database, string displayName)
        {
            string name = NormalizeName(displayName, "新角色");
            var character = CreateContentAsset<DialogueCharacter>(database, $"角色 - {name}", "_displayName", name);

            using var serialized = new SerializedObject(database);
            var characters = serialized.FindProperty("_characters");
            var slot = AppendElement(characters);
            slot.objectReferenceValue = character;
            ApplyChange(serialized, "添加对话角色");
            return character;
        }

        public static DialogueConversation CreateConversation(DialogueDatabase database, string title)
        {
            string name = NormalizeName(title, "新会话");
            return CreateContentAsset<DialogueConversation>(database, $"会话 - {name}", "_title", name);
        }

        public static string AddEntry(DialogueDatabase database, DialogueCharacter owner, DialogueCategory category,
            DialogueConversation conversation)
        {
            var (priority, playLimit) = category switch
            {
                DialogueCategory.First => (300, 1),
                DialogueCategory.Second => (200, 1),
                DialogueCategory.Daily => (100, 0),
                DialogueCategory.AfterEvent => (400, 1),
                DialogueCategory.Story => (500, 0),
                _ => throw new ArgumentOutOfRangeException(nameof(category))
            };
            DialogueTrigger trigger = owner == null && category == DialogueCategory.Story
                ? DialogueTrigger.Event
                : DialogueTrigger.Click;
            string prerequisite = category == DialogueCategory.Second ? FindFirstEntryId(database, owner) : "";
            string id = NewId();

            using var serialized = new SerializedObject(database);
            var entry = AppendElement(serialized.FindProperty("_entries"));
            entry.FindPropertyRelative("_id").stringValue = id;
            entry.FindPropertyRelative("_owner").objectReferenceValue = owner;
            entry.FindPropertyRelative("_category").intValue = (int)category;
            entry.FindPropertyRelative("_triggers").intValue = (int)trigger;
            entry.FindPropertyRelative("_requiredEventKey").stringValue = "";
            entry.FindPropertyRelative("_affinityCharacter").objectReferenceValue = null;
            entry.FindPropertyRelative("_minimumAffinity").intValue = 0;
            entry.FindPropertyRelative("_triggerEventKey").stringValue = "";
            entry.FindPropertyRelative("_priority").intValue = priority;
            entry.FindPropertyRelative("_playLimit").intValue = playLimit;
            entry.FindPropertyRelative("_weight").intValue = 1;
            entry.FindPropertyRelative("_requiredCompletedEntryId").stringValue = prerequisite;
            entry.FindPropertyRelative("_conversation").objectReferenceValue = conversation;
            ApplyChange(serialized, "添加对话入口");
            return id;
        }

        public static bool RemoveEntry(DialogueDatabase database, string id)
        {
            using var serialized = new SerializedObject(database);
            var entries = serialized.FindProperty("_entries");
            int index = FindElementIndex(entries, id);
            if (index < 0)
            {
                return false;
            }

            entries.DeleteArrayElementAtIndex(index);
            ApplyChange(serialized, "移除对话入口");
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
            line.FindPropertyRelative("_facingMode").intValue = (int)DialogueFacingMode.None;
            line.FindPropertyRelative("_facingTarget").objectReferenceValue = null;
            line.FindPropertyRelative("_expressionKey").stringValue = "";
            line.FindPropertyRelative("_voice").objectReferenceValue = null;
            line.FindPropertyRelative("_soundEffect").objectReferenceValue = null;
            ApplyChange(serialized, "插入台词");
            return id;
        }

        public static bool RemoveLine(DialogueConversation conversation, string id)
        {
            using var serialized = new SerializedObject(conversation);
            var lines = serialized.FindProperty("_lines");
            int index = FindElementIndex(lines, id);
            if (index < 0)
            {
                return false;
            }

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
            {
                return false;
            }

            lines.MoveArrayElement(index, targetIndex);
            ApplyChange(serialized, "移动台词");
            return true;
        }

        public static bool RemoveCharacter(DialogueDatabase database, DialogueCharacter character)
        {
            if (character == null || IsCharacterUsed(database, character))
            {
                return false;
            }

            using var serialized = new SerializedObject(database);
            var characters = serialized.FindProperty("_characters");
            for (int i = 0; i < characters.arraySize; i++)
            {
                var slot = characters.GetArrayElementAtIndex(i);
                if (slot.objectReferenceValue == character)
                {
                    slot.objectReferenceValue = null;
                    characters.DeleteArrayElementAtIndex(i);
                    ApplyChange(serialized, "从对话库移除角色");
                    return true;
                }
            }

            return false;
        }

        private static T CreateContentAsset<T>(DialogueDatabase database, string fileName, string nameProperty,
            string displayName) where T : ScriptableObject
        {
            string databasePath = AssetDatabase.GetAssetPath(database);
            string parentFolder = GetFolder(databasePath);
            if (string.IsNullOrEmpty(parentFolder))
            {
                throw new InvalidOperationException("请先保存对话库，再添加角色或会话。");
            }

            string folderName = $"{Path.GetFileNameWithoutExtension(databasePath)} Data";
            string folder = $"{parentFolder}/{folderName}";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                string folderGuid = AssetDatabase.CreateFolder(parentFolder, folderName);
                folder = AssetDatabase.GUIDToAssetPath(folderGuid);
                if (string.IsNullOrEmpty(folder))
                {
                    throw new IOException("无法创建对话内容文件夹。");
                }
            }

            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                fileName = fileName.Replace(invalid, '_');
            }

            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}.asset");
            T asset = ScriptableObject.CreateInstance<T>();
            using (var serialized = new SerializedObject(asset))
            {
                serialized.FindProperty("_id").stringValue = NewId();
                serialized.FindProperty(nameProperty).stringValue = displayName;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            // Keep content assets when undo removes an entry or character from the database.
            SaveNewAsset(asset, path);
            return asset;
        }

        private static void SaveNewAsset(ScriptableObject asset, string path)
        {
            AssetDatabase.CreateAsset(asset, path);
            if (!AssetDatabase.Contains(asset))
            {
                UnityEngine.Object.DestroyImmediate(asset);
                throw new IOException($"无法创建资产 {path}。");
            }
        }

        private static bool IsCharacterUsed(DialogueDatabase database, DialogueCharacter character)
        {
            foreach (var entry in database.Entries)
            {
                if (entry.Owner == character || entry.AffinityCharacter == character)
                {
                    return true;
                }

                if (entry.Conversation == null)
                {
                    continue;
                }

                foreach (var line in entry.Conversation.Lines)
                {
                    if (line.Speaker == character || line.FacingTarget == character)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string FindFirstEntryId(DialogueDatabase database, DialogueCharacter owner)
        {
            foreach (var entry in database.Entries)
            {
                if (entry.Category == DialogueCategory.First && entry.Owner == owner)
                {
                    return entry.Id;
                }
            }

            return "";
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
                {
                    return i;
                }
            }

            return -1;
        }

        private static void ApplyChange(SerializedObject serialized, string undoName)
        {
            Undo.SetCurrentGroupName(undoName);
            serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(serialized.targetObject);
        }

        private static bool AssetPathIsOccupied(string path)
        {
            return AssetDatabase.AssetPathExists(path) || File.Exists(path) || Directory.Exists(path);
        }

        private static string GetFolder(string path)
        {
            return Path.GetDirectoryName(path)?.Replace('\\', '/');
        }

        private static string NormalizeName(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }
    }
}
