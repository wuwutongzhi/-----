using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WWEvent.Editor;

namespace WWEvent.Tests
{
    public sealed class WWEventTests
    {
        private readonly struct SampleStructEvent
        {
            public readonly int Value;
            public SampleStructEvent(int value) => Value = value;
        }

        [Test]
        public void PublishAndSubscribeStrongTyped_DeliversAndDisposesCleanly()
        {
            using var bus = new EventBus();
            int received = 0;
            var sub = bus.Subscribe<SampleStructEvent>(evt => received += evt.Value);

            bus.Publish(new SampleStructEvent(7));
            Assert.AreEqual(7, received);

            sub.Dispose();
            bus.Publish(new SampleStructEvent(5));
            Assert.AreEqual(7, received);
        }

        [Test]
        public void EmitSignal_TriggersCatalogReactionRule_AndStopsCycles()
        {
            var catalog = ScriptableObject.CreateInstance<EventCatalog>();
            catalog.SetEntries(
                new[]
                {
                    new EventDefinition("sig.a", "Signal A", EventKind.Signal),
                    new EventDefinition("sig.b", "Signal B", EventKind.Signal)
                },
                new[]
                {
                    new EventReactionRule("r1", "sig.a", "sig.b", enabled: true, forwardPayload: true),
                    new EventReactionRule("r2", "sig.b", "sig.a", enabled: true, forwardPayload: true)
                });

            using var bus = new EventBus(catalog: catalog);
            var seen = new List<GameSignalEvent>();
            using var sub = bus.SubscribeAllSignals(evt => seen.Add(evt));

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("MaxHopDepth"));
            bus.EmitSignal("sig.a", "UnitTest", "hello");

            Assert.GreaterOrEqual(seen.Count, 2);
            Assert.AreEqual("sig.a", seen[0].Key);
            Assert.AreEqual("sig.b", seen[1].Key);
            Assert.AreEqual("hello", seen[1].Payload);
            Assert.LessOrEqual(seen.Max(s => s.HopDepth), EventBus.MaxHopDepth);

            Object.DestroyImmediate(catalog);
        }

        [Test]
        public void EventMonitor_RecordsAndFiresLiveSignals()
        {
            EventMonitor.Clear();
            using var bus = new EventBus();
            var captured = new List<GameSignalEvent>();
            using var sub = bus.SubscribeSignal("pet.fed.test_zip", evt => captured.Add(evt));

            bool fired = EventMonitor.TryFireSignal("pet.fed.test_zip", "file_123", "TestRunner");
            Assert.IsTrue(fired);
            Assert.AreEqual(1, captured.Count);
            Assert.AreEqual("file_123", captured[0].Payload);

            var records = EventMonitor.Records;
            Assert.IsTrue(records.Any(r => r.IsSignal && r.Key == "pet.fed.test_zip" && r.Payload == "file_123"));
        }

        [Test]
        public void StateBlackboard_SupportsDynamicReadOnlyProvidersAndMutableFallback()
        {
            var bb = new StateBlackboard();
            string form = "pixel_block";
            int day = 1;
            var unlocked = new HashSet<string> { "chat" };

            bb.RegisterFlagProvider("pet.form", () => form);
            bb.RegisterFlagPrefixProvider("app.unlocked.", id => unlocked.Contains(id) ? "true" : "false");
            bb.RegisterStatProvider("story.day", () => day);
            bb.RegisterEventCompletedChecker(key => key == "story.milestone.intro");

            Assert.IsTrue(bb.MatchesFlag("pet.form", "pixel_block"));
            Assert.IsTrue(bb.HasFlag("app.unlocked.chat"));
            Assert.IsFalse(bb.HasFlag("app.unlocked.stage"));
            Assert.AreEqual(1, bb.GetStat("story.day"));
            Assert.IsTrue(bb.IsEventCompleted("story.milestone.intro"));

            form = "vivian_3d";
            day = 3;
            Assert.IsTrue(bb.MatchesFlag("pet.form", "vivian_3d"));
            Assert.AreEqual(3, bb.GetStat("story.day"));

            bb.SetFlag("custom.mood", "happy");
            Assert.IsTrue(bb.MatchesFlag("custom.mood", "happy"));
            bb.AddStat("vivian.affinity", 10);
            Assert.AreEqual(10, bb.GetStat("vivian.affinity"));
        }

        [Test]
        public void Validator_DetectsDuplicatesCyclesAndDeadReferences()
        {
            var catalog = ScriptableObject.CreateInstance<EventCatalog>();
            catalog.SetEntries(
                new[]
                {
                    new EventDefinition("dup.key", "First", EventKind.Event),
                    new EventDefinition("dup.key", "Duplicate", EventKind.Event),
                    new EventDefinition("orphan.listen", "Orphan", EventKind.Signal)
                },
                new[]
                {
                    new EventReactionRule("cycle1", "dup.key", "dup.key", enabled: true)
                });

            var usages = new List<EventReferenceUsage>
            {
                new("orphan.listen", EventReferenceDirection.Listen, "WWDialogue", "TestDb", "listener"),
                new("missing.key", EventReferenceDirection.Emit, "WWChat", "TestDb", "emitter")
            };

            var issues = EventCatalogValidator.Validate(catalog, usages);
            Assert.IsTrue(issues.Any(i => i.Severity == MessageType.Error && i.Key == "dup.key"));
            Assert.IsTrue(issues.Any(i => i.Severity == MessageType.Error && i.Message.Contains("闭环")));
            Assert.IsTrue(issues.Any(i => i.Severity == MessageType.Warning && i.Key == "missing.key"));
            Assert.IsTrue(issues.Any(i => i.Severity == MessageType.Warning && i.Key == "orphan.listen"));

            Object.DestroyImmediate(catalog);
        }
    }
}
