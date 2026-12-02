using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WWDialogue;
using WWDialogue.Editor;

namespace WWDialogue.Tests.Editor
{
    public sealed class WWDialogueTests
    {
        private sealed class FakeConditions : IDialogueConditions
        {
            public readonly HashSet<string> Events = new(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, string> Flags = new(StringComparer.OrdinalIgnoreCase);
            public int Affinity;

            public bool IsEventCompleted(string key) => !string.IsNullOrWhiteSpace(key) && Events.Contains(key.Trim());
            public int GetAffinity(DialogueCharacter character) => Affinity;
            public bool MatchesCustomFlag(string key, string expectedValue) =>
                !string.IsNullOrWhiteSpace(key) &&
                Flags.TryGetValue(key.Trim(), out var v) &&
                string.Equals(v, expectedValue?.Trim(), StringComparison.OrdinalIgnoreCase);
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

        private DialogueDatabase BuildDatabase(out DialogueCharacter speaker, out DialogueEntry evtEntry, out DialogueEntry clickEntry)
        {
            var db = CreateSo<DialogueDatabase>();
            speaker = CreateSo<DialogueCharacter>();
            SetField(speaker, "_id", "char_vivian");
            SetField(speaker, "_displayName", "薇薇安");

            var conv1 = CreateSo<DialogueConversation>();
            SetField(conv1, "_id", "conv_fed");
            SetField(conv1, "_title", "投喂反应");
            var line1 = new DialogueLine(speaker, "谢谢你的压缩包！");
            SetField(line1, "_voiceCueId", "voice.vivian.thanks");
            SetField(line1, "_signalKey", "sig.vivian.happy");
            SetField(conv1, "_lines", new List<DialogueLine> { line1 });

            var conv2 = CreateSo<DialogueConversation>();
            SetField(conv2, "_id", "conv_click");
            SetField(conv2, "_title", "日常点击");
            var line2 = new DialogueLine(speaker, "点我干嘛？");
            SetField(conv2, "_lines", new List<DialogueLine> { line2 });

            evtEntry = new DialogueEntry();
            SetField(evtEntry, "_id", "entry_fed");
            SetField(evtEntry, "_owner", speaker);
            SetField(evtEntry, "_triggers", DialogueTrigger.Event);
            SetField(evtEntry, "_triggerEventKey", "pet.fed.zip_driver");
            SetField(evtEntry, "_priority", 200);
            SetField(evtEntry, "_playLimit", 1);
            SetField(evtEntry, "_conditions", new List<DialogueCondition>
            {
                DialogueCondition.CustomFlag("pet.form", "vivian_3d")
            });
            SetField(evtEntry, "_conversation", conv1);

            clickEntry = new DialogueEntry();
            SetField(clickEntry, "_id", "entry_click");
            SetField(clickEntry, "_owner", speaker);
            SetField(clickEntry, "_triggers", DialogueTrigger.Click);
            SetField(clickEntry, "_priority", 50);
            SetField(clickEntry, "_conversation", conv2);

            SetField(db, "_characters", new List<DialogueCharacter> { speaker });
            SetField(db, "_entries", new List<DialogueEntry> { clickEntry, evtEntry });
            return db;
        }

        [Test]
        public void EventTrigger_ConditionFiltering_Signal_And_ProgressRoundTrip()
        {
            var db = BuildDatabase(out var speaker, out _, out _);
            var conds = new FakeConditions();
            var service = new DialogueService(db, conds);

            string raisedSignal = null;
            DialogueEndReason? endReason = null;
            service.SignalRaised += (sig, _) => raisedSignal = sig;
            service.Ended += (_, _, reason) => endReason = reason;

            // Condition not satisfied yet -> NoMatch
            Assert.AreEqual(DialogueStartResult.NoMatch, service.RequestEvent("pet.fed.zip_driver", speaker));

            // Satisfy CustomFlag -> starts, raises signal, checks AudioCueId
            conds.Flags["pet.form"] = "vivian_3d";
            Assert.AreEqual(DialogueStartResult.Started, service.RequestEvent("pet.fed.zip_driver", speaker));
            Assert.IsTrue(service.IsPlaying);
            Assert.IsTrue(service.CurrentLine.HasAudio);
            Assert.AreEqual("voice.vivian.thanks", service.CurrentLine.VoiceCueId);

            // MarkCurrentLineDisplayed / Advance triggers signal & completion
            service.MarkCurrentLineDisplayed();
            Assert.AreEqual("sig.vivian.happy", raisedSignal);

            service.Advance();
            Assert.IsFalse(service.IsPlaying);
            Assert.AreEqual(DialogueEndReason.Completed, endReason);
            Assert.AreEqual(1, service.GetCompletionCount("entry_fed"));

            // PlayLimit == 1 prevents replay
            Assert.AreEqual(DialogueStartResult.NoMatch, service.RequestEvent("pet.fed.zip_driver", speaker));

            // Progress capture & restore into a new service instance
            var saved = service.CaptureProgress();
            var restoredService = new DialogueService(db, conds);
            restoredService.RestoreProgress(saved);
            Assert.AreEqual(1, restoredService.GetCompletionCount("entry_fed"));
            Assert.AreEqual(DialogueStartResult.NoMatch, restoredService.RequestEvent("pet.fed.zip_driver", speaker));
        }

        [Test]
        public void PriorityInterrupt_HigherPriorityEventInterruptsLowerClick()
        {
            var db = BuildDatabase(out var speaker, out _, out _);
            var conds = new FakeConditions();
            conds.Flags["pet.form"] = "vivian_3d";
            var service = new DialogueService(db, conds);

            Assert.AreEqual(DialogueStartResult.Started, service.RequestInteraction(speaker, DialogueTrigger.Click));
            Assert.AreEqual("entry_click", service.ActiveProgressId);

            Assert.AreEqual(DialogueStartResult.Started, service.RequestEvent("pet.fed.zip_driver", speaker));
            Assert.AreEqual("entry_fed", service.ActiveProgressId);
        }

        [Test]
        public void Validator_FlagsMissingEventKeyAndSelfCondition()
        {
            var db = BuildDatabase(out _, out var evtEntry, out _);
            SetField(evtEntry, "_triggerEventKey", "");
            SetField(evtEntry, "_conditions", new List<DialogueCondition>
            {
                DialogueCondition.EntryCompleted("entry_fed")
            });

            var issues = DialogueDatabaseValidator.Validate(db);
            Assert.IsTrue(issues.Exists(i => i.Severity == MessageType.Warning && i.Message.Contains("触发事件键")));
            Assert.IsTrue(issues.Exists(i => i.Severity == MessageType.Error && i.Message.Contains("指向自身")));
        }
    }
}
