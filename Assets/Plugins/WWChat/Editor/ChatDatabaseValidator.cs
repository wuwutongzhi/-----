using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace WWChat.Editor
{
    public sealed class ChatValidationIssue
    {
        public string Message { get; }
        public MessageType Severity { get; }
        public ChatChannel Channel { get; }
        public ChatThread Thread { get; }
        public ChatReaction Reaction { get; }
        public string BlockId { get; }

        public ChatValidationIssue(
            string message,
            MessageType severity = MessageType.Warning,
            ChatChannel channel = null,
            ChatThread thread = null,
            ChatReaction reaction = null,
            string blockId = null)
        {
            Message = message;
            Severity = severity;
            Channel = channel;
            Thread = thread;
            Reaction = reaction;
            BlockId = blockId;
        }
    }

    public static class ChatDatabaseValidator
    {
        public static List<ChatValidationIssue> Validate(ChatDatabase db)
        {
            var issues = new List<ChatValidationIssue>();
            if (!db) return issues;

            ChatExternalKeyRegistry.Refresh();
            var knownEvents = ChatExternalKeyRegistry.GetKnownEventKeySet();
            var knownAudio = ChatExternalKeyRegistry.GetKnownAudioCueKeySet();
            var knownAttachments = ChatExternalKeyRegistry.GetKnownAttachmentKeySet();

            if (db.PlayerContact == null)
                issues.Add(new ChatValidationIssue("未标记任何「玩家本人 (IsPlayer)」联系人，玩家发送的消息将没有发送者信息。", MessageType.Warning));

            var accountNumbers = new HashSet<string>();
            foreach (var contact in db.Contacts)
            {
                if (!contact || contact.IsPlayer || string.IsNullOrEmpty(contact.AccountNumber))
                    continue;
                if (contact.AccountNumber.Any(c => c < '0' || c > '9'))
                    issues.Add(new ChatValidationIssue($"联系人「{contact.DisplayName}」的账号号码只能包含数字。", MessageType.Error));
                else if (!accountNumbers.Add(contact.AccountNumber))
                    issues.Add(new ChatValidationIssue($"账号号码「{contact.AccountNumber}」重复。", MessageType.Error));
            }

            foreach (var ch in db.Channels)
            {
                if (!ch) continue;
                if (ch.Kind == ChatChannelKind.Direct && !ch.PrimaryContact)
                    issues.Add(new ChatValidationIssue($"私聊频道「{ch.DisplayTitle}」未绑定对方联系人。", MessageType.Error, ch));
                if (ch.Kind == ChatChannelKind.Group && ch.Members.Count < 2)
                    issues.Add(new ChatValidationIssue($"群聊「{ch.DisplayTitle}」成员少于 2 人。", MessageType.Warning, ch));
            }

            foreach (var thread in db.Threads)
            {
                if (!thread) continue;
                if (!thread.Channel)
                    issues.Add(new ChatValidationIssue($"剧情「{thread.Title}」未绑定所属频道。", MessageType.Error, null, thread));
                if (thread.Blocks.Count == 0)
                    issues.Add(new ChatValidationIssue($"剧情「{thread.Title}」没有任何对话块。", MessageType.Error, thread.Channel, thread));
                if (!string.IsNullOrWhiteSpace(thread.TriggerEventKey) && knownEvents.Count > 0 && !knownEvents.Contains(thread.TriggerEventKey.Trim()))
                    issues.Add(new ChatValidationIssue($"剧情「{thread.Title}」的触发事件键「{thread.TriggerEventKey}」未在外部事件 Provider 中注册。", MessageType.Warning, thread.Channel, thread));

                var blockIds = new HashSet<string>(thread.Blocks.Where(b => b != null).Select(b => b.Id));
                foreach (var block in thread.Blocks)
                {
                    if (block == null) continue;
                    ValidateMessages($"剧情「{thread.Title} / {block.Title}」", block.Messages, knownAudio, knownAttachments, issues, thread.Channel, thread, null, block.Id);

                    if (block.EndingKind == ChatBlockEndingKind.JumpToBlock && !blockIds.Contains(block.NextBlockId))
                        issues.Add(new ChatValidationIssue($"剧情「{thread.Title} / {block.Title}」跳转的目标块不存在。", MessageType.Error, thread.Channel, thread, null, block.Id));

                    if (block.EndingKind == ChatBlockEndingKind.JumpToThread && db.FindThreadById(block.NextThreadId) == null)
                        issues.Add(new ChatValidationIssue($"剧情「{thread.Title} / {block.Title}」跳转的下一剧情不存在。", MessageType.Warning, thread.Channel, thread, null, block.Id));

                    if (block.EndingKind == ChatBlockEndingKind.WaitForChoice)
                    {
                        if (block.Choices.Count == 0)
                            issues.Add(new ChatValidationIssue($"剧情「{thread.Title} / {block.Title}」等待文字选项，但列表为空。", MessageType.Warning, thread.Channel, thread, null, block.Id));
                        foreach (var c in block.Choices)
                        {
                            if (c == null) continue;
                            if (string.IsNullOrWhiteSpace(c.ButtonLabel))
                                issues.Add(new ChatValidationIssue($"剧情「{thread.Title} / {block.Title}」存在空白选项按钮。", MessageType.Warning, thread.Channel, thread, null, block.Id));
                            if (!string.IsNullOrEmpty(c.TargetBlockId) && !blockIds.Contains(c.TargetBlockId))
                                issues.Add(new ChatValidationIssue($"选项「{c.ButtonLabel}」指向的分支块不存在。", MessageType.Error, thread.Channel, thread, null, block.Id));
                        }
                    }

                    if (block.EndingKind == ChatBlockEndingKind.WaitForStamp)
                    {
                        if (block.StampRoutes.Count == 0)
                            issues.Add(new ChatValidationIssue($"剧情「{thread.Title} / {block.Title}」等待表情回复，但没有配置任何路由分支。", MessageType.Warning, thread.Channel, thread, null, block.Id));
                        foreach (var r in block.StampRoutes)
                        {
                            if (r == null) continue;
                            if (r.MatchMode == ChatStampMatchMode.SpecificStamp && !r.Stamp)
                                issues.Add(new ChatValidationIssue($"表情路由「{r.Label}」未指定目标贴纸。", MessageType.Warning, thread.Channel, thread, null, block.Id));
                            if (!string.IsNullOrEmpty(r.TargetBlockId) && !blockIds.Contains(r.TargetBlockId))
                                issues.Add(new ChatValidationIssue($"表情路由「{r.Label}」指向的分支块不存在。", MessageType.Error, thread.Channel, thread, null, block.Id));
                        }
                    }

                    if (block.TimeoutSeconds > 0f && !string.IsNullOrEmpty(block.TimeoutBlockId) && !blockIds.Contains(block.TimeoutBlockId))
                        issues.Add(new ChatValidationIssue($"剧情「{thread.Title} / {block.Title}」超时跳转的目标块不存在。", MessageType.Error, thread.Channel, thread, null, block.Id));
                }
            }

            foreach (var r in db.Reactions)
            {
                if (!r) continue;
                if (!r.Channel)
                    issues.Add(new ChatValidationIssue($"表情反应「{r.Title}」未绑定频道。", MessageType.Error, null, null, r));
                if (r.MatchMode == ChatStampMatchMode.SpecificStamp && !r.Stamp)
                    issues.Add(new ChatValidationIssue($"表情反应「{r.Title}」模式为指定贴纸，但未选贴纸。", MessageType.Warning, r.Channel, null, r));
                if (r.Replies.Count == 0 && string.IsNullOrWhiteSpace(r.TriggerThreadId))
                    issues.Add(new ChatValidationIssue($"表情反应「{r.Title}」既没有回复气泡，也没串联任何剧情。", MessageType.Warning, r.Channel, null, r));
                ValidateMessages($"表情反应「{r.Title}」", r.Replies, knownAudio, knownAttachments, issues, r.Channel, null, r, null);
            }

            return issues;
        }

        private static void ValidateMessages(
            string prefix,
            IReadOnlyList<ChatMessageNode> messages,
            HashSet<string> knownAudio,
            HashSet<string> knownAttachments,
            List<ChatValidationIssue> issues,
            ChatChannel channel,
            ChatThread thread,
            ChatReaction reaction,
            string blockId)
        {
            if (messages == null) return;
            for (int i = 0; i < messages.Count; i++)
            {
                var m = messages[i];
                if (m == null) continue;
                if (m.Kind == ChatMessageKind.Text && string.IsNullOrWhiteSpace(m.Text))
                    issues.Add(new ChatValidationIssue($"{prefix} 第 {i + 1} 条文字气泡为空。", MessageType.Warning, channel, thread, reaction, blockId));
                if (m.Kind == ChatMessageKind.Stamp && !m.Stamp)
                    issues.Add(new ChatValidationIssue($"{prefix} 第 {i + 1} 条为贴纸消息，但未选择贴纸。", MessageType.Warning, channel, thread, reaction, blockId));
                if (m.Kind == ChatMessageKind.Image && !m.Image)
                    issues.Add(new ChatValidationIssue($"{prefix} 第 {i + 1} 条为图片消息，但未选择图片。", MessageType.Warning, channel, thread, reaction, blockId));
                if (m.Kind == ChatMessageKind.Attachment)
                {
                    if (m.Attachment == null || m.Attachment.IsEmpty)
                        issues.Add(new ChatValidationIssue($"{prefix} 第 {i + 1} 条为附件消息，但未填写附件键或标题。", MessageType.Warning, channel, thread, reaction, blockId));
                    else if (!string.IsNullOrWhiteSpace(m.Attachment.Key) && knownAttachments.Count > 0 && !knownAttachments.Contains(m.Attachment.Key.Trim()))
                        issues.Add(new ChatValidationIssue($"{prefix} 第 {i + 1} 条附件键「{m.Attachment.Key}」未在外部 Provider 中注册。", MessageType.Warning, channel, thread, reaction, blockId));
                }
                if (!string.IsNullOrWhiteSpace(m.SoundCueId) && knownAudio.Count > 0 && !knownAudio.Contains(m.SoundCueId.Trim()))
                    issues.Add(new ChatValidationIssue($"{prefix} 第 {i + 1} 条提示音 CueId「{m.SoundCueId}」未在外部音频 Provider 中注册。", MessageType.Warning, channel, thread, reaction, blockId));
            }
        }
    }
}
