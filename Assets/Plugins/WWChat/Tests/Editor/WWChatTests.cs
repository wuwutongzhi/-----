using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WWChat;
using WWChat.Editor;

namespace WWChat.Tests.Editor
{
    public sealed class WWChatTests
    {
        private sealed class FakeAudioPlayer : IChatAudioPlayer
        {
            public readonly List<(string cueId, AudioClip clip)> Played = new();
            public void PlayMessageSfx(string cueId, AudioClip fallbackClip, ChatChannel channel) =>
                Played.Add((cueId, fallbackClip));
        }

        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
                if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        private T CreateSo<T>() where T : ScriptableObject
        {
            var obj = ScriptableObject.CreateInstance<T>();
            _created.Add(obj);
            return obj;
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, $"Missing field {name} on {target.GetType().Name}");
            f.SetValue(target, value);
        }

        private ChatDatabase BuildDatabase(out ChatChannel channel, out ChatThread evtThread)
        {
            var db = CreateSo<ChatDatabase>();

            var player = CreateSo<ChatContact>();
            SetField(player, "_id", "contact_player");
            SetField(player, "_displayName", "玩家");
            SetField(player, "_isPlayer", true);

            var npc = CreateSo<ChatContact>();
            SetField(npc, "_id", "contact_vivian");
            SetField(npc, "_displayName", "薇薇安");
            SetField(npc, "_isPlayer", false);

            channel = CreateSo<ChatChannel>();
            SetField(channel, "_id", "ch_vivian");
            SetField(channel, "_kind", ChatChannelKind.Direct);
            SetField(channel, "_primaryContact", npc);
            SetField(channel, "_unlockedByDefault", true);

            var attachMsg = new ChatMessageNode();
            SetField(attachMsg, "_id", "msg_attach");
            SetField(attachMsg, "_kind", ChatMessageKind.Attachment);
            SetField(attachMsg, "_sender", npc);
            SetField(attachMsg, "_delaySeconds", 0f);
            SetField(attachMsg, "_soundCueId", "ui.chat.notify");
            SetField(attachMsg, "_attachment", new ChatAttachmentData("zip_vivian_driver", "薇薇安驱动包.zip", "2.4 MB", "zip"));
            SetField(attachMsg, "_effects", new List<ChatEffect>
            {
                ChatEffect.SetFlag("received_driver", "true"),
                ChatEffect.EmitSignal("chat.sent_driver", "zip_vivian_driver")
            });

            var choice = new ChatChoiceOption();
            SetField(choice, "_id", "opt_thanks");
            SetField(choice, "_buttonLabel", "收到！");
            SetField(choice, "_targetBlockId", "");

            var rootBlock = new ChatBlock();
            SetField(rootBlock, "_id", "root");
            SetField(rootBlock, "_messages", new List<ChatMessageNode> { attachMsg });
            SetField(rootBlock, "_endingKind", ChatBlockEndingKind.WaitForChoice);
            SetField(rootBlock, "_choices", new List<ChatChoiceOption> { choice });

            evtThread = CreateSo<ChatThread>();
            SetField(evtThread, "_id", "thread_driver");
            SetField(evtThread, "_title", "收到驱动包");
            SetField(evtThread, "_channel", channel);
            SetField(evtThread, "_priority", 100);
            SetField(evtThread, "_playLimit", 1);
            SetField(evtThread, "_triggerEventKey", "pet.fed.zip_pixel_person");
            SetField(evtThread, "_conditions", new List<ChatCondition>
            {
                ChatCondition.FlagEquals("pet.form", "pixel_person")
            });
            SetField(evtThread, "_blocks", new List<ChatBlock> { rootBlock });

            SetField(db, "_contacts", new List<ChatContact> { player, npc });
            SetField(db, "_channels", new List<ChatChannel> { channel });
            SetField(db, "_threads", new List<ChatThread> { evtThread });
            return db;
        }

        [Test]
        public void TryTriggerEvent_DeliversAttachment_RoutesAudioCue_And_PersistsRoundTrip()
        {
            var db = BuildDatabase(out var channel, out _);
            var ctx = new InMemoryChatContext();
            var audio = new FakeAudioPlayer();
            var service = new ChatService(db, ctx) { AudioPlayer = audio };

            string emittedSignal = null;
            string emittedPayload = null;
            service.SignalEmitted += (k, p, _) => { emittedSignal = k; emittedPayload = p; };

            // Condition unmet -> does not trigger
            Assert.AreEqual(0, service.TryTriggerEvent("pet.fed.zip_pixel_person"));

            // Satisfy flag -> triggers immediately
            ctx.SetFlag("pet.form", "pixel_person");
            Assert.AreEqual(1, service.TryTriggerEvent("pet.fed.zip_pixel_person"));

            // Advance one tick so 0s delay message delivers
            service.Tick(0.05f);

            var state = service.GetChannelState(channel);
            Assert.AreEqual(1, state.Messages.Count);
            var msg = state.Messages[0];
            Assert.AreEqual(ChatMessageKind.Attachment, msg.Kind);
            Assert.AreEqual("zip_vivian_driver", msg.Attachment.Key);
            Assert.AreEqual("薇薇安驱动包.zip", msg.Attachment.Title);
            Assert.IsTrue(msg.PreviewSummary.Contains("薇薇安驱动包.zip"));

            Assert.AreEqual(1, audio.Played.Count);
            Assert.AreEqual("ui.chat.notify", audio.Played[0].cueId);
            Assert.AreEqual("chat.sent_driver", emittedSignal);
            Assert.AreEqual("zip_vivian_driver", emittedPayload);
            Assert.IsTrue(ctx.MatchesFlag("received_driver", "true"));
            Assert.AreEqual(ChatWaitMode.WaitingForChoice, state.WaitMode);

            // Capture and restore into fresh ChatService
            var saved = service.CaptureState();
            var restored = new ChatService(db, new InMemoryChatContext());
            restored.RestoreState(saved);
            var restoredState = restored.GetChannelState(channel);
            Assert.AreEqual(1, restoredState.Messages.Count);
            Assert.AreEqual(ChatMessageKind.Attachment, restoredState.Messages[0].Kind);
            Assert.AreEqual("zip_vivian_driver", restoredState.Messages[0].Attachment.Key);
            Assert.AreEqual("薇薇安驱动包.zip", restoredState.Messages[0].Attachment.Title);

            // Submitting choice finishes thread and increments completion count
            Assert.IsTrue(restored.SubmitChoice(channel.Id, "opt_thanks"));
            Assert.AreEqual(1, restored.GetThreadCompletionCount("thread_driver"));
        }

        [Test]
        public void Validator_DetectsEmptyAttachmentMessage()
        {
            var db = BuildDatabase(out _, out var thread);
            var msg = thread.Blocks[0].Messages[0];
            SetField(msg, "_attachment", new ChatAttachmentData("", ""));

            var issues = ChatDatabaseValidator.Validate(db);
            Assert.IsTrue(issues.Exists(i => i.Severity == MessageType.Warning && i.Message.Contains("附件")));
        }
    }
}
