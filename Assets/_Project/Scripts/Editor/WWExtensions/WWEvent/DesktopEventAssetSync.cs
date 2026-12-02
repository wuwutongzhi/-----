using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WWDialogue;
using WWDialogue.Editor;
using WWEvent;
using WWEvent.Editor;

namespace DesktopGame.Editor
{
    public static class DesktopEventAssetSync
    {
        public const string EventCatalogPath = "Assets/_Project/Config/DesktopEventCatalog.asset";
        public const string VivianDialoguePath = "Assets/_Project/Config/VivianDialogueDatabase.asset";
        public const string PetGrowthCatalogPath = "Assets/_Project/Resources/DesktopPetGrowthCatalog.asset";
        public const string GameScopePrefabPath = "Assets/_Project/Prefabs/Bootstrap/GameLifetimeScope.prefab";
        public const string DesktopScenePath = "Assets/_Project/Scenes/Desktop.unity";
        public const string TestScenePath = "Assets/_Project/Scenes/CraftItemPetTest.unity";

        private readonly struct FeedDialogueSeed
        {
            public readonly string EntryId;
            public readonly string Title;
            public readonly string EventKey;
            public readonly string Text;
            public readonly string ExpressionKey;
            public readonly string ActionKey;

            public FeedDialogueSeed(
                string entryId,
                string title,
                string eventKey,
                string text,
                string expressionKey,
                string actionKey)
            {
                EntryId = entryId;
                Title = title;
                EventKey = eventKey;
                Text = text;
                ExpressionKey = expressionKey;
                ActionKey = actionKey;
            }
        }

        private static readonly FeedDialogueSeed[] FeedSeeds =
        {
            new("pet_feed_zip_pixel_person", "投喂 · 像素人形补丁", DesktopEventKeys.PetFed("zip_pixel_person"),
                "咔……脚？原来长出两只脚，是这种感觉。", string.Empty, "pet_hop"),
            new("pet_feed_zip_first_words", "投喂 · 发声包", DesktopEventKeys.PetFed("zip_first_words"),
                "你……好。刚才那个字，我真的发出声音了吧？", string.Empty, "pet_feed"),
            new("pet_feed_zip_rhythm", "投喂 · 像素节拍", DesktopEventKeys.PetFed("zip_rhythm"),
                "一、二，跳！我跟上啦。再数一遍，这次换我带节拍。", string.Empty, "pet_hop"),
            new("pet_feed_zip_number_game", "投喂 · 数列游戏包", DesktopEventKeys.PetFed("zip_number_game"),
                "三、六、九……下一个我先不说。要不要让我也出一道题？", string.Empty, "pet_feed"),
            new("pet_feed_zip_vivian_driver", "投喂 · 薇薇安驱动包", DesktopEventKeys.PetFed("zip_vivian_driver"),
                "欸，我能转过身看你了。等等，让我把伞也撑起来给你看。", "expr_happy", "pose_happy"),
            new("pet_feed_zip_night_wallpaper", "投喂 · 夜色壁纸", DesktopEventKeys.PetFed("zip_night_wallpaper"),
                "桌上的灯太亮啦。让我留一小片夜色，你什么时候想开灯和我说。", "expr_happy", string.Empty),
            new("pet_feed_zip_summer_outfit", "投喂 · 海岸衣装", DesktopEventKeys.PetFed("zip_summer_outfit"),
                "海风的味道？我知道了，今天把桌面当成海边吧！", "expr_happy", "pose_happy"),
            new("pet_feed_zip_skills", "投喂 · 小工具合集", DesktopEventKeys.PetFed("zip_skills"),
                "原来电脑里还藏着这么多小工具，我都记住啦。", "expr_happy", string.Empty),
            new("pet_feed_rejected_non_zip", "投喂提示 · 非压缩包", DesktopEventKeys.PetFeedRejected,
                "唔…我只能接收打包好的压缩包 (.zip) 哦，先把符合条件的素材放进文件夹打包吧~", "expr_think", "pet_pat")
        };

        [MenuItem("WW/Event/同步桌宠事件目录与投喂对话", false, 45)]
        public static void RunFullSync()
        {
            var catalog = EnsureEventCatalog();
            MigrateFeedDialogues();
            ResaveGrowthCatalog();
            BindScopes(catalog);
            EventReferenceRegistry.Refresh();
            AssetDatabase.SaveAssets();
            Debug.Log("[WWEvent] DesktopEventCatalog 与 VivianDialogueDatabase 投喂对话已同步完成。");
        }

        public static EventCatalog EnsureEventCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<EventCatalog>(EventCatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<EventCatalog>();
                AssetDatabase.CreateAsset(catalog, EventCatalogPath);
            }

            var defs = new List<EventDefinition>
            {
                // Pet feeding events
                new("pet.fed.zip_pixel_person", "投喂：像素人形压缩包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_pixel_person 后触发（通常解锁像素人形）。", "fileId", "test_zip_pixel_person"),
                new("pet.fed.zip_first_words", "投喂：初声压缩包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_first_words 后触发（学习说话）。", "fileId", "test_zip_first_words"),
                new("pet.fed.zip_rhythm", "投喂：像素节拍压缩包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_rhythm 后触发（解锁基础像素动作）。", "fileId", "test_zip_rhythm"),
                new("pet.fed.zip_number_game", "投喂：数列游戏压缩包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_number_game 后触发（学会数列侦探小游戏）。", "fileId", "test_zip_number_game"),
                new("pet.fed.zip_vivian_driver", "投喂：薇薇安驱动包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_vivian_driver 后触发（进化为 3D 薇薇安）。", "fileId", "test_zip_vivian_driver"),
                new("pet.fed.zip_night_wallpaper", "投喂：夜色壁纸包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_night_wallpaper 后触发（解锁夜色壁纸技能）。", "fileId", "test_zip_night_wallpaper"),
                new("pet.fed.zip_summer_outfit", "投喂：海岸衣装包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_summer_outfit 后触发（解锁并换上泳装）。", "fileId", "test_zip_summer_outfit"),
                new("pet.fed.zip_skills", "投喂：技能合集包", EventKind.Event, "桌宠投喂",
                    "投喂 zip_skills 后触发（同时学习数列游戏与夜色壁纸）。", "fileId", "test_zip_skills"),
                new(DesktopEventKeys.PetFedAny, "投喂：任意压缩包成功", EventKind.Signal, "桌宠投喂",
                    "任意 .zip 投喂成功后发出，Payload 为 ArchiveItemId。", "archiveItemId", "zip_pixel_person"),
                new(DesktopEventKeys.PetFeedRejected, "投喂拒绝：非压缩包文件", EventKind.Event, "桌宠投喂",
                    "玩家把非 .zip 文件拖给桌宠时触发提示台词。", "speechLine", ""),

                // Pet morphology / form signals
                new("pet.evolved.pixel_person", "进化：像素人形", EventKind.Signal, "桌宠形态",
                    "桌宠首次切换/解锁 pixel_person 形态时发出。", "archiveItemId", "zip_pixel_person"),
                new("pet.evolved.vivian_3d", "进化：3D 薇薇安", EventKind.Signal, "桌宠形态",
                    "桌宠首次进化为 vivian_3d 形态时发出。", "archiveItemId", "zip_vivian_driver"),
                new(DesktopEventKeys.PetFormChanged, "形态切换", EventKind.Signal, "桌宠形态",
                    "桌宠形态变化或手动切换形态后发出，Payload 为 FormId。", "formId", "vivian_3d"),

                // Craft & story events
                new(DesktopEventKeys.CraftPackedAny, "合成打包：完成任意 .zip", EventKind.Signal, "合成打包",
                    "通过桌面文件夹成功打包生成任意 .zip 后发出。", "outputItemId", "zip_vivian_driver"),
                new(DesktopEventKeys.StoryDayAdvanced, "剧情推进：天数+1", EventKind.Signal, "剧情进度",
                    "StoryProgressService 推进天数后发出，Payload 为新天数。", "currentDay", "2"),

                // Blackboard Flags (passive queries)
                new(DesktopEventKeys.FlagPetForm, "黑板Flag：当前形态 ID", EventKind.Flag, "状态黑板",
                    "值示例：pixel_block / pixel_person / vivian_3d。", "", ""),
                new(DesktopEventKeys.FlagPetSpeechStyle, "黑板Flag：说话风格", EventKind.Flag, "状态黑板",
                    "值示例：silent / first_words / curious。", "", ""),
                new(DesktopEventKeys.FlagPetOutfit, "黑板Flag：当前服装 (pet.outfit)", EventKind.Flag, "状态黑板",
                    "值示例：default / swimsuit。", "", ""),
                new(DesktopEventKeys.FlagLegacyOutfit, "黑板Flag：当前服装 (兼容 outfit)", EventKind.Flag, "状态黑板",
                    "兼容已有 WWDialogue 条件写法：default / swimsuit。", "", ""),
                new(DesktopEventKeys.FlagPetUmbrella, "黑板Flag：雨伞开关 (pet.umbrella)", EventKind.Flag, "状态黑板",
                    "值示例：open / closed。", "", ""),
                new(DesktopEventKeys.FlagLegacyUmbrella, "黑板Flag：雨伞开关 (兼容 umbrella)", EventKind.Flag, "状态黑板",
                    "兼容已有 WWDialogue 条件写法：open / closed。", "", ""),
                new(DesktopEventKeys.FlagTimePeriod, "黑板Flag：当前时段 (time.period)", EventKind.Flag, "状态黑板",
                    "值示例：morning / afternoon / evening / night。", "", ""),
                new(DesktopEventKeys.FlagLegacyTime, "黑板Flag：当前时段 (兼容 time)", EventKind.Flag, "状态黑板",
                    "兼容已有 WWDialogue 条件写法：morning / afternoon / evening / night。", "", ""),

                // Blackboard Stats (passive queries)
                new(DesktopEventKeys.StatStoryDay, "黑板Stat：当前游戏天数", EventKind.Stat, "状态黑板",
                    "由 StoryProgressService.CurrentDay 实时提供。", "", ""),
                new(DesktopEventKeys.StatPetFormsUnlocked, "黑板Stat：已解锁形态数", EventKind.Stat, "状态黑板",
                    "由 PetStateStore.PetGrowth.UnlockedForms.Count 实时提供。", "", ""),
                new(DesktopEventKeys.StatPetSkillsLearned, "黑板Stat：已学会技能数", EventKind.Stat, "状态黑板",
                    "由 PetStateStore.PetGrowth.LearnedSkills.Count 实时提供。", "", ""),
                new(DesktopEventKeys.StatPetActionsLearned, "黑板Stat：已学会动作数", EventKind.Stat, "状态黑板",
                    "由 PetStateStore.PetGrowth.LearnedActions.Count 实时提供。", "", ""),
                new(DesktopEventKeys.StatVivianAffinity, "黑板Stat：薇薇安好感度", EventKind.Stat, "状态黑板",
                    "供 WWDialogue / WWChat 读取和累加的好感度数值。", "", "")
            };

            // Preserve any user-authored custom keys or reaction rules not in defaults.
            var defaultKeySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < defs.Count; i++)
                defaultKeySet.Add(defs[i].Key);

            foreach (var existing in catalog.Events)
            {
                if (existing != null && !string.IsNullOrWhiteSpace(existing.Key) && !defaultKeySet.Contains(existing.Key.Trim()))
                    defs.Add(existing);
            }

            catalog.SetEntries(defs, catalog.ReactionRules);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            return catalog;
        }

        public static void MigrateFeedDialogues()
        {
            var db = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(VivianDialoguePath);
            if (db == null)
                return;

            var vivian = db.Characters.Count > 0 ? db.Characters[0] : null;
            if (vivian == null)
                return;

            foreach (var seed in FeedSeeds)
            {
                var existing = db.FindEntryById(seed.EntryId);
                if (existing != null)
                    continue;

                var conv = DialogueAssetActions.CreateConversation(
                    db,
                    seed.Title,
                    DialoguePresentationStyle.SpeechBubble,
                    isBlocking: false,
                    autoAdvance: false);

                using (var convSo = new SerializedObject(conv))
                {
                    var lines = convSo.FindProperty("_lines");
                    lines.ClearArray();
                    lines.InsertArrayElementAtIndex(0);
                    var line = lines.GetArrayElementAtIndex(0);
                    line.FindPropertyRelative("_id").stringValue = $"{seed.EntryId}_l0";
                    line.FindPropertyRelative("_speaker").objectReferenceValue = vivian;
                    line.FindPropertyRelative("_text").stringValue = seed.Text;
                    line.FindPropertyRelative("_presentationOverride").intValue = (int)DialoguePresentationStyle.Inherit;
                    line.FindPropertyRelative("_expressionKey").stringValue = seed.ExpressionKey;
                    line.FindPropertyRelative("_actionKey").stringValue = seed.ActionKey;
                    convSo.ApplyModifiedPropertiesWithoutUndo();
                }

                using (var dbSo = new SerializedObject(db))
                {
                    var entries = dbSo.FindProperty("_entries");
                    int idx = entries.arraySize;
                    entries.InsertArrayElementAtIndex(idx);
                    var entryProp = entries.GetArrayElementAtIndex(idx);
                    entryProp.FindPropertyRelative("_id").stringValue = seed.EntryId;
                    entryProp.FindPropertyRelative("_owner").objectReferenceValue = vivian;
                    entryProp.FindPropertyRelative("_groupTag").stringValue = "投喂反应";
                    entryProp.FindPropertyRelative("_triggers").intValue = (int)DialogueTrigger.Event;
                    entryProp.FindPropertyRelative("_triggerEventKey").stringValue = seed.EventKey;
                    entryProp.FindPropertyRelative("_priority").intValue = 500;
                    entryProp.FindPropertyRelative("_playLimit").intValue = 0;
                    entryProp.FindPropertyRelative("_weight").intValue = 1;
                    entryProp.FindPropertyRelative("_avoidImmediateRepeat").boolValue = true;
                    entryProp.FindPropertyRelative("_interruptPolicy").intValue = (int)DialogueInterruptPolicy.AlwaysInterrupt;
                    entryProp.FindPropertyRelative("_conditions").ClearArray();
                    entryProp.FindPropertyRelative("_conversation").objectReferenceValue = conv;
                    dbSo.ApplyModifiedPropertiesWithoutUndo();
                }

                EditorUtility.SetDirty(conv);
            }

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssetIfDirty(db);
        }

        public static void ResaveGrowthCatalog()
        {
            var growth = AssetDatabase.LoadAssetAtPath<DesktopPetGrowthCatalog>(PetGrowthCatalogPath);
            if (growth == null)
                return;

            EditorUtility.SetDirty(growth);
            AssetDatabase.SaveAssetIfDirty(growth);
        }

        public static void BindScopes(EventCatalog catalog)
        {
            if (catalog == null)
                return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameScopePrefabPath);
            if (prefab != null && prefab.TryGetComponent<GameLifetimeScope>(out var gameScope))
            {
                using var so = new SerializedObject(gameScope);
                so.FindProperty("_eventCatalog").objectReferenceValue = catalog;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(gameScope);
                PrefabUtility.SavePrefabAsset(prefab);
            }

            string prevScene = EditorSceneManager.GetActiveScene().path;
            BindSceneScope(DesktopScenePath, catalog);
            BindSceneScope(TestScenePath, catalog);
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
