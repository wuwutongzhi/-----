using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;
using WWSave;

namespace WWSave.Tests.Editor
{
    public sealed class WWSaveTests
    {
        private string _tempDir;

        [Serializable]
        private sealed class CounterDto
        {
            public int Value;
            public string Label;
        }

        private sealed class CounterStore : ISaveable<CounterDto>, IVersionedSaveable, IPostRestorable
        {
            private readonly List<string> _log;
            public string SaveId { get; }
            public int DataVersion { get; }
            public int Value { get; set; }
            public string Label { get; set; }

            public CounterStore(string id, int version, List<string> log, int initialValue = 0, string initialLabel = "init")
            {
                SaveId = id;
                DataVersion = version;
                _log = log;
                Value = initialValue;
                Label = initialLabel;
            }

            public CounterDto CaptureState() => new() { Value = Value, Label = Label };

            public void RestoreState(CounterDto state)
            {
                Value = state?.Value ?? 0;
                Label = state?.Label ?? string.Empty;
                _log?.Add($"restore:{SaveId}:{Value}");
            }

            public void OnAfterRestore() => _log?.Add($"post:{SaveId}:{Value}");
        }

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "WWSaveTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        private static IEnumerator WaitTask(Task task)
        {
            while (!task.IsCompleted)
                yield return null;
            if (task.IsFaulted)
                throw task.Exception.GetBaseException();
        }

        [UnityTest]
        public IEnumerator SaveLoad_And_PostRestoreOrder_Works()
        {
            var log = new List<string>();
            var system = new SaveSystem(_tempDir);
            var a = new CounterStore("store_a", 1, log, initialValue: 1, initialLabel: "a0");
            var b = new CounterStore("store_b", 1, log, initialValue: 2, initialLabel: "b0");
            using var regA = system.Register(a);
            using var regB = system.Register(b);

            a.Value = 42;
            a.Label = "saved";
            b.Value = 99;

            var saveTask = system.SaveAsync("slot1", "Test Slot");
            yield return WaitTask(saveTask);
            Assert.IsTrue(saveTask.Result.Success, saveTask.Result.Message);

            a.Value = 0;
            b.Value = 0;
            log.Clear();

            var loadTask = system.LoadAsync("slot1");
            yield return WaitTask(loadTask);
            Assert.IsTrue(loadTask.Result.Success, loadTask.Result.Message);
            Assert.AreEqual(42, a.Value);
            Assert.AreEqual("saved", a.Label);
            Assert.AreEqual(99, b.Value);

            // All RestoreState calls must happen before any OnAfterRestore call.
            int lastRestore = log.FindLastIndex(s => s.StartsWith("restore:"));
            int firstPost = log.FindIndex(s => s.StartsWith("post:"));
            Assert.Greater(firstPost, lastRestore);
        }

        [UnityTest]
        public IEnumerator Migration_UpgradesData_And_StartNewGame_ResetsToInitial()
        {
            var systemV1 = new SaveSystem(_tempDir);
            var v1 = new CounterStore("progress", 1, null, initialValue: 1, initialLabel: "v1");
            using (systemV1.Register(v1))
            {
                v1.Value = 5;
                v1.Label = "old";
                var savedTask = systemV1.SaveAsync("migrate_slot");
                yield return WaitTask(savedTask);
                Assert.IsTrue(savedTask.Result.Success, savedTask.Result.Message);
            }

            var systemV2 = new SaveSystem(_tempDir);
            systemV2.Migrations.Register("progress", 1, token =>
            {
                var obj = (JObject)token;
                obj["Value"] = ((int)obj["Value"]) * 10;
                obj["Label"] = (string)obj["Label"] + "_v2";
                return obj;
            });

            var v2 = new CounterStore("progress", 2, null, initialValue: 7, initialLabel: "fresh");
            using (systemV2.Register(v2))
            {
                var loadedTask = systemV2.LoadAsync("migrate_slot");
                yield return WaitTask(loadedTask);
                Assert.IsTrue(loadedTask.Result.Success, loadedTask.Result.Message);
                Assert.AreEqual(50, v2.Value);
                Assert.AreEqual("old_v2", v2.Label);

                var resetTask = systemV2.StartNewGameAsync();
                yield return WaitTask(resetTask);
                Assert.IsTrue(resetTask.Result.Success, resetTask.Result.Message);
                Assert.AreEqual(7, v2.Value);
                Assert.AreEqual("fresh", v2.Label);
            }
        }

        [UnityTest]
        public IEnumerator CorruptMainSlot_FallsBackToBackup()
        {
            var system = new SaveSystem(_tempDir);
            var store = new CounterStore("counter", 1, null);
            using var reg = system.Register(store);

            store.Value = 10;
            var save1 = system.SaveAsync("s1");
            yield return WaitTask(save1);
            Assert.IsTrue(save1.Result.Success);

            store.Value = 20;
            var save2 = system.SaveAsync("s1");
            yield return WaitTask(save2);
            Assert.IsTrue(save2.Result.Success);

            // Corrupt main file; backup still holds Value == 10.
            File.WriteAllText(Path.Combine(_tempDir, "slot-s1.json"), "{ corrupted json !!!");

            store.Value = 0;
            var loadedTask = system.LoadAsync("s1");
            yield return WaitTask(loadedTask);
            Assert.IsTrue(loadedTask.Result.Success, loadedTask.Result.Message);
            Assert.IsTrue(loadedTask.Result.Value.FromBackup);
            Assert.AreEqual(10, store.Value);
        }

        [UnityTest]
        public IEnumerator SettingsStore_RoundTrip_And_BackupFallback()
        {
            var settings = new SettingsStore(_tempDir);
            var set1 = settings.SetAsync("volume", 0.75f);
            yield return WaitTask(set1);
            var set2 = settings.SetAsync("volume", 0.50f);
            yield return WaitTask(set2);

            var get1 = settings.GetAsync("volume", 1f);
            yield return WaitTask(get1);
            Assert.AreEqual(0.50f, get1.Result, 0.001f);

            File.WriteAllText(Path.Combine(_tempDir, "settings.json"), "not valid json");
            var get2 = settings.GetAsync("volume", 1f);
            yield return WaitTask(get2);
            Assert.AreEqual(0.75f, get2.Result, 0.001f);
        }
    }
}
