using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WWEvent;
using WWSave;

namespace DesktopGame.Tests.Editor
{
    public sealed class DesktopPetGrowthTests
    {
        private string _tempDir;
        private GameSaveManager _saveManager;
        private PetStateStore _petState;
        private ComputerFileSystemStore _fileSystem;
        private DesktopPetGrowthCatalog _catalog;
        private EventBus _eventBus;
        private DesktopPetGrowth _growth;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "DesktopGameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _saveManager = new GameSaveManager(_tempDir);
            _petState = new PetStateStore(_saveManager);
            _fileSystem = new ComputerFileSystemStore(_saveManager);
            _catalog = ScriptableObject.CreateInstance<DesktopPetGrowthCatalog>();
            _eventBus = new EventBus();
            _growth = new DesktopPetGrowth(_petState, _fileSystem, _catalog, _eventBus);
        }

        [TearDown]
        public void TearDown()
        {
            _eventBus?.Dispose();
            _fileSystem?.Dispose();
            _petState?.Dispose();
            if (_catalog != null)
                UnityEngine.Object.DestroyImmediate(_catalog);

            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [UnityTest]
        public IEnumerator FeedAsync_RejectsNonArchiveAndUnknownItem() => UniTask.ToCoroutine(async () =>
        {
            var txt = await _fileSystem.CreateTextFileAsync(ComputerFileSystemStore.DesktopId, "note", "hi");
            Assert.IsTrue(_fileSystem.TryGetFile(txt.Id, out var txtEntry));
            var nonArchiveResult = await _growth.FeedAsync(txtEntry);
            Assert.IsFalse(nonArchiveResult.Accepted);

            var unknownZip = await _fileSystem.CreateArchiveAsync(
                ComputerFileSystemStore.DesktopId,
                "unknown",
                "recipe_x",
                "summary",
                itemId: "zip_unconfigured");
            Assert.IsTrue(_fileSystem.TryGetFile(unknownZip.Id, out var unknownEntry));
            var unknownResult = await _growth.FeedAsync(unknownEntry);
            Assert.IsFalse(unknownResult.Accepted);
        });

        [UnityTest]
        public IEnumerator FeedAsync_EnforcesRequiredForm_AndUnlocksFormSpeechSkillConsumingArchive() => UniTask.ToCoroutine(async () =>
        {
            _catalog.FeedRules.Add(new PetFeedRule
            {
                ArchiveItemId = "zip_vivian_only",
                RequiredFormId = DesktopPetGrowthCatalog.VivianId,
                ConsumeOnFeed = true,
                Effects = new List<PetGrowthEffect>
                {
                    new() { Kind = PetGrowthEffectKind.Skill, TargetId = "make_number_game" }
                }
            });
            _catalog.FeedRules.Add(new PetFeedRule
            {
                ArchiveItemId = "zip_pixel_starter",
                ConsumeOnFeed = true,
                Effects = new List<PetGrowthEffect>
                {
                    new() { Kind = PetGrowthEffectKind.Form, TargetId = DesktopPetGrowthCatalog.PixelId },
                    new() { Kind = PetGrowthEffectKind.SpeechStyle, TargetId = "first_words" },
                    new() { Kind = PetGrowthEffectKind.Skill, TargetId = "make_number_game" }
                }
            });

            var gatedZip = await _fileSystem.CreateArchiveAsync(
                ComputerFileSystemStore.DesktopId,
                "gated",
                "r_gated",
                "summary",
                itemId: "zip_vivian_only");
            Assert.IsTrue(_fileSystem.TryGetFile(gatedZip.Id, out var gatedEntry));
            var gatedResult = await _growth.FeedAsync(gatedEntry);
            Assert.IsFalse(gatedResult.Accepted);

            var starterZip = await _fileSystem.CreateArchiveAsync(
                ComputerFileSystemStore.DesktopId,
                "starter",
                "r_starter",
                "summary",
                itemId: "zip_pixel_starter");
            Assert.IsTrue(_fileSystem.TryGetFile(starterZip.Id, out var starterEntry));

            PetArchiveFedEvent? fedEvent = null;
            PetFormChangedEvent? formEvent = null;
            var signals = new List<string>();
            using var subFed = _eventBus.Subscribe<PetArchiveFedEvent>(e => fedEvent = e);
            using var subForm = _eventBus.Subscribe<PetFormChangedEvent>(e => formEvent = e);
            using var subSig = _eventBus.SubscribeAllSignals(s => signals.Add(s.Key));

            var feedResult = await _growth.FeedAsync(starterEntry);
            Assert.IsTrue(feedResult.Accepted, feedResult.Message);
            Assert.IsTrue(feedResult.EvolvedForm);
            Assert.AreEqual(DesktopPetGrowthCatalog.PixelId, _growth.ActiveForm.Id);
            Assert.AreEqual("first_words", _growth.State.SpeechStyleId);
            CollectionAssert.Contains(_growth.State.UnlockedForms, DesktopPetGrowthCatalog.PixelId);
            CollectionAssert.Contains(_growth.State.LearnedSkills, "make_number_game");
            Assert.IsFalse(_fileSystem.TryGetFile(starterZip.Id, out _), "Consumed archive should be removed.");

            Assert.IsTrue(fedEvent.HasValue);
            Assert.IsTrue(formEvent.HasValue);
            Assert.IsTrue(formEvent.Value.IsNewUnlock);
            Assert.AreEqual(DesktopPetGrowthCatalog.PixelId, formEvent.Value.NewFormId);
            CollectionAssert.Contains(signals, DesktopEventKeys.PetEvolved(DesktopPetGrowthCatalog.PixelId));
            CollectionAssert.Contains(signals, DesktopEventKeys.PetFed("zip_pixel_starter"));
            CollectionAssert.Contains(signals, DesktopEventKeys.PetFedAny);

            // Re-feeding already learned rule must be rejected
            var duplicateZip = await _fileSystem.CreateArchiveAsync(
                ComputerFileSystemStore.DesktopId,
                "starter_dup",
                "r_starter",
                "summary",
                itemId: "zip_pixel_starter");
            Assert.IsTrue(_fileSystem.TryGetFile(duplicateZip.Id, out var dupEntry));
            var dupResult = await _growth.FeedAsync(dupEntry);
            Assert.IsFalse(dupResult.Accepted);
            Assert.IsTrue(_fileSystem.TryGetFile(duplicateZip.Id, out _), "Rejected duplicate archive should not be consumed.");

            // SelectFormAsync switches back to unlocked block form, but rejects locked vivian form
            bool switched = await _growth.SelectFormAsync(DesktopPetGrowthCatalog.BlockId);
            Assert.IsTrue(switched);
            Assert.AreEqual(DesktopPetGrowthCatalog.BlockId, _growth.ActiveForm.Id);
            Assert.IsFalse(await _growth.SelectFormAsync(DesktopPetGrowthCatalog.VivianId));
        });

        [UnityTest]
        public IEnumerator FeedAsync_SaveFailure_DoesNotLeakIntoAdjacentQueuedSaves() => UniTask.ToCoroutine(async () =>
        {
            _catalog.FeedRules.Add(new PetFeedRule
            {
                ArchiveItemId = "zip_pixel_starter",
                ConsumeOnFeed = true,
                Effects = new List<PetGrowthEffect>
                {
                    new() { Kind = PetGrowthEffectKind.Form, TargetId = DesktopPetGrowthCatalog.PixelId }
                }
            });
            var folder = await _fileSystem.CreateFolderAsync(ComputerFileSystemStore.DocumentsId, "Feed source");
            var archive = await _fileSystem.CreateArchiveAsync(folder.Id, "starter", "recipe", "summary", itemId: "zip_pixel_starter");
            Assert.IsTrue(_fileSystem.TryGetFile(archive.Id, out var entry));

            var probe = new SaveCaptureProbe();
            using var registration = _saveManager.Register(probe);
            probe.ExpectFailure("desktop pet growth");
            UniTask<SaveResult<SaveSlot>> beforeFeed = default;
            UniTask<PetFeedResult> feeding = default;
            UniTask<SaveResult<SaveSlot>> afterFeed = default;
            UniTask<bool> folderDeletion = default;
            probe.OnCapture = () =>
            {
                switch (probe.CaptureCount)
                {
                    case 2: // Queue all three operations behind this capture.
                        beforeFeed = _saveManager.SaveToManualSlotAsync(0);
                        feeding = _growth.FeedAsync(entry);
                        afterFeed = _saveManager.SaveToManualSlotAsync(1);
                        break;
                    case 4: // Delete the original parent after the archive has been reserved.
                        folderDeletion = _fileSystem.DeleteFolderAsync(folder.Id);
                        probe.FailCapture();
                        break;
                }
            };

            var initial = await _saveManager.SaveToManualSlotAsync(2);
            Assert.IsTrue(initial.Success, initial.Message);
            Assert.IsTrue((await beforeFeed).Success);
            Assert.IsFalse((await feeding).Accepted);
            Assert.IsTrue((await afterFeed).Success);
            Assert.IsTrue(await folderDeletion);
            Assert.AreEqual(DesktopPetGrowthCatalog.BlockId, _growth.State.FormId);
            Assert.IsFalse(_fileSystem.FolderExists(folder.Id));
            Assert.IsTrue(_fileSystem.TryGetFile(archive.Id, out var restored));
            Assert.AreEqual(ComputerFileSystemStore.DesktopId, restored.ParentId);

            Assert.IsTrue(await _saveManager.LoadSlotAsync(GameSaveManager.GetManualSlotId(0)));
            Assert.AreEqual(DesktopPetGrowthCatalog.BlockId, _growth.State.FormId);
            Assert.IsTrue(_fileSystem.TryGetFile(archive.Id, out var earlier));
            Assert.AreEqual(folder.Id, earlier.ParentId);

            Assert.IsTrue(await _saveManager.LoadSlotAsync(GameSaveManager.GetManualSlotId(1)));
            Assert.AreEqual(DesktopPetGrowthCatalog.BlockId, _growth.State.FormId);
            Assert.IsTrue(_fileSystem.TryGetFile(archive.Id, out var later));
            Assert.AreEqual(ComputerFileSystemStore.DesktopId, later.ParentId);
        });
    }
}
