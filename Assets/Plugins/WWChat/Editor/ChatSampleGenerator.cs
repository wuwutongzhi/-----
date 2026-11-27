using UnityEditor;
using UnityEngine;

namespace WWChat.Editor
{
    internal static class ChatSampleGenerator
    {
        [MenuItem("Tools/WWChat/创建示例聊天库 (私聊+群聊+3选1+表情包)")]
        public static void CreateSampleDatabase()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "创建 WWChat 示例聊天库", "SampleChatDatabase", "asset", "选择示例聊天库的保存位置");
            if (string.IsNullOrEmpty(path))
                return;

            var db = ChatAssetActions.CreateDatabaseAt(path);

            // Contacts
            var vivian = ChatAssetActions.CreateContact(db, "薇薇安", isPlayer: false, autoCreateDirectChannel: false);
            var friendA = ChatAssetActions.CreateContact(db, "法厄同", isPlayer: false, autoCreateDirectChannel: false);
            var friendB = ChatAssetActions.CreateContact(db, "铃", isPlayer: false, autoCreateDirectChannel: false);

            // Stamps (JINE-style categories)
            var sOk = ChatAssetActions.CreateStamp(db, "好", "肯定");
            var sGreat = ChatAssetActions.CreateStamp(db, "太强了", "夸夸");
            var sCry = ChatAssetActions.CreateStamp(db, "嘤嘤", "撒娇");
            var sIgnore = ChatAssetActions.CreateStamp(db, "关我屁事", "敷衍");
            var sSorry = ChatAssetActions.CreateStamp(db, "抱歉", "道歉");
            var sLove = ChatAssetActions.CreateStamp(db, "永远爱你", "表白");

            // Channels: Direct + Group
            var chVivian = ChatAssetActions.CreateChannel(db, ChatChannelKind.Direct, "薇薇安", vivian);
            var chGroup = ChatAssetActions.CreateChannel(db, ChatChannelKind.Group, "反舌鸟摸鱼群", vivian);
            using (var chSo = new SerializedObject(chGroup))
            {
                var members = chSo.FindProperty("_members");
                members.ClearArray();
                AppendObj(members, db.PlayerContact);
                AppendObj(members, vivian);
                AppendObj(members, friendA);
                AppendObj(members, friendB);
                chSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // Thread 1: Direct chat with Vivian (3-choice + recall gag + stamp reply)
            var tVivian = ChatAssetActions.CreateThread(db, chVivian, "深夜摸鱼连发", autoDeliver: true);
            WriteMsg(tVivian, "root", vivian, "喂喂——你还没睡吧？", 0.5f);
            WriteMsg(tVivian, "root", vivian, "我刚刚看到桌面上开着好多窗口……", 0.9f);
            WriteMsg(tVivian, "root", vivian, "其实有点想找你聊聊天，就一会儿！", 0.8f, recallAfter: 0f);

            string optA = ChatAssetActions.AddChoice(tVivian, "root", "正想摸鱼呢，陪你聊！", true);
            string optB = ChatAssetActions.AddChoice(tVivian, "root", "我在赶工，等会找你", true);
            string optC = ChatAssetActions.AddChoice(tVivian, "root", "先发个表情包看看实力", true);
            SetEnding(tVivian, "root", ChatBlockEndingKind.WaitForChoice);

            var rootBlock = tVivian.FindBlock("root");
            string blkA = rootBlock.Choices[0].TargetBlockId;
            string blkB = rootBlock.Choices[1].TargetBlockId;
            string blkC = rootBlock.Choices[2].TargetBlockId;

            WriteMsg(tVivian, blkA, vivian, "嘿嘿，就知道你会秒回！", 0.6f);
            WriteMsg(tVivian, blkA, vivian, "那奖励你今天的好心情 +100！", 0.8f);
            WriteStampMsg(tVivian, blkA, vivian, sLove, 0.6f);

            WriteMsg(tVivian, blkB, vivian, "唔……好吧，辛苦了。", 0.8f);
            WriteMsg(tVivian, blkB, vivian, "其实我才没有很期待你秒回呢！！", 0.6f, recallAfter: 2.2f);
            WriteMsg(tVivian, blkB, vivian, "记得早点休息哦。", 1.0f);

            WriteMsg(tVivian, blkC, vivian, "好呀，那你先发一个贴纸给我看看！", 0.7f);
            SetEnding(tVivian, blkC, ChatBlockEndingKind.WaitForStamp);
            ChatAssetActions.AddStampRoute(tVivian, blkC, "表白/夸夸", ChatStampMatchMode.CategoryTag, true);
            ChatAssetActions.AddStampRoute(tVivian, blkC, "敷衍吐槽", ChatStampMatchMode.CategoryTag, true);
            ChatAssetActions.AddStampRoute(tVivian, blkC, "其他任意贴纸", ChatStampMatchMode.AnyFallback, true);
            var blockC = tVivian.FindBlock(blkC);
            using (var tSo = new SerializedObject(tVivian))
            {
                var blocks = tSo.FindProperty("_blocks");
                for (int i = 0; i < blocks.arraySize; i++)
                {
                    if (blocks.GetArrayElementAtIndex(i).FindPropertyRelative("_id").stringValue == blkC)
                    {
                        var routes = blocks.GetArrayElementAtIndex(i).FindPropertyRelative("_stampRoutes");
                        routes.GetArrayElementAtIndex(0).FindPropertyRelative("_categoryTag").stringValue = "表白";
                        routes.GetArrayElementAtIndex(1).FindPropertyRelative("_categoryTag").stringValue = "敷衍";
                        break;
                    }
                }
                tSo.ApplyModifiedPropertiesWithoutUndo();
            }
            WriteMsg(tVivian, blockC.StampRoutes[0].TargetBlockId, vivian, "诶诶诶？！突然发这种贴纸犯规啦！", 0.6f);
            WriteMsg(tVivian, blockC.StampRoutes[1].TargetBlockId, vivian, "居然发「关我屁事」……记仇了哼！", 0.6f);
            WriteMsg(tVivian, blockC.StampRoutes[2].TargetBlockId, vivian, "哈哈，收到啦！", 0.6f);

            // Thread 2: Group Chat (multiple members chiming in + 3-choice)
            var tGroup = ChatAssetActions.CreateThread(db, chGroup, "群聊·今晚吃什么", autoDeliver: true);
            WriteSystemMsg(tGroup, "root", "—— 今晚 21:30 ——");
            WriteMsg(tGroup, "root", friendB, "大伙今晚宵夜打算吃什么呀？", 0.9f);
            WriteMsg(tGroup, "root", friendA, "我投拉面一票，刚剪完片子快饿扁了。", 0.8f);
            WriteMsg(tGroup, "root", vivian, "我跟着大家就好，你觉得呢？", 0.7f);
            ChatAssetActions.AddChoice(tGroup, "root", "去吃拉面！", true);
            ChatAssetActions.AddChoice(tGroup, "root", "点烧烤外送吧", true);
            ChatAssetActions.AddChoice(tGroup, "root", "大家早点睡别吃宵夜了", true);
            SetEnding(tGroup, "root", ChatBlockEndingKind.WaitForChoice);
            var gRoot = tGroup.FindBlock("root");
            WriteMsg(tGroup, gRoot.Choices[0].TargetBlockId, friendA, "知音！！马上出发！", 0.5f);
            WriteMsg(tGroup, gRoot.Choices[0].TargetBlockId, vivian, "太好了，我也想喝热汤呢。", 0.6f);
            WriteMsg(tGroup, gRoot.Choices[1].TargetBlockId, friendB, "好耶！那我负责点单！", 0.6f);
            WriteMsg(tGroup, gRoot.Choices[2].TargetBlockId, friendA, "好残忍的提案……", 0.6f);
            WriteStampMsg(tGroup, gRoot.Choices[2].TargetBlockId, friendB, sCry, 0.5f);

            // Free Stamp Reactions for Vivian (Minamisan-style)
            var rLove = ChatAssetActions.CreateReaction(db, chVivian, "收到表白贴纸");
            SetReactionMatch(rLove, ChatStampMatchMode.CategoryTag, "表白", null);
            WriteReactionReply(rLove, vivian, "突然这么直球……我会害羞的啦。", 0.7f);
            WriteReactionStamp(rLove, vivian, sLove, 0.5f);

            var rDismiss = ChatAssetActions.CreateReaction(db, chVivian, "收到敷衍贴纸");
            SetReactionMatch(rDismiss, ChatStampMatchMode.CategoryTag, "敷衍", null);
            WriteReactionReply(rDismiss, vivian, "喂——敷衍太明显了吧！", 0.6f);

            var rAny = ChatAssetActions.CreateReaction(db, chVivian, "通用贴纸回应");
            SetReactionMatch(rAny, ChatStampMatchMode.AnyFallback, "", null);
            WriteReactionReply(rAny, vivian, "嗯嗯，收到了哦！", 0.6f);
            WriteReactionStamp(rAny, vivian, sGreat, 0.5f);

            AssetDatabase.SaveAssets();
            ChatEditorWindow.Open(db);
            Debug.Log($"[WWChat] 已创建示例聊天库：{path}，点击顶部「▶ 实时试播」即可直接体验！");
        }

        private static void AppendObj(SerializedProperty arr, Object obj)
        {
            if (!obj) return;
            int idx = arr.arraySize;
            arr.InsertArrayElementAtIndex(idx);
            arr.GetArrayElementAtIndex(idx).objectReferenceValue = obj;
        }

        private static void WriteMsg(ChatThread t, string blockId, ChatContact sender, string text, float delay, float recallAfter = 0f)
        {
            string id = ChatAssetActions.InsertBlockMessage(t, blockId, 999, sender, ChatMessageKind.Text);
            using var so = new SerializedObject(t);
            var msg = FindMsgProp(so, blockId, id);
            if (msg == null) return;
            msg.FindPropertyRelative("_text").stringValue = text;
            msg.FindPropertyRelative("_delaySeconds").floatValue = delay;
            msg.FindPropertyRelative("_recallAfterSeconds").floatValue = recallAfter;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteStampMsg(ChatThread t, string blockId, ChatContact sender, ChatStamp stamp, float delay)
        {
            string id = ChatAssetActions.InsertBlockMessage(t, blockId, 999, sender, ChatMessageKind.Stamp);
            using var so = new SerializedObject(t);
            var msg = FindMsgProp(so, blockId, id);
            if (msg == null) return;
            msg.FindPropertyRelative("_stamp").objectReferenceValue = stamp;
            msg.FindPropertyRelative("_delaySeconds").floatValue = delay;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteSystemMsg(ChatThread t, string blockId, string text)
        {
            string id = ChatAssetActions.InsertBlockMessage(t, blockId, 999, null, ChatMessageKind.SystemNotice);
            using var so = new SerializedObject(t);
            var msg = FindMsgProp(so, blockId, id);
            if (msg == null) return;
            msg.FindPropertyRelative("_text").stringValue = text;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnding(ChatThread t, string blockId, ChatBlockEndingKind ending)
        {
            using var so = new SerializedObject(t);
            var blocks = so.FindProperty("_blocks");
            for (int i = 0; i < blocks.arraySize; i++)
            {
                var b = blocks.GetArrayElementAtIndex(i);
                if (b.FindPropertyRelative("_id").stringValue == blockId)
                {
                    b.FindPropertyRelative("_endingKind").intValue = (int)ending;
                    break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReactionMatch(ChatReaction r, ChatStampMatchMode mode, string category, ChatStamp stamp)
        {
            using var so = new SerializedObject(r);
            so.FindProperty("_matchMode").intValue = (int)mode;
            so.FindProperty("_categoryTag").stringValue = category ?? "";
            so.FindProperty("_stamp").objectReferenceValue = stamp;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteReactionReply(ChatReaction r, ChatContact sender, string text, float delay)
        {
            string id = ChatAssetActions.InsertReactionReply(r, 999, sender, ChatMessageKind.Text);
            using var so = new SerializedObject(r);
            var arr = so.FindProperty("_replies");
            for (int i = 0; i < arr.arraySize; i++)
            {
                var m = arr.GetArrayElementAtIndex(i);
                if (m.FindPropertyRelative("_id").stringValue == id)
                {
                    m.FindPropertyRelative("_text").stringValue = text;
                    m.FindPropertyRelative("_delaySeconds").floatValue = delay;
                    break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteReactionStamp(ChatReaction r, ChatContact sender, ChatStamp stamp, float delay)
        {
            string id = ChatAssetActions.InsertReactionReply(r, 999, sender, ChatMessageKind.Stamp);
            using var so = new SerializedObject(r);
            var arr = so.FindProperty("_replies");
            for (int i = 0; i < arr.arraySize; i++)
            {
                var m = arr.GetArrayElementAtIndex(i);
                if (m.FindPropertyRelative("_id").stringValue == id)
                {
                    m.FindPropertyRelative("_stamp").objectReferenceValue = stamp;
                    m.FindPropertyRelative("_delaySeconds").floatValue = delay;
                    break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SerializedProperty FindMsgProp(SerializedObject so, string blockId, string msgId)
        {
            var blocks = so.FindProperty("_blocks");
            for (int i = 0; i < blocks.arraySize; i++)
            {
                var b = blocks.GetArrayElementAtIndex(i);
                if (b.FindPropertyRelative("_id").stringValue != blockId) continue;
                var msgs = b.FindPropertyRelative("_messages");
                for (int j = 0; j < msgs.arraySize; j++)
                {
                    var m = msgs.GetArrayElementAtIndex(j);
                    if (m.FindPropertyRelative("_id").stringValue == msgId)
                        return m;
                }
            }
            return null;
        }
    }
}
