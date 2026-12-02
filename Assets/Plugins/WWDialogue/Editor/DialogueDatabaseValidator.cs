using System.Collections.Generic;
using UnityEditor;

namespace WWDialogue.Editor
{
    public sealed class DialogueValidationIssue
    {
        public string Message { get; }
        public MessageType Severity { get; }
        public DialogueCharacter Character { get; }
        public string EntryId { get; }
        public string LineId { get; }

        public DialogueValidationIssue(
            string message,
            MessageType severity = MessageType.Warning,
            DialogueCharacter character = null,
            string entryId = null,
            string lineId = null)
        {
            Message = message;
            Severity = severity;
            Character = character;
            EntryId = entryId;
            LineId = lineId;
        }
    }

    public static class DialogueDatabaseValidator
    {
        public static List<DialogueValidationIssue> Validate(DialogueDatabase database)
        {
            var issues = new List<DialogueValidationIssue>();
            if (!database)
                return issues;

            DialogueExternalKeyRegistry.Refresh();
            var knownEvents = DialogueExternalKeyRegistry.GetKnownEventKeySet();
            var knownFlags = DialogueExternalKeyRegistry.GetKnownFlagKeySet();
            var knownSignals = DialogueExternalKeyRegistry.GetKnownSignalKeySet();
            var knownAudioCues = DialogueExternalKeyRegistry.GetKnownAudioCueKeySet();

            var characters = new HashSet<DialogueCharacter>();
            var characterIds = new HashSet<string>();
            foreach (var character in database.Characters)
            {
                if (!character)
                {
                    issues.Add(new DialogueValidationIssue("角色列表存在空项或丢失引用。", MessageType.Error));
                    continue;
                }

                characters.Add(character);
                CheckId(character.Id, $"角色「{character.DisplayName}」", characterIds, issues, character, null, null);
            }

            var entriesById = new Dictionary<string, DialogueEntry>();
            foreach (var entry in database.Entries)
            {
                if (entry != null && !string.IsNullOrWhiteSpace(entry.Id))
                    entriesById.TryAdd(entry.Id, entry);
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
                    issues.Add(new DialogueValidationIssue($"第 {index + 1} 个入口为空。", MessageType.Error));
                    continue;
                }

                string label = $"入口「{EntryLabel(entry)}」";
                var data = entryData.GetArrayElementAtIndex(index);
                CheckId(entry.Id, label, entryIds, issues, entry.Owner, entry.Id, null);
                CheckCharacter(entry.Owner, data.FindPropertyRelative("_owner"), label + "的所属角色", characters, issues, entry.Owner, entry.Id, null);
                ValidateEntry(entry, label, characters, entriesById, knownEvents, knownFlags, issues);

                var conversation = entry.Conversation;
                if (!conversation)
                {
                    issues.Add(new DialogueValidationIssue(label + "缺少会话。", MessageType.Error, entry.Owner, entry.Id));
                }
                else if (checkedConversations.Add(conversation))
                {
                    ValidateConversation(entry, conversation, characters, conversationIds, lineIds, knownSignals, knownAudioCues, issues);
                }
            }

            CheckConditionCycles(entriesById, issues);
            return issues;
        }

        internal static string EntryLabel(DialogueEntry entry)
        {
            string owner = entry.Owner ? entry.Owner.DisplayName : "公共/全局";
            string conversation = entry.Conversation ? entry.Conversation.Title : "无会话";
            return $"{owner} / [{entry.GroupTag}] {conversation}";
        }

        private static void ValidateEntry(
            DialogueEntry entry,
            string label,
            HashSet<DialogueCharacter> characters,
            Dictionary<string, DialogueEntry> entriesById,
            HashSet<string> knownEvents,
            HashSet<string> knownFlags,
            List<DialogueValidationIssue> issues)
        {
            if ((entry.Triggers & DialogueTrigger.Event) != 0)
            {
                if (string.IsNullOrWhiteSpace(entry.TriggerEventKey))
                    issues.Add(new DialogueValidationIssue(label + "勾选了事件触发，但缺少触发事件键。", MessageType.Warning, entry.Owner, entry.Id));
                else if (knownEvents.Count > 0 && !knownEvents.Contains(entry.TriggerEventKey.Trim()))
                    issues.Add(new DialogueValidationIssue(label + $"的触发事件键「{entry.TriggerEventKey}」未在外部事件 Provider 中注册。", MessageType.Warning, entry.Owner, entry.Id));
            }

            if (entry.Weight <= 0)
                issues.Add(new DialogueValidationIssue(label + "的权重 <= 0，永远不会被选中。", MessageType.Warning, entry.Owner, entry.Id));

            if (entry.PlayLimit < 0)
                issues.Add(new DialogueValidationIssue(label + "的播放次数上限不能小于 0。", MessageType.Warning, entry.Owner, entry.Id));

            if (entry.Conditions == null)
                return;

            for (int i = 0; i < entry.Conditions.Count; i++)
            {
                var cond = entry.Conditions[i];
                if (cond == null) continue;
                string condLabel = $"{label}的条件 #{i + 1}";

                switch (cond.Kind)
                {
                    case DialogueConditionKind.EventCompleted:
                    case DialogueConditionKind.EventNotCompleted:
                        if (string.IsNullOrWhiteSpace(cond.Key))
                            issues.Add(new DialogueValidationIssue(condLabel + "缺少事件键。", MessageType.Warning, entry.Owner, entry.Id));
                        else if (knownEvents.Count > 0 && !knownEvents.Contains(cond.Key.Trim()))
                            issues.Add(new DialogueValidationIssue(condLabel + $"引用的事件键「{cond.Key}」未在外部事件 Provider 中注册。", MessageType.Warning, entry.Owner, entry.Id));
                        break;

                    case DialogueConditionKind.EntryCompleted:
                    case DialogueConditionKind.EntryNotCompleted:
                        if (string.IsNullOrWhiteSpace(cond.Key) || !entriesById.ContainsKey(cond.Key))
                            issues.Add(new DialogueValidationIssue(condLabel + "指向的前置入口不存在。", MessageType.Warning, entry.Owner, entry.Id));
                        else if (cond.Key == entry.Id)
                            issues.Add(new DialogueValidationIssue(condLabel + "不能指向自身。", MessageType.Error, entry.Owner, entry.Id));
                        break;

                    case DialogueConditionKind.AffinityAtLeast:
                    case DialogueConditionKind.AffinityAtMost:
                        if (!cond.Character || !characters.Contains(cond.Character))
                            issues.Add(new DialogueValidationIssue(condLabel + "缺少有效的好感度对象。", MessageType.Warning, entry.Owner, entry.Id));
                        break;

                    case DialogueConditionKind.CustomFlag:
                        if (string.IsNullOrWhiteSpace(cond.Key))
                            issues.Add(new DialogueValidationIssue(condLabel + "缺少状态键名（例如 outfit / time）。", MessageType.Warning, entry.Owner, entry.Id));
                        else if (knownFlags.Count > 0 && !knownFlags.Contains(cond.Key.Trim()))
                            issues.Add(new DialogueValidationIssue(condLabel + $"引用的状态键「{cond.Key}」未在外部状态 Provider 中注册。", MessageType.Warning, entry.Owner, entry.Id));
                        break;
                }
            }
        }

        private static void ValidateConversation(
            DialogueEntry entry,
            DialogueConversation conversation,
            HashSet<DialogueCharacter> characters,
            HashSet<string> conversationIds,
            HashSet<string> lineIds,
            HashSet<string> knownSignals,
            HashSet<string> knownAudioCues,
            List<DialogueValidationIssue> issues)
        {
            string label = $"会话「{conversation.Title}」";
            CheckId(conversation.Id, label, conversationIds, issues, entry.Owner, entry.Id, null);
            if (conversation.DefaultStyle == DialoguePresentationStyle.Custom && string.IsNullOrWhiteSpace(conversation.CustomStyleKey))
                issues.Add(new DialogueValidationIssue(label + "默认形式为自定义，但未填写 CustomStyleKey。", MessageType.Warning, entry.Owner, entry.Id));

            if (conversation.Lines.Count == 0)
                issues.Add(new DialogueValidationIssue(label + "没有任何台词。", MessageType.Warning, entry.Owner, entry.Id));

            using var serialized = new SerializedObject(conversation);
            var lineData = serialized.FindProperty("_lines");
            for (int index = 0; index < conversation.Lines.Count; index++)
            {
                var line = conversation.Lines[index];
                string lineLabel = $"{label}第 {index + 1} 句";
                if (line == null)
                {
                    issues.Add(new DialogueValidationIssue(lineLabel + "为空。", MessageType.Error, entry.Owner, entry.Id));
                    continue;
                }

                var data = lineData.GetArrayElementAtIndex(index);
                CheckId(line.Id, lineLabel, lineIds, issues, entry.Owner, entry.Id, line.Id);
                if (string.IsNullOrWhiteSpace(line.Text))
                    issues.Add(new DialogueValidationIssue(lineLabel + "正文为空。", MessageType.Warning, entry.Owner, entry.Id, line.Id));

                CheckCharacter(line.Speaker, data.FindPropertyRelative("_speaker"), lineLabel + "的说话人", characters, issues, entry.Owner, entry.Id, line.Id);

                if (line.PresentationOverride == DialoguePresentationStyle.Custom && string.IsNullOrWhiteSpace(line.CustomStyleKey))
                    issues.Add(new DialogueValidationIssue(lineLabel + "覆盖形式为自定义，但未填写 CustomStyleKey。", MessageType.Warning, entry.Owner, entry.Id, line.Id));

                if (!line.Speaker)
                {
                    if (line.HasStaging)
                        issues.Add(new DialogueValidationIssue(lineLabel + "为旁白，但仍配置了表情/动作/朝向（运行时将被忽略）。", MessageType.Info, entry.Owner, entry.Id, line.Id));
                }
                else
                {
                    if (line.FacingMode == DialogueFacingMode.Character && (!line.FacingTarget || !characters.Contains(line.FacingTarget)))
                        issues.Add(new DialogueValidationIssue(lineLabel + "缺少库内的朝向目标。", MessageType.Warning, entry.Owner, entry.Id, line.Id));

                    if (!string.IsNullOrWhiteSpace(line.ExpressionKey) && line.Speaker.Expressions.Count > 0 && !line.Speaker.HasExpressionKey(line.ExpressionKey))
                        issues.Add(new DialogueValidationIssue(lineLabel + $"的表情键「{line.ExpressionKey}」不在角色「{line.Speaker.DisplayName}」的预设列表中。", MessageType.Warning, entry.Owner, entry.Id, line.Id));

                    if (!string.IsNullOrWhiteSpace(line.ActionKey) && line.Speaker.Actions.Count > 0 && !line.Speaker.HasActionKey(line.ActionKey))
                        issues.Add(new DialogueValidationIssue(lineLabel + $"的动作键「{line.ActionKey}」不在角色「{line.Speaker.DisplayName}」的预设列表中。", MessageType.Warning, entry.Owner, entry.Id, line.Id));
                }

                if (!string.IsNullOrWhiteSpace(line.SignalKey) && knownSignals.Count > 0 && !knownSignals.Contains(line.SignalKey.Trim()))
                    issues.Add(new DialogueValidationIssue(lineLabel + $"的信号键「{line.SignalKey}」未在外部信号 Provider 中注册。", MessageType.Warning, entry.Owner, entry.Id, line.Id));

                if (!string.IsNullOrWhiteSpace(line.VoiceCueId) && knownAudioCues.Count > 0 && !knownAudioCues.Contains(line.VoiceCueId.Trim()))
                    issues.Add(new DialogueValidationIssue(lineLabel + $"的语音 CueId「{line.VoiceCueId}」未在外部音频 Provider 中注册。", MessageType.Warning, entry.Owner, entry.Id, line.Id));

                if (!string.IsNullOrWhiteSpace(line.SoundEffectCueId) && knownAudioCues.Count > 0 && !knownAudioCues.Contains(line.SoundEffectCueId.Trim()))
                    issues.Add(new DialogueValidationIssue(lineLabel + $"的音效 CueId「{line.SoundEffectCueId}」未在外部音频 Provider 中注册。", MessageType.Warning, entry.Owner, entry.Id, line.Id));
            }
        }

        private static void CheckConditionCycles(Dictionary<string, DialogueEntry> entries, List<DialogueValidationIssue> issues)
        {
            var visited = new HashSet<string>();
            var stack = new HashSet<string>();

            void Dfs(string id)
            {
                if (!entries.TryGetValue(id, out var entry) || entry.Conditions == null)
                    return;

                stack.Add(id);
                foreach (var cond in entry.Conditions)
                {
                    if (cond == null || cond.Kind != DialogueConditionKind.EntryCompleted || string.IsNullOrWhiteSpace(cond.Key))
                        continue;

                    if (stack.Contains(cond.Key))
                    {
                        issues.Add(new DialogueValidationIssue(
                            $"入口「{EntryLabel(entry)}」的前置完成条件形成循环依赖。",
                            MessageType.Error, entry.Owner, entry.Id));
                    }
                    else if (!visited.Contains(cond.Key))
                    {
                        Dfs(cond.Key);
                    }
                }
                stack.Remove(id);
                visited.Add(id);
            }

            foreach (string id in entries.Keys)
            {
                if (!visited.Contains(id))
                    Dfs(id);
            }
        }

        private static void CheckId(
            string id,
            string label,
            HashSet<string> ids,
            List<DialogueValidationIssue> issues,
            DialogueCharacter character,
            string entryId,
            string lineId)
        {
            if (string.IsNullOrWhiteSpace(id))
                issues.Add(new DialogueValidationIssue(label + "缺少稳定 ID。", MessageType.Error, character, entryId, lineId));
            else if (!ids.Add(id))
                issues.Add(new DialogueValidationIssue(label + $"与其他数据使用了同一个 ID（{id}）。", MessageType.Error, character, entryId, lineId));
        }

        private static void CheckCharacter(
            DialogueCharacter character,
            SerializedProperty property,
            string label,
            HashSet<DialogueCharacter> characters,
            List<DialogueValidationIssue> issues,
            DialogueCharacter owner,
            string entryId,
            string lineId)
        {
            if ((!character && property.objectReferenceInstanceIDValue != 0) || (character && !characters.Contains(character)))
                issues.Add(new DialogueValidationIssue(label + "引用丢失或不在本库中。", MessageType.Error, owner, entryId, lineId));
        }
    }
}
