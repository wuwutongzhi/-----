using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WWEvent;
using WWEvent.Editor;
using WWItem;

namespace DesktopGame.Editor
{
    /// <summary>
    /// Dynamically synchronizes DesktopEventCatalog with the active DesktopPetGrowthCatalog
    /// and built-in Blackboard/Event keys, while preserving all user-authored custom entries and reaction rules.
    /// </summary>
    public static class DesktopEventAssetSync
    {
        public const string EventCatalogPath = "Assets/_Project/Config/DesktopEventCatalog.asset";
        public const string VivianDialoguePath = "Assets/_Project/Config/VivianDialogueDatabase.asset";
        public const string PetGrowthCatalogPath = "Assets/_Project/Resources/DesktopPetGrowthCatalog.asset";
        public const string ItemCatalogPath = "Assets/_Project/Config/DesktopItemCatalog.asset";
        public const string GameScopePrefabPath = "Assets/_Project/Prefabs/Bootstrap/GameLifetimeScope.prefab";
        public const string DesktopScenePath = "Assets/_Project/Scenes/Desktop.unity";

        [MenuItem("WW/Event/同步桌宠事件目录", false, 45)]
        public static void RunFullSync()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[WWEvent] 请退出 Play Mode 后再执行事件目录同步。");
                return;
            }

            var catalog = SyncEventCatalog();
            BindScopes(catalog);
            EventReferenceRegistry.Refresh();
            AssetDatabase.SaveAssets();
            Debug.Log($"[WWEvent] DesktopEventCatalog 已按当前桌宠配置同步完成（共 {catalog.Events.Count} 条定义）。");
        }

        public static EventCatalog SyncEventCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<EventCatalog>(EventCatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<EventCatalog>();
                AssetDatabase.CreateAsset(catalog, EventCatalogPath);
            }

            var growth = AssetDatabase.LoadAssetAtPath<DesktopPetGrowthCatalog>(PetGrowthCatalogPath);
            var items = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            var defs = new List<EventDefinition>();
            var addedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Add(EventDefinition def)
            {
                if (def != null && !string.IsNullOrWhiteSpace(def.Key) && addedKeys.Add(def.Key.Trim()))
                    defs.Add(def);
            }

            // 1. Dynamic pet feed rules from DesktopPetGrowthCatalog
            if (growth?.FeedRules != null)
            {
                foreach (var rule in growth.FeedRules)
                {
                    if (rule == null || string.IsNullOrWhiteSpace(rule.ArchiveItemId))
                        continue;
                    string itemId = rule.ArchiveItemId.Trim();
                    string label = items != null && items.TryGetItem(itemId, out var item) && !string.IsNullOrWhiteSpace(item.DisplayName)
                        ? item.DisplayName
                        : itemId;
                    Add(new EventDefinition(
                        DesktopEventKeys.PetFed(itemId),
                        $"投喂：{label}",
                        EventKind.Event,
                        "桌宠投喂",
                        $"投喂 .zip 物品「{itemId}」成功后发出。",
                        "fileId",
                        itemId));
                }
            }

            Add(new EventDefinition(DesktopEventKeys.PetFedAny, "投喂：任意压缩包成功", EventKind.Signal, "桌宠投喂",
                "任意 .zip 投喂成功后发出，Payload 为 ArchiveItemId。", "archiveItemId", ""));
            Add(new EventDefinition(DesktopEventKeys.PetFeedRejected, "投喂拒绝：非压缩包文件", EventKind.Event, "桌宠投喂",
                "玩家把非 .zip 文件拖给桌宠时触发提示台词。", "speechLine", ""));

            // 2. Dynamic pet form & skill keys from DesktopPetGrowthCatalog
            if (growth?.Forms != null)
            {
                foreach (var form in growth.Forms)
                {
                    if (form == null || string.IsNullOrWhiteSpace(form.Id))
                        continue;
                    string id = form.Id.Trim();
                    string label = string.IsNullOrWhiteSpace(form.Label) ? id : form.Label;
                    if (!string.Equals(id, DesktopPetGrowthCatalog.BlockId, StringComparison.Ordinal))
                    {
                        Add(new EventDefinition(
                            DesktopEventKeys.PetEvolved(id),
                            $"进化：{label}",
                            EventKind.Signal,
                            "桌宠形态",
                            $"桌宠首次解锁并切换至形态「{label}」({id}) 时发出。",
                            "archiveItemId",
                            id));
                    }

                    Add(new EventDefinition(
                        DesktopEventKeys.FlagHasFormPrefix + id,
                        $"黑板Flag：已解锁形态「{label}」",
                        EventKind.Flag,
                        "状态黑板",
                        $"是否已解锁形态 {id}（true / false）。",
                        "",
                        ""));
                }
            }

            if (growth?.Skills != null)
            {
                foreach (var skill in growth.Skills)
                {
                    if (skill == null || string.IsNullOrWhiteSpace(skill.Id))
                        continue;
                    string id = skill.Id.Trim();
                    string label = string.IsNullOrWhiteSpace(skill.Label) ? id : skill.Label;
                    Add(new EventDefinition(
                        DesktopEventKeys.FlagHasSkillPrefix + id,
                        $"黑板Flag：已学会技能「{label}」",
                        EventKind.Flag,
                        "状态黑板",
                        $"是否已学会技能 {id}（true / false）。",
                        "",
                        ""));
                }
            }

            Add(new EventDefinition(DesktopEventKeys.PetFormChanged, "形态切换", EventKind.Signal, "桌宠形态",
                "桌宠进化或手动切换形态后发出，Payload 为 FormId。", "formId", DesktopPetGrowthCatalog.VivianId));

            // 3. Craft & story system signals
            Add(new EventDefinition(DesktopEventKeys.CraftPackedAny, "合成打包：完成任意 .zip", EventKind.Signal, "合成打包",
                "通过桌面文件夹成功打包生成任意 .zip 后发出。", "outputItemId", ""));
            Add(new EventDefinition(DesktopEventKeys.StoryDayAdvanced, "剧情推进：天数+1", EventKind.Signal, "剧情进度",
                "StoryProgressService 推进天数后发出，Payload 为新天数。", "currentDay", "2"));

            // 4. Built-in Blackboard Flags & Stats
            Add(new EventDefinition(DesktopEventKeys.FlagPetForm, "黑板Flag：当前形态 ID", EventKind.Flag, "状态黑板",
                "当前桌宠形态 ID（用于 WWDialogue 区分不同形态的对话）。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagPetSpeechStyle, "黑板Flag：说话风格", EventKind.Flag, "状态黑板",
                "当前桌宠说话风格 ID。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagPetOutfit, "黑板Flag：当前服装 (pet.outfit)", EventKind.Flag, "状态黑板",
                "值示例：default / swimsuit。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagLegacyOutfit, "黑板Flag：当前服装 (兼容 outfit)", EventKind.Flag, "状态黑板",
                "兼容已有 WWDialogue 条件写法：default / swimsuit。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagPetUmbrella, "黑板Flag：雨伞开关 (pet.umbrella)", EventKind.Flag, "状态黑板",
                "值示例：open / closed。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagLegacyUmbrella, "黑板Flag：雨伞开关 (兼容 umbrella)", EventKind.Flag, "状态黑板",
                "兼容已有 WWDialogue 条件写法：open / closed。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagTimePeriod, "黑板Flag：当前时段 (time.period)", EventKind.Flag, "状态黑板",
                "值示例：morning / afternoon / evening / night。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagLegacyTime, "黑板Flag：当前时段 (兼容 time)", EventKind.Flag, "状态黑板",
                "兼容已有 WWDialogue 条件写法：morning / afternoon / evening / night。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.FlagStoryDay, "黑板Flag：当前游戏天数 (字符串)", EventKind.Flag, "状态黑板",
                "用于 WWDialogue / WWWeb 按天条件匹配，值示例：1 / 2 / 3。", "", ""));

            Add(new EventDefinition(DesktopEventKeys.StatStoryDay, "黑板Stat：当前游戏天数", EventKind.Stat, "状态黑板",
                "由 StoryProgressService.CurrentDay 实时提供。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.StatPetFormsUnlocked, "黑板Stat：已解锁形态数", EventKind.Stat, "状态黑板",
                "由 PetStateStore.PetGrowth.UnlockedForms.Count 实时提供。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.StatPetSkillsLearned, "黑板Stat：已学会技能数", EventKind.Stat, "状态黑板",
                "由 PetStateStore.PetGrowth.LearnedSkills.Count 实时提供。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.StatPetActionsLearned, "黑板Stat：已学会动作数", EventKind.Stat, "状态黑板",
                "由 PetStateStore.PetGrowth.LearnedActions.Count 实时提供。", "", ""));
            Add(new EventDefinition(DesktopEventKeys.StatVivianAffinity, "黑板Stat：薇薇安好感度", EventKind.Stat, "状态黑板",
                "供 WWDialogue / WWChat 读取和累加的好感度数值。", "", ""));

            // 5. Preserve any user-authored custom definitions
            foreach (var existing in catalog.Events)
            {
                if (existing != null && !string.IsNullOrWhiteSpace(existing.Key) && addedKeys.Add(existing.Key.Trim()))
                    defs.Add(existing);
            }

            catalog.SetEntries(defs, catalog.ReactionRules);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            return catalog;
        }

        public static void BindScopes(EventCatalog catalog)
        {
            if (catalog == null)
                return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameScopePrefabPath);
            if (prefab != null && prefab.TryGetComponent<GameLifetimeScope>(out var gameScope))
            {
                using var so = new SerializedObject(gameScope);
                var prop = so.FindProperty("_eventCatalog");
                if (prop != null && prop.objectReferenceValue != catalog)
                {
                    prop.objectReferenceValue = catalog;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(gameScope);
                    PrefabUtility.SavePrefabAsset(prefab);
                }
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string prevScene = EditorSceneManager.GetActiveScene().path;
            BindSceneScope(DesktopScenePath, catalog);
            if (!string.IsNullOrEmpty(prevScene) && EditorSceneManager.GetActiveScene().path != prevScene)
                EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
        }

        private static void BindSceneScope(string scenePath, EventCatalog catalog)
        {
            if (string.IsNullOrEmpty(scenePath) || !System.IO.File.Exists(scenePath))
                return;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var scopes = UnityEngine.Object.FindObjectsByType<DesktopLifetimeScope>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            bool modified = false;
            foreach (var scope in scopes)
            {
                using var so = new SerializedObject(scope);
                var prop = so.FindProperty("_fallbackEventCatalog");
                if (prop != null && prop.objectReferenceValue != catalog)
                {
                    prop.objectReferenceValue = catalog;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(scope);
                    modified = true;
                }
            }
            if (modified)
                EditorSceneManager.SaveScene(scene);
        }
    }
}
