using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WWDialogue.Editor
{
    internal static class DialogueDatabaseValidator
    {
        public static List<string> Validate(DialogueDatabase database)
        {
            var issues = new List<string>();
            var characters = new HashSet<DialogueCharacter>();
            var characterIds = new HashSet<string>();
            foreach (var character in database.Characters)
            {
                if (!character)
                {
                    issues.Add("角色列表有空项或丢失引用。");
                    continue;
                }

                characters.Add(character);
                CheckId(character.Id, $"角色「{character.DisplayName}」", characterIds, issues);
            }

            var entries = new Dictionary<string, DialogueEntry>();
            foreach (var entry in database.Entries)
            {
                if (entry != null && !string.IsNullOrWhiteSpace(entry.Id))
                    entries.TryAdd(entry.Id, entry);
            }

            var entryIds = new HashSet<string>();
            var conversationIds = new HashSet<string>();
            var checkedConversations = new HashSet<DialogueConversation>();
            var lineIds = new HashSet<string>();
            using var serializedDatabase = new SerializedObject(database);
            var entryData = serializedDatabase.FindProperty("_entries");

            for (int index = 0; index < database.Entries.Count; index++)
            {
                var entry = database.Entries[index];
                if (entry == null)
                {
                    issues.Add($"第 {index + 1} 个入口为空。");
                    continue;
                }

                string label = $"入口「{EntryLabel(entry)}」";
                var data = entryData.GetArrayElementAtIndex(index);
                CheckId(entry.Id, label, entryIds, issues);
                CheckCharacter(entry.Owner, data.FindPropertyRelative("_owner"), label + "的所属角色", characters, issues);
                CheckCharacter(entry.AffinityCharacter, data.FindPropertyRelative("_affinityCharacter"), label + "的好感度对象", characters, issues);
                ValidateEntry(entry, label, entries, issues);

                var conversation = entry.Conversation;
                if (!conversation)
                    issues.Add(label + "缺少会话。");
                else if (checkedConversations.Add(conversation))
                    ValidateConversation(conversation, characters, conversationIds, lineIds, issues);
            }

            CheckCycles(entries, issues);
            return issues;
        }

        internal static string EntryLabel(DialogueEntry entry)
        {
            string owner = entry.Owner ? entry.Owner.DisplayName : "公共剧情";
            string conversation = entry.Conversation ? entry.Conversation.Title : "无会话";
            return $"{owner} / {conversation}";
        }

        private static void ValidateEntry(DialogueEntry entry, string label, Dictionary<string, DialogueEntry> entries, List<string> issues)
        {
            if ((entry.Triggers & DialogueTrigger.Event) != 0 && string.IsNullOrWhiteSpace(entry.TriggerEventKey))
                issues.Add(label + "勾选了事件触发，但缺少触发事件键。");
            if (entry.Category == DialogueCategory.AfterEvent && string.IsNullOrWhiteSpace(entry.RequiredEventKey))
                issues.Add(label + "缺少前置事件键。");
            if (entry.Category == DialogueCategory.Daily && entry.Weight <= 0)
                issues.Add(label + "的日常权重需要大于 0。");
            if (entry.PlayLimit < 0)
                issues.Add(label + "的完成次数上限不能小于 0。");

            entries.TryGetValue(entry.RequiredCompletedEntryId ?? string.Empty, out var prerequisite);
            if (!string.IsNullOrWhiteSpace(entry.RequiredCompletedEntryId) && prerequisite == null)
                issues.Add(label + "的前置入口不存在。");
            if (entry.Category == DialogueCategory.Second && (prerequisite == null ||
                prerequisite.Category != DialogueCategory.First || prerequisite.Owner != entry.Owner))
            {
                issues.Add(label + "需要把同一角色的首次对话设为前置入口。");
            }
        }

        private static void ValidateConversation(DialogueConversation conversation, HashSet<DialogueCharacter> characters,
            HashSet<string> conversationIds, HashSet<string> lineIds, List<string> issues)
        {
            string label = $"会话「{conversation.Title}」";
            CheckId(conversation.Id, label, conversationIds, issues);
            if (conversation.Lines.Count == 0)
                issues.Add(label + "没有台词。");

            using var serialized = new SerializedObject(conversation);
            var lineData = serialized.FindProperty("_lines");
            for (int index = 0; index < conversation.Lines.Count; index++)
            {
                var line = conversation.Lines[index];
                string lineLabel = $"{label}第 {index + 1} 句";
                if (line == null)
                {
                    issues.Add(lineLabel + "为空。");
                    continue;
                }

                var data = lineData.GetArrayElementAtIndex(index);
                CheckId(line.Id, lineLabel, lineIds, issues);
                if (string.IsNullOrWhiteSpace(line.Text))
                    issues.Add(lineLabel + "没有正文。");
                CheckCharacter(line.Speaker, data.FindPropertyRelative("_speaker"), lineLabel + "的说话人", characters, issues);
                if (line.FacingMode == DialogueFacingMode.Character && (!line.FacingTarget || !characters.Contains(line.FacingTarget)))
                    issues.Add(lineLabel + "缺少库内的朝向目标。");
            }
        }

        private static void CheckCycles(Dictionary<string, DialogueEntry> entries, List<string> issues)
        {
            var checkedIds = new HashSet<string>();
            var path = new HashSet<string>();
            foreach (string start in entries.Keys)
            {
                path.Clear();
                string id = start;
                while (!string.IsNullOrEmpty(id) && !checkedIds.Contains(id) && entries.TryGetValue(id, out var entry))
                {
                    if (!path.Add(id))
                    {
                        issues.Add($"入口「{EntryLabel(entry)}」参与了一个前置入口循环。");
                        break;
                    }
                    id = entry.RequiredCompletedEntryId;
                }
                checkedIds.UnionWith(path);
            }
        }

        private static void CheckId(string id, string label, HashSet<string> ids, List<string> issues)
        {
            if (string.IsNullOrWhiteSpace(id))
                issues.Add(label + "缺少稳定 ID。");
            else if (!ids.Add(id))
                issues.Add(label + $"与其他数据使用了同一个 ID（{id}）。");
        }

        private static void CheckCharacter(DialogueCharacter character, SerializedProperty property, string label,
            HashSet<DialogueCharacter> characters, List<string> issues)
        {
            if ((!character && property.objectReferenceInstanceIDValue != 0) || (character && !characters.Contains(character)))
                issues.Add(label + "引用丢失或不在本库中。");
        }
    }
}
