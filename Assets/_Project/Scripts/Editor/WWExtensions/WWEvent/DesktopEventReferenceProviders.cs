using System.Collections.Generic;
using UnityEditor;
using WWChat;
using WWDialogue;
using WWEvent.Editor;
using WWItem;
using WWWeb;

namespace DesktopGame.Editor
{
    public sealed class DialogueEventReferenceProvider : IEventReferenceProvider
    {
        public int Order => 10;
        public string ProviderName => "WWDialogue Cross-References";

        public void CollectReferences(List<EventReferenceUsage> results)
        {
            var guids = AssetDatabase.FindAssets("t:DialogueDatabase");
            for (int i = 0; i < guids.Length; i++)
            {
                var db = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (db == null || db.Entries == null)
                    continue;

                foreach (var entry in db.Entries)
                {
                    if (entry == null)
                        continue;

                    if ((entry.Triggers & DialogueTrigger.Event) != 0 && !string.IsNullOrWhiteSpace(entry.TriggerEventKey))
                    {
                        results.Add(new EventReferenceUsage(
                            entry.TriggerEventKey,
                            EventReferenceDirection.Listen,
                            "WWDialogue",
                            db.name,
                            $"对话入口 {entry.Id} 触发监听",
                            db));
                    }

                    if (entry.Conditions != null)
                    {
                        foreach (var cond in entry.Conditions)
                        {
                            if (cond == null || string.IsNullOrWhiteSpace(cond.Key))
                                continue;

                            if (cond.Kind == DialogueConditionKind.EventCompleted ||
                                cond.Kind == DialogueConditionKind.EventNotCompleted ||
                                cond.Kind == DialogueConditionKind.CustomFlag)
                            {
                                results.Add(new EventReferenceUsage(
                                    cond.Key,
                                    EventReferenceDirection.Condition,
                                    "WWDialogue",
                                    db.name,
                                    $"对话条件 {entry.Id} ({cond.Kind})",
                                    db));
                            }
                        }
                    }

                    if (entry.Conversation?.Lines != null)
                    {
                        foreach (var line in entry.Conversation.Lines)
                        {
                            if (line != null && !string.IsNullOrWhiteSpace(line.SignalKey))
                            {
                                results.Add(new EventReferenceUsage(
                                    line.SignalKey,
                                    EventReferenceDirection.Emit,
                                    "WWDialogue",
                                    db.name,
                                    $"台词发出 Signal ({entry.Id})",
                                    db));
                            }
                        }
                    }
                }
            }
        }
    }

    public sealed class ChatEventReferenceProvider : IEventReferenceProvider
    {
        public int Order => 20;
        public string ProviderName => "WWChat Cross-References";

        public void CollectReferences(List<EventReferenceUsage> results)
        {
            var guids = AssetDatabase.FindAssets("t:ChatDatabase");
            for (int i = 0; i < guids.Length; i++)
            {
                var db = AssetDatabase.LoadAssetAtPath<ChatDatabase>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (db == null)
                    continue;

                if (db.Threads != null)
                {
                    foreach (var thread in db.Threads)
                    {
                        if (thread == null)
                            continue;

                        if (!string.IsNullOrWhiteSpace(thread.TriggerEventKey))
                        {
                            results.Add(new EventReferenceUsage(
                                thread.TriggerEventKey,
                                EventReferenceDirection.Listen,
                                "WWChat",
                                db.name,
                                $"聊天串触发 {thread.Title}",
                                db));
                        }

                        CollectChatConditions(thread.Conditions, db, thread.Title, results);
                        if (thread.Blocks != null)
                        {
                            foreach (var block in thread.Blocks)
                            {
                                if (block == null)
                                    continue;
                                if (block.Messages != null)
                                    foreach (var msg in block.Messages)
                                        CollectChatEffects(msg?.Effects, db, thread.Title, results);
                                if (block.Choices != null)
                                {
                                    foreach (var choice in block.Choices)
                                    {
                                        CollectChatConditions(choice?.Conditions, db, thread.Title, results);
                                        CollectChatEffects(choice?.Effects, db, thread.Title, results);
                                    }
                                }
                                if (block.StampRoutes != null)
                                    foreach (var route in block.StampRoutes)
                                        CollectChatEffects(route?.Effects, db, thread.Title, results);
                            }
                        }
                    }
                }

                if (db.Reactions != null)
                {
                    foreach (var reaction in db.Reactions)
                    {
                        if (reaction == null)
                            continue;
                        CollectChatConditions(reaction.Conditions, db, reaction.Title, results);
                        CollectChatEffects(reaction.Effects, db, reaction.Title, results);
                        if (reaction.Replies != null)
                            foreach (var msg in reaction.Replies)
                                CollectChatEffects(msg?.Effects, db, reaction.Title, results);
                    }
                }
            }
        }

        private static void CollectChatConditions(
            IReadOnlyList<ChatCondition> conditions,
            ChatDatabase db,
            string scope,
            List<EventReferenceUsage> results)
        {
            if (conditions == null)
                return;

            for (int i = 0; i < conditions.Count; i++)
            {
                var c = conditions[i];
                if (c == null || string.IsNullOrWhiteSpace(c.Key))
                    continue;
                if (c.Kind == ChatConditionKind.StatAtLeast ||
                    c.Kind == ChatConditionKind.StatAtMost ||
                    c.Kind == ChatConditionKind.FlagEquals ||
                    c.Kind == ChatConditionKind.FlagNotSet)
                {
                    results.Add(new EventReferenceUsage(
                        c.Key,
                        EventReferenceDirection.Condition,
                        "WWChat",
                        db.name,
                        $"{scope} 条件 ({c.Kind})",
                        db));
                }
            }
        }

        private static void CollectChatEffects(
            IReadOnlyList<ChatEffect> effects,
            ChatDatabase db,
            string scope,
            List<EventReferenceUsage> results)
        {
            if (effects == null)
                return;

            for (int i = 0; i < effects.Count; i++)
            {
                var e = effects[i];
                if (e == null || string.IsNullOrWhiteSpace(e.Key))
                    continue;

                if (e.Kind == ChatEffectKind.EmitSignal)
                {
                    results.Add(new EventReferenceUsage(
                        e.Key,
                        EventReferenceDirection.Emit,
                        "WWChat",
                        db.name,
                        $"{scope} 发出 Signal",
                        db));
                }
                else if (e.Kind == ChatEffectKind.SetFlag || e.Kind == ChatEffectKind.SetStat || e.Kind == ChatEffectKind.AddStat)
                {
                    results.Add(new EventReferenceUsage(
                        e.Key,
                        EventReferenceDirection.Emit,
                        "WWChat",
                        db.name,
                        $"{scope} 修改状态 ({e.Kind})",
                        db));
                }
            }
        }
    }

    public sealed class WebEventReferenceProvider : IEventReferenceProvider
    {
        public int Order => 30;
        public string ProviderName => "WWWeb Cross-References";

        public void CollectReferences(List<EventReferenceUsage> results)
        {
            var guids = AssetDatabase.FindAssets("t:WebSiteCatalog");
            for (int i = 0; i < guids.Length; i++)
            {
                var catalog = AssetDatabase.LoadAssetAtPath<WebSiteCatalog>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (catalog == null)
                    continue;

                CollectPage(catalog.Home, catalog, results);
                if (catalog.Pages != null)
                    foreach (var page in catalog.Pages)
                        CollectPage(page, catalog, results);

                if (catalog.News != null)
                {
                    foreach (var news in catalog.News)
                    {
                        if (news != null && !string.IsNullOrWhiteSpace(news.RequiredConditionKey))
                        {
                            results.Add(new EventReferenceUsage(
                                news.RequiredConditionKey,
                                EventReferenceDirection.Condition,
                                "WWWeb",
                                catalog.name,
                                $"新闻条目「{news.Title}」可见条件",
                                catalog));
                        }
                    }
                }
            }
        }

        private static void CollectPage(WebPageDefinition page, WebSiteCatalog catalog, List<EventReferenceUsage> results)
        {
            if (page == null)
                return;

            if (!string.IsNullOrWhiteSpace(page.RequiredConditionKey))
            {
                results.Add(new EventReferenceUsage(
                    page.RequiredConditionKey,
                    EventReferenceDirection.Condition,
                    "WWWeb",
                    catalog.name,
                    $"网页 {page.Url} 访问条件",
                    catalog));
            }

            if (!string.IsNullOrWhiteSpace(page.OnVisitSignalKey))
            {
                results.Add(new EventReferenceUsage(
                    page.OnVisitSignalKey,
                    EventReferenceDirection.Emit,
                    "WWWeb",
                    catalog.name,
                    $"访问网页 {page.Url} 发出 Signal",
                    catalog));
            }
        }
    }

    public sealed class PetGrowthEventReferenceProvider : IEventReferenceProvider
    {
        public int Order => 40;
        public string ProviderName => "DesktopPetGrowth & DesktopPackService Built-in Emitters";

        public void CollectReferences(List<EventReferenceUsage> results)
        {
            var growthGuids = AssetDatabase.FindAssets("t:DesktopPetGrowthCatalog");
            for (int i = 0; i < growthGuids.Length; i++)
            {
                var catalog = AssetDatabase.LoadAssetAtPath<DesktopPetGrowthCatalog>(AssetDatabase.GUIDToAssetPath(growthGuids[i]));
                if (catalog == null)
                    continue;

                if (catalog.FeedRules != null)
                {
                    foreach (var rule in catalog.FeedRules)
                    {
                        if (rule == null || string.IsNullOrWhiteSpace(rule.ArchiveItemId))
                            continue;
                        results.Add(new EventReferenceUsage(
                            DesktopEventKeys.PetFed(rule.ArchiveItemId),
                            EventReferenceDirection.Emit,
                            "DesktopPetGrowth",
                            catalog.name,
                            $"投喂 .zip「{rule.ArchiveItemId}」时发出",
                            catalog));
                    }
                }

                if (catalog.Forms != null)
                {
                    foreach (var form in catalog.Forms)
                    {
                        if (form == null || string.IsNullOrWhiteSpace(form.Id) || form.Id == DesktopPetGrowthCatalog.BlockId)
                            continue;
                        results.Add(new EventReferenceUsage(
                            DesktopEventKeys.PetEvolved(form.Id),
                            EventReferenceDirection.Emit,
                            "DesktopPetGrowth",
                            catalog.name,
                            $"首次进化为「{form.Label}」时发出",
                            catalog));
                    }
                }

                results.Add(new EventReferenceUsage(
                    DesktopEventKeys.PetFedAny,
                    EventReferenceDirection.Emit,
                    "DesktopPetGrowth",
                    catalog.name,
                    "任意 .zip 投喂成功时发出",
                    catalog));
                results.Add(new EventReferenceUsage(
                    DesktopEventKeys.PetFeedRejected,
                    EventReferenceDirection.Emit,
                    "DesktopPetPresenter",
                    catalog.name,
                    "拖入非 .zip 文件被拒绝时发出",
                    catalog));
                results.Add(new EventReferenceUsage(
                    DesktopEventKeys.PetFormChanged,
                    EventReferenceDirection.Emit,
                    "DesktopPetGrowth",
                    catalog.name,
                    "桌宠切换形态或进化时发出",
                    catalog));
            }

            var itemGuids = AssetDatabase.FindAssets("t:ItemCatalog");
            for (int i = 0; i < itemGuids.Length; i++)
            {
                var itemCatalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(AssetDatabase.GUIDToAssetPath(itemGuids[i]));
                if (itemCatalog == null)
                    continue;

                results.Add(new EventReferenceUsage(
                    DesktopEventKeys.CraftPackedAny,
                    EventReferenceDirection.Emit,
                    "DesktopPackService",
                    itemCatalog.name,
                    "文件夹打包为 .zip 成功时发出",
                    itemCatalog));
            }
        }
    }
}
