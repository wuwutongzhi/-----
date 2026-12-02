using System;
using System.Collections.Generic;
using UnityEditor;

namespace WWEvent.Editor
{
    public sealed class EventValidationIssue
    {
        public string Message { get; }
        public MessageType Severity { get; }
        public string Key { get; }

        public EventValidationIssue(string message, MessageType severity = MessageType.Warning, string key = null)
        {
            Message = message;
            Severity = severity;
            Key = key ?? string.Empty;
        }
    }

    public static class EventCatalogValidator
    {
        public static List<EventValidationIssue> Validate(
            EventCatalog catalog,
            IReadOnlyList<EventReferenceUsage> externalUsages = null)
        {
            var issues = new List<EventValidationIssue>();
            if (catalog == null)
                return issues;

            var registered = new Dictionary<string, EventDefinition>(StringComparer.OrdinalIgnoreCase);
            var events = catalog.Events;
            for (int i = 0; i < events.Count; i++)
            {
                var def = events[i];
                if (def == null)
                {
                    issues.Add(new EventValidationIssue($"第 {i + 1} 条事件定义为空。", MessageType.Error));
                    continue;
                }

                string key = def.Key?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(key))
                {
                    issues.Add(new EventValidationIssue($"事件「{def.DisplayName}」缺少 Key（第 {i + 1} 项）。", MessageType.Error));
                    continue;
                }

                if (!registered.TryAdd(key, def))
                {
                    issues.Add(new EventValidationIssue($"存在重复的事件 Key：「{key}」。", MessageType.Error, key));
                    continue;
                }

                if (HasWhitespaceOrUppercase(key))
                {
                    issues.Add(new EventValidationIssue(
                        $"Key「{key}」包含空格或大写字母，建议使用 lowercase.dot 命名规范。",
                        MessageType.Warning,
                        key));
                }
            }

            ValidateReactionRules(catalog, registered, issues);
            ValidateCrossReferences(registered, externalUsages ?? EventReferenceRegistry.AllUsages, issues);
            return issues;
        }

        private static bool HasWhitespaceOrUppercase(string key)
        {
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (char.IsWhiteSpace(c) || char.IsUpper(c))
                    return true;
            }
            return false;
        }

        private static void ValidateReactionRules(
            EventCatalog catalog,
            Dictionary<string, EventDefinition> registered,
            List<EventValidationIssue> issues)
        {
            var rules = catalog.ReactionRules;
            if (rules == null || rules.Count == 0)
                return;

            var adjacency = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (rule == null)
                    continue;

                string label = string.IsNullOrWhiteSpace(rule.Id) ? $"规则 #{i + 1}" : $"规则「{rule.Id}」";
                string src = rule.WhenSignalKey?.Trim() ?? string.Empty;
                string dst = rule.EmitSignalKey?.Trim() ?? string.Empty;

                if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(dst))
                {
                    issues.Add(new EventValidationIssue($"{label} 的触发源或转发目标 Key 为空。", MessageType.Error, src));
                    continue;
                }

                if (!registered.ContainsKey(src))
                    issues.Add(new EventValidationIssue($"{label} 的触发源「{src}」未在事件目录中登记。", MessageType.Warning, src));
                if (!registered.ContainsKey(dst))
                    issues.Add(new EventValidationIssue($"{label} 的转发目标「{dst}」未在事件目录中登记。", MessageType.Warning, dst));

                if (!rule.Enabled)
                    continue;

                if (!adjacency.TryGetValue(src, out var next))
                {
                    next = new List<string>();
                    adjacency[src] = next;
                }
                next.Add(dst);
            }

            // Detect reaction rule cycles via DFS.
            var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // 0=unvisited, 1=visiting, 2=done
            foreach (var node in adjacency.Keys)
            {
                if (HasCycle(node, adjacency, state, out string cycleKey))
                {
                    issues.Add(new EventValidationIssue(
                        $"联动规则存在闭环引用（起点/环路节点：「{cycleKey}」），运行时会在第 {EventBus.MaxHopDepth} 跳强制截断。",
                        MessageType.Error,
                        cycleKey));
                    break;
                }
            }
        }

        private static bool HasCycle(
            string node,
            Dictionary<string, List<string>> adjacency,
            Dictionary<string, int> state,
            out string cycleKey)
        {
            cycleKey = node;
            if (state.TryGetValue(node, out int s))
            {
                if (s == 1)
                    return true;
                if (s == 2)
                    return false;
            }

            state[node] = 1;
            if (adjacency.TryGetValue(node, out var neighbors))
            {
                for (int i = 0; i < neighbors.Count; i++)
                {
                    if (HasCycle(neighbors[i], adjacency, state, out cycleKey))
                        return true;
                }
            }

            state[node] = 2;
            return false;
        }

        private static void ValidateCrossReferences(
            Dictionary<string, EventDefinition> registered,
            IReadOnlyList<EventReferenceUsage> usages,
            List<EventValidationIssue> issues)
        {
            if (usages == null)
                return;

            var emitters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var listeners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unknownWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < usages.Count; i++)
            {
                var usage = usages[i];
                if (usage == null || string.IsNullOrWhiteSpace(usage.Key))
                    continue;

                string key = usage.Key.Trim();
                if (usage.Direction == EventReferenceDirection.Emit)
                    emitters.Add(key);
                else if (usage.Direction == EventReferenceDirection.Listen)
                    listeners.Add(key);

                if (!registered.ContainsKey(key) && unknownWarned.Add(key))
                {
                    issues.Add(new EventValidationIssue(
                        $"「{usage.SystemName} / {usage.AssetName}」引用了未在 EventCatalog 登记的 Key：「{key}」（{usage.Detail}）。",
                        MessageType.Warning,
                        key));
                }
            }

            foreach (var pair in registered)
            {
                var def = pair.Value;
                if (def.Kind != EventKind.Event && def.Kind != EventKind.Signal)
                    continue;

                bool hasEmit = emitters.Contains(pair.Key);
                bool hasListen = listeners.Contains(pair.Key);

                if (hasListen && !hasEmit)
                {
                    issues.Add(new EventValidationIssue(
                        $"「{pair.Key}」存在监听者但未检测到发送者（可能无法自动触发）。",
                        MessageType.Warning,
                        pair.Key));
                }
                else if (hasEmit && !hasListen)
                {
                    issues.Add(new EventValidationIssue(
                        $"「{pair.Key}」已发出但当前配置中没有跨插件监听者。",
                        MessageType.Info,
                        pair.Key));
                }
            }
        }
    }
}
