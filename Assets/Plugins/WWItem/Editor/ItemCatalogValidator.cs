using System;
using System.Collections.Generic;

namespace WWItem.Editor
{
    internal static class ItemCatalogValidator
    {
        internal static List<(int Index, string Message)> Inspect(ItemCatalog catalog)
        {
            var issues = new List<(int Index, string Message)>();
            var indicesById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var payloadIssues = new List<string>();

            for (int i = 0; i < catalog.Items.Count; i++)
            {
                var item = catalog.Items[i];
                if (item == null)
                {
                    issues.Add((i, "物品记录为空。"));
                    continue;
                }

                if (!ItemDefinition.IsValidId(item.Id))
                    issues.Add((i, "物品 ID 只能使用英文字母、数字、点、下划线或连字符。"));
                else if (!indicesById.TryAdd(item.Id, i))
                    issues.Add((i, $"物品 ID「{item.Id}」与第 {indicesById[item.Id] + 1} 项重复。"));

                if (string.IsNullOrWhiteSpace(item.DisplayName))
                    issues.Add((i, "请输入显示名称。"));

                var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (item.Tags != null)
                {
                    foreach (string tag in item.Tags)
                    {
                        if (string.IsNullOrWhiteSpace(tag))
                            issues.Add((i, "标签不能为空。"));
                        else if (!tags.Add(tag.Trim()))
                            issues.Add((i, $"标签「{tag}」重复。"));
                    }
                }

                payloadIssues.Clear();
                item.Payload?.CollectValidationIssues(payloadIssues);
                foreach (string issue in payloadIssues)
                    issues.Add((i, issue));
            }

            if (UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(catalog))
                issues.Add((-1, "物品库包含无法加载的扩展类型，请恢复对应脚本后重新校验。"));

            return issues;
        }
    }
}
