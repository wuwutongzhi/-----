using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WWChat.Editor
{
    public static class ChatAssetActions
    {
        public static ChatDatabase CreateDatabase()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "新建聊天数据库", "ChatDatabase", "asset", "选择保存聊天库的位置（联系人、贴纸、频道与剧本将作为子资产收纳在库内）。");
            if (string.IsNullOrEmpty(path))
                return null;

            if (AssetDatabase.AssetPathExists(path) || File.Exists(path))
            {
                EditorUtility.DisplayDialog("无法新建聊天库", "此路径已有资产，请选择其他名称。", "确定");
                return null;
            }

            return CreateDatabaseAt(path);
        }

        public static ChatDatabase CreateDatabaseAt(string path)
        {
            var database = ScriptableObject.CreateInstance<ChatDatabase>();
            AssetDatabase.CreateAsset(database, path);
            CreateContact(database, "我", isPlayer: true, autoCreateDirectChannel: false);
            AssetDatabase.SaveAssets();
            return database;
        }

        public static ChatContact CreateContact(ChatDatabase database, string displayName, bool isPlayer = false, bool autoCreateDirectChannel = true)
        {
            string name = NormalizeName(displayName, isPlayer ? "我" : "新联系人");
            var contact = CreateSubAsset<ChatContact>(database, $"Contact_{Sanitize(name)}");
            using (var so = new SerializedObject(contact))
            {
                so.FindProperty("_id").stringValue = NewId();
                so.FindProperty("_displayName").stringValue = name;
                so.FindProperty("_isPlayer").boolValue = isPlayer;
                so.FindProperty("_accentColor").colorValue = isPlayer
                    ? new Color(0.35f, 0.72f, 0.94f, 1f)
                    : Color.HSVToRGB((database.Contacts.Count * 0.19f) % 1f, 0.42f, 0.92f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            using (var dbSo = new SerializedObject(database))
            {
                AppendElement(dbSo.FindProperty("_contacts")).objectReferenceValue = contact;
                ApplyChange(dbSo, "添加联系人");
            }

            if (!isPlayer && autoCreateDirectChannel)
                CreateChannel(database, ChatChannelKind.Direct, name, contact);

            AssetDatabase.SaveAssets();
            return contact;
        }

        public static bool RemoveContact(ChatDatabase database, ChatContact contact)
        {
            if (!database || !contact)
                return false;

            using var dbSo = new SerializedObject(database);
            var arr = dbSo.FindProperty("_contacts");
            bool removed = false;
            for (int i = arr.arraySize - 1; i >= 0; i--)
            {
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == contact)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = null;
                    arr.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            ApplyChange(dbSo, "移除联系人");
            DestroySubAssetIfOwned(database, contact);
            return true;
        }

        public static ChatStamp CreateStamp(ChatDatabase database, string label, string categoryTag = "日常")
        {
            string name = NormalizeName(label, "新表情");
            var stamp = CreateSubAsset<ChatStamp>(database, $"Stamp_{Sanitize(name)}");
            using (var so = new SerializedObject(stamp))
            {
                so.FindProperty("_id").stringValue = NewId();
                so.FindProperty("_label").stringValue = name;
                so.FindProperty("_categoryTag").stringValue = NormalizeName(categoryTag, "日常");
                so.FindProperty("_unlockedByDefault").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            using var dbSo = new SerializedObject(database);
            AppendElement(dbSo.FindProperty("_stamps")).objectReferenceValue = stamp;
            ApplyChange(dbSo, "添加表情包");
            AssetDatabase.SaveAssets();
            return stamp;
        }

        public static bool RemoveStamp(ChatDatabase database, ChatStamp stamp)
        {
            if (!database || !stamp)
                return false;

            using var dbSo = new SerializedObject(database);
            var arr = dbSo.FindProperty("_stamps");
            bool removed = false;
            for (int i = arr.arraySize - 1; i >= 0; i--)
            {
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == stamp)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = null;
                    arr.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            ApplyChange(dbSo, "移除表情包");
            DestroySubAssetIfOwned(database, stamp);
            return true;
        }

        public static ChatChannel CreateChannel(ChatDatabase database, ChatChannelKind kind, string title, ChatContact primaryContact = null)
        {
            string name = NormalizeName(title, kind == ChatChannelKind.Group ? "新群聊" : "新私聊");
            var channel = CreateSubAsset<ChatChannel>(database, $"Channel_{Sanitize(name)}");
            using (var so = new SerializedObject(channel))
            {
                so.FindProperty("_id").stringValue = NewId();
                so.FindProperty("_kind").intValue = (int)kind;
                so.FindProperty("_title").stringValue = name;
                so.FindProperty("_primaryContact").objectReferenceValue = primaryContact;
                so.FindProperty("_allowFreeStamp").boolValue = true;

                var members = so.FindProperty("_members");
                members.ClearArray();
                if (primaryContact)
                    AppendElement(members).objectReferenceValue = primaryContact;
                if (database.PlayerContact)
                    AppendElement(members).objectReferenceValue = database.PlayerContact;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            using var dbSo = new SerializedObject(database);
            AppendElement(dbSo.FindProperty("_channels")).objectReferenceValue = channel;
            ApplyChange(dbSo, "创建聊天频道");
            AssetDatabase.SaveAssets();
            return channel;
        }

        public static bool RemoveChannel(ChatDatabase database, ChatChannel channel)
        {
            if (!database || !channel)
                return false;

            using var dbSo = new SerializedObject(database);
            var arr = dbSo.FindProperty("_channels");
            bool removed = false;
            for (int i = arr.arraySize - 1; i >= 0; i--)
            {
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == channel)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = null;
                    arr.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            ApplyChange(dbSo, "移除聊天频道");
            DestroySubAssetIfOwned(database, channel);
            return true;
        }

        public static ChatThread CreateThread(ChatDatabase database, ChatChannel channel, string title, bool autoDeliver = false)
        {
            string name = NormalizeName(title, "新剧情对话");
            var thread = CreateSubAsset<ChatThread>(database, $"Thread_{Sanitize(name)}");
            using (var so = new SerializedObject(thread))
            {
                so.FindProperty("_id").stringValue = NewId();
                so.FindProperty("_title").stringValue = name;
                so.FindProperty("_groupTag").stringValue = "剧情";
                so.FindProperty("_channel").objectReferenceValue = channel;
                so.FindProperty("_priority").intValue = 100;
                so.FindProperty("_playLimit").intValue = 1;
                so.FindProperty("_autoDeliverWhenEligible").boolValue = autoDeliver;

                var blocks = so.FindProperty("_blocks");
                blocks.ClearArray();
                var root = AppendElement(blocks);
                root.FindPropertyRelative("_id").stringValue = "root";
                root.FindPropertyRelative("_title").stringValue = "主线";
                root.FindPropertyRelative("_endingKind").intValue = (int)ChatBlockEndingKind.EndThread;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            using var dbSo = new SerializedObject(database);
            AppendElement(dbSo.FindProperty("_threads")).objectReferenceValue = thread;
            ApplyChange(dbSo, "新建聊天剧情");
            AssetDatabase.SaveAssets();
            return thread;
        }

        public static ChatThread DuplicateThread(ChatDatabase database, ChatThread source)
        {
            if (!database || !source)
                return null;

            var clone = Object.Instantiate(source);
            clone.name = $"Thread_{Sanitize(source.Title)}_Copy";
            AssetDatabase.AddObjectToAsset(clone, database);
            using (var so = new SerializedObject(clone))
            {
                so.FindProperty("_id").stringValue = NewId();
                so.FindProperty("_title").stringValue = source.Title + " (副本)";
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            using var dbSo = new SerializedObject(database);
            AppendElement(dbSo.FindProperty("_threads")).objectReferenceValue = clone;
            ApplyChange(dbSo, "复制聊天剧情");
            AssetDatabase.SaveAssets();
            return clone;
        }

        public static bool RemoveThread(ChatDatabase database, ChatThread thread)
        {
            if (!database || !thread)
                return false;

            using var dbSo = new SerializedObject(database);
            var arr = dbSo.FindProperty("_threads");
            bool removed = false;
            for (int i = arr.arraySize - 1; i >= 0; i--)
            {
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == thread)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = null;
                    arr.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            ApplyChange(dbSo, "移除聊天剧情");
            DestroySubAssetIfOwned(database, thread);
            return true;
        }

        public static string AddBlock(ChatThread thread, string title)
        {
            if (!thread)
                return null;

            string blockId = "blk_" + NewId().Substring(0, 8);
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            var block = AppendElement(blocks);
            block.FindPropertyRelative("_id").stringValue = blockId;
            block.FindPropertyRelative("_title").stringValue = NormalizeName(title, $"分支 {blocks.arraySize}");
            block.FindPropertyRelative("_messages").ClearArray();
            block.FindPropertyRelative("_endingKind").intValue = (int)ChatBlockEndingKind.EndThread;
            block.FindPropertyRelative("_nextBlockId").stringValue = "";
            block.FindPropertyRelative("_nextThreadId").stringValue = "";
            block.FindPropertyRelative("_choices").ClearArray();
            block.FindPropertyRelative("_stampRoutes").ClearArray();
            block.FindPropertyRelative("_allowedStamps").ClearArray();
            block.FindPropertyRelative("_timeoutSeconds").floatValue = 0f;
            block.FindPropertyRelative("_timeoutBlockId").stringValue = "";
            ApplyChange(so, "新增对话分支块");
            return blockId;
        }

        public static bool RemoveBlock(ChatThread thread, string blockId)
        {
            if (!thread || string.IsNullOrEmpty(blockId) || thread.Blocks.Count <= 1)
                return false;

            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int idx = FindById(blocks, blockId);
            if (idx <= 0)
                return false;

            blocks.DeleteArrayElementAtIndex(idx);
            ApplyChange(so, "移除对话块");
            return true;
        }

        public static string InsertBlockMessage(
            ChatThread thread,
            string blockId,
            int index,
            ChatContact defaultSender,
            ChatMessageKind kind = ChatMessageKind.Text,
            string initialText = null,
            ChatStamp initialStamp = null)
        {
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return null;

            var msgs = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_messages");
            string msgId = InsertMessageInternal(msgs, index, defaultSender, kind, initialText, initialStamp);
            ApplyChange(so, "添加聊天气泡");
            return msgId;
        }

        public static string DuplicateBlockMessage(ChatThread thread, string blockId, string msgId)
        {
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return null;

            var msgs = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_messages");
            int mIdx = FindById(msgs, msgId);
            if (mIdx < 0) return null;

            msgs.InsertArrayElementAtIndex(mIdx);
            var copy = msgs.GetArrayElementAtIndex(mIdx + 1);
            string newId = NewId();
            copy.FindPropertyRelative("_id").stringValue = newId;
            ApplyChange(so, "复制聊天气泡");
            return newId;
        }

        public static bool RemoveBlockMessage(ChatThread thread, string blockId, string msgId)
        {
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return false;

            var msgs = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_messages");
            int mIdx = FindById(msgs, msgId);
            if (mIdx < 0) return false;

            msgs.DeleteArrayElementAtIndex(mIdx);
            ApplyChange(so, "删除聊天气泡");
            return true;
        }

        public static bool MoveBlockMessage(ChatThread thread, string blockId, string msgId, int targetIndex)
        {
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return false;

            var msgs = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_messages");
            int mIdx = FindById(msgs, msgId);
            if (mIdx < 0 || targetIndex < 0 || targetIndex >= msgs.arraySize || targetIndex == mIdx)
                return false;

            msgs.MoveArrayElement(mIdx, targetIndex);
            ApplyChange(so, "移动聊天气泡");
            return true;
        }

        public static string AddChoice(ChatThread thread, string blockId, string buttonLabel, bool autoCreateTargetBlock = true)
        {
            string targetBlockId = autoCreateTargetBlock
                ? AddBlock(thread, $"回复：{NormalizeName(buttonLabel, "新选项")}")
                : string.Empty;

            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return null;

            var choices = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_choices");
            var opt = AppendElement(choices);
            string id = NewId();
            opt.FindPropertyRelative("_id").stringValue = id;
            opt.FindPropertyRelative("_buttonLabel").stringValue = NormalizeName(buttonLabel, $"选项 {choices.arraySize}");
            opt.FindPropertyRelative("_sendText").stringValue = "";
            opt.FindPropertyRelative("_sendStamp").objectReferenceValue = null;
            opt.FindPropertyRelative("_targetBlockId").stringValue = targetBlockId ?? string.Empty;
            opt.FindPropertyRelative("_conditions").ClearArray();
            opt.FindPropertyRelative("_effects").ClearArray();
            ApplyChange(so, "添加回复选项");
            return id;
        }

        public static void RemoveChoice(ChatThread thread, string blockId, int choiceIndex)
        {
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return;

            var choices = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_choices");
            if (choiceIndex < 0 || choiceIndex >= choices.arraySize) return;
            choices.DeleteArrayElementAtIndex(choiceIndex);
            ApplyChange(so, "移除回复选项");
        }

        public static string AddStampRoute(
            ChatThread thread,
            string blockId,
            string label,
            ChatStampMatchMode mode = ChatStampMatchMode.SpecificStamp,
            bool autoCreateTargetBlock = true,
            ChatStamp stamp = null)
        {
            string targetBlockId = autoCreateTargetBlock
                ? AddBlock(thread, $"表情反应：{NormalizeName(label, "分支")}")
                : string.Empty;

            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return null;

            var routes = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_stampRoutes");
            var route = AppendElement(routes);
            string id = NewId();
            route.FindPropertyRelative("_id").stringValue = id;
            route.FindPropertyRelative("_label").stringValue = NormalizeName(label, "表情分支");
            route.FindPropertyRelative("_matchMode").intValue = (int)mode;
            route.FindPropertyRelative("_stamp").objectReferenceValue = mode == ChatStampMatchMode.SpecificStamp ? stamp : null;
            route.FindPropertyRelative("_categoryTag").stringValue = "";
            route.FindPropertyRelative("_targetBlockId").stringValue = targetBlockId ?? string.Empty;
            route.FindPropertyRelative("_effects").ClearArray();
            ApplyChange(so, "添加表情回复分支");
            return id;
        }

        public static void RemoveStampRoute(ChatThread thread, string blockId, int routeIndex)
        {
            using var so = new SerializedObject(thread);
            var blocks = so.FindProperty("_blocks");
            int bIdx = FindById(blocks, blockId);
            if (bIdx < 0) return;

            var routes = blocks.GetArrayElementAtIndex(bIdx).FindPropertyRelative("_stampRoutes");
            if (routeIndex < 0 || routeIndex >= routes.arraySize) return;
            routes.DeleteArrayElementAtIndex(routeIndex);
            ApplyChange(so, "移除表情回复分支");
        }

        public static ChatReaction CreateReaction(ChatDatabase database, ChatChannel channel, string title, ChatStamp defaultStamp = null)
        {
            string name = NormalizeName(title, "新表情反应");
            var pickedStamp = defaultStamp ? defaultStamp : database.Stamps.FirstOrDefault(s => s);
            var reaction = CreateSubAsset<ChatReaction>(database, $"Reaction_{Sanitize(name)}");
            using (var so = new SerializedObject(reaction))
            {
                so.FindProperty("_id").stringValue = NewId();
                so.FindProperty("_title").stringValue = name;
                so.FindProperty("_channel").objectReferenceValue = channel;
                so.FindProperty("_matchMode").intValue = (int)(pickedStamp ? ChatStampMatchMode.SpecificStamp : ChatStampMatchMode.AnyFallback);
                so.FindProperty("_stamp").objectReferenceValue = pickedStamp;
                so.FindProperty("_categoryTag").stringValue = "";
                so.FindProperty("_priority").intValue = 100;
                so.FindProperty("_weight").intValue = 1;
                so.FindProperty("_avoidImmediateRepeat").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            using var dbSo = new SerializedObject(database);
            AppendElement(dbSo.FindProperty("_reactions")).objectReferenceValue = reaction;
            ApplyChange(dbSo, "新建自由表情反应");
            AssetDatabase.SaveAssets();
            return reaction;
        }

        public static bool RemoveReaction(ChatDatabase database, ChatReaction reaction)
        {
            if (!database || !reaction)
                return false;

            using var dbSo = new SerializedObject(database);
            var arr = dbSo.FindProperty("_reactions");
            bool removed = false;
            for (int i = arr.arraySize - 1; i >= 0; i--)
            {
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == reaction)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = null;
                    arr.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (!removed)
                return false;

            ApplyChange(dbSo, "移除表情反应");
            DestroySubAssetIfOwned(database, reaction);
            return true;
        }

        public static string InsertReactionReply(
            ChatReaction reaction,
            int index,
            ChatContact defaultSender,
            ChatMessageKind kind = ChatMessageKind.Text,
            string initialText = null,
            ChatStamp initialStamp = null)
        {
            using var so = new SerializedObject(reaction);
            var msgs = so.FindProperty("_replies");
            string id = InsertMessageInternal(msgs, index, defaultSender, kind, initialText, initialStamp);
            ApplyChange(so, "添加反应气泡");
            return id;
        }

        public static string DuplicateReactionReply(ChatReaction reaction, string msgId)
        {
            using var so = new SerializedObject(reaction);
            var msgs = so.FindProperty("_replies");
            int idx = FindById(msgs, msgId);
            if (idx < 0) return null;
            msgs.InsertArrayElementAtIndex(idx);
            var copy = msgs.GetArrayElementAtIndex(idx + 1);
            string newId = NewId();
            copy.FindPropertyRelative("_id").stringValue = newId;
            ApplyChange(so, "复制反应气泡");
            return newId;
        }

        public static bool RemoveReactionReply(ChatReaction reaction, string msgId)
        {
            using var so = new SerializedObject(reaction);
            var msgs = so.FindProperty("_replies");
            int idx = FindById(msgs, msgId);
            if (idx < 0) return false;
            msgs.DeleteArrayElementAtIndex(idx);
            ApplyChange(so, "移除反应气泡");
            return true;
        }

        public static bool MoveReactionReply(ChatReaction reaction, string msgId, int targetIndex)
        {
            using var so = new SerializedObject(reaction);
            var msgs = so.FindProperty("_replies");
            int idx = FindById(msgs, msgId);
            if (idx < 0 || targetIndex < 0 || targetIndex >= msgs.arraySize || targetIndex == idx)
                return false;
            msgs.MoveArrayElement(idx, targetIndex);
            ApplyChange(so, "移动反应气泡");
            return true;
        }

        public static void SyncSubAssetName(Object asset, string prefix, string displayName)
        {
            if (!asset || string.IsNullOrWhiteSpace(displayName) || AssetDatabase.IsMainAsset(asset))
                return;

            string desired = $"{prefix}_{Sanitize(displayName)}";
            if (asset.name != desired)
            {
                asset.name = desired;
                EditorUtility.SetDirty(asset);
            }
        }

        public static int CleanupOrphanSubAssets(ChatDatabase database)
        {
            if (!database) return 0;
            string path = AssetDatabase.GetAssetPath(database);
            if (string.IsNullOrEmpty(path)) return 0;

            var referenced = new HashSet<Object> { database };
            foreach (var x in database.Contacts) if (x) referenced.Add(x);
            foreach (var x in database.Stamps) if (x) referenced.Add(x);
            foreach (var x in database.Channels) if (x) referenced.Add(x);
            foreach (var x in database.Threads) if (x) referenced.Add(x);
            foreach (var x in database.Reactions) if (x) referenced.Add(x);

            int removed = 0;
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!obj || referenced.Contains(obj)) continue;
                if (obj is ChatContact || obj is ChatStamp || obj is ChatChannel || obj is ChatThread || obj is ChatReaction)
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

        private static string InsertMessageInternal(
            SerializedProperty array,
            int index,
            ChatContact sender,
            ChatMessageKind kind,
            string initialText = null,
            ChatStamp initialStamp = null)
        {
            index = Mathf.Clamp(index, 0, array.arraySize);
            array.InsertArrayElementAtIndex(index);
            var elem = array.GetArrayElementAtIndex(index);
            string id = NewId();
            elem.FindPropertyRelative("_id").stringValue = id;
            elem.FindPropertyRelative("_kind").intValue = (int)kind;
            elem.FindPropertyRelative("_sender").objectReferenceValue = kind == ChatMessageKind.SystemNotice ? null : sender;
            elem.FindPropertyRelative("_avatarVariantKey").stringValue = "";
            elem.FindPropertyRelative("_text").stringValue = initialText ?? (kind == ChatMessageKind.SystemNotice ? "—— 新的时间段 ——" : "");
            elem.FindPropertyRelative("_stamp").objectReferenceValue = kind == ChatMessageKind.Stamp ? initialStamp : null;
            elem.FindPropertyRelative("_image").objectReferenceValue = null;
            elem.FindPropertyRelative("_delaySeconds").floatValue = kind == ChatMessageKind.SystemNotice ? 0.2f : 0.75f;
            elem.FindPropertyRelative("_showTypingIndicator").boolValue = kind != ChatMessageKind.SystemNotice && (sender == null || !sender.IsPlayer);
            elem.FindPropertyRelative("_recallAfterSeconds").floatValue = 0f;
            elem.FindPropertyRelative("_recallNotice").stringValue = "对方撤回了一条消息";
            elem.FindPropertyRelative("_soundEffect").objectReferenceValue = null;
            elem.FindPropertyRelative("_effects").ClearArray();
            return id;
        }

        private static T CreateSubAsset<T>(ChatDatabase database, string assetName) where T : ScriptableObject
        {
            T asset = ScriptableObject.CreateInstance<T>();
            asset.name = assetName;
            AssetDatabase.AddObjectToAsset(asset, database);
            EditorUtility.SetDirty(database);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void DestroySubAssetIfOwned(ChatDatabase database, Object sub)
        {
            if (!sub || sub == database) return;
            string mainPath = AssetDatabase.GetAssetPath(database);
            if (!string.IsNullOrEmpty(mainPath) &&
                string.Equals(AssetDatabase.GetAssetPath(sub), mainPath, StringComparison.OrdinalIgnoreCase))
            {
                AssetDatabase.RemoveObjectFromAsset(sub);
                Object.DestroyImmediate(sub, true);
                AssetDatabase.SaveAssets();
            }
        }

        private static SerializedProperty AppendElement(SerializedProperty array)
        {
            int idx = array.arraySize;
            array.InsertArrayElementAtIndex(idx);
            return array.GetArrayElementAtIndex(idx);
        }

        private static int FindById(SerializedProperty array, string id)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                if (array.GetArrayElementAtIndex(i).FindPropertyRelative("_id").stringValue == id)
                    return i;
            }
            return -1;
        }

        private static void ApplyChange(SerializedObject so, string undoName)
        {
            Undo.SetCurrentGroupName(undoName);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(so.targetObject);
            AssetDatabase.SaveAssetIfDirty(so.targetObject);
        }

        private static string NormalizeName(string v, string fallback) =>
            string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();

        private static string Sanitize(string v)
        {
            string s = string.IsNullOrWhiteSpace(v) ? "Item" : v.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        private static string NewId() => Guid.NewGuid().ToString("N");
    }
}
