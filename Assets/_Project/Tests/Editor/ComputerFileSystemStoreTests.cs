using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WWSave;

namespace DesktopGame.Tests.Editor
{
    public sealed class ComputerFileSystemStoreTests
    {
        private string _tempDir;
        private GameSaveManager _saveManager;
        private ComputerFileSystemStore _store;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "DesktopGameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _saveManager = new GameSaveManager(_tempDir);
            _store = new ComputerFileSystemStore(_saveManager);
        }

        [TearDown]
        public void TearDown()
        {
            _store?.Dispose();
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [Test]
        public void FileExtensions_NormalizeResolveSplitAndBadge_BehaveConsistently()
        {
            Assert.AreEqual(".txt", ComputerFileExtensions.NormalizeExtension(" TXT "));
            Assert.AreEqual(string.Empty, ComputerFileExtensions.NormalizeExtension("   "));

            Assert.AreEqual(ComputerFileKind.Text, ComputerFileExtensions.ResolveKind("txt"));
            Assert.AreEqual(ComputerFileKind.Story, ComputerFileExtensions.ResolveKind(".story"));
            Assert.AreEqual(ComputerFileKind.Image, ComputerFileExtensions.ResolveKind(".png"));
            Assert.AreEqual(ComputerFileKind.Video, ComputerFileExtensions.ResolveKind(".mp4"));
            Assert.AreEqual(ComputerFileKind.Archive, ComputerFileExtensions.ResolveKind(".zip"));
            Assert.AreEqual(ComputerFileKind.Model, ComputerFileExtensions.ResolveKind(".fbx"));
            Assert.AreEqual(ComputerFileKind.Action, ComputerFileExtensions.ResolveKind(".act"));
            Assert.AreEqual(ComputerFileKind.Material, ComputerFileExtensions.ResolveKind(".mat"));
            Assert.AreEqual(ComputerFileKind.Corrupted, ComputerFileExtensions.ResolveKind(".xyz"));

            ComputerFileExtensions.SplitFileName("notes.v1.story", ".txt", out string baseName, out string ext);
            Assert.AreEqual("notes.v1", baseName);
            Assert.AreEqual(".story", ext);

            ComputerFileExtensions.SplitFileName("plainName", ".txt", out baseName, out ext);
            Assert.AreEqual("plainName", baseName);
            Assert.AreEqual(".txt", ext);

            Assert.AreEqual("STORY", ComputerFileExtensions.GetBadgeText(".story"));
            Assert.AreEqual("???", ComputerFileExtensions.GetBadgeText(""));
        }

        [UnityTest]
        public IEnumerator FolderCrudAndHierarchyMoveGuards_WorkAsExpected() => UniTask.ToCoroutine(async () =>
        {
            var parent = await _store.CreateFolderAsync(ComputerFileSystemStore.DocumentsId, "Work");
            Assert.IsNotNull(parent);
            Assert.AreEqual("Work", parent.Name);

            var child = await _store.CreateFolderAsync(parent.Id, "Sub");
            Assert.IsNotNull(child);

            Assert.IsFalse(_store.CanMoveFolder(parent.Id, parent.Id));
            Assert.IsFalse(_store.CanMoveFolder(parent.Id, child.Id));
            Assert.IsTrue(_store.CanMoveFolder(child.Id, ComputerFileSystemStore.DesktopId));

            var renameResult = await _store.RenameFolderAsync(child.Id, "RenamedSub");
            Assert.AreEqual(ComputerRenameResult.Success, renameResult);
            Assert.IsTrue(_store.TryGetFolder(child.Id, out var childEntry));
            Assert.AreEqual("RenamedSub", childEntry.Name);

            bool moved = await _store.MoveFolderAsync(child.Id, ComputerFileSystemStore.DownloadsId);
            Assert.IsTrue(moved);
            Assert.IsTrue(_store.TryGetFolder(child.Id, out childEntry));
            Assert.AreEqual(ComputerFileSystemStore.DownloadsId, childEntry.ParentId);

            bool deleted = await _store.DeleteFolderAsync(parent.Id);
            Assert.IsTrue(deleted);
            Assert.IsFalse(_store.FolderExists(parent.Id));
        });

        [UnityTest]
        public IEnumerator RenameFileAsync_LosslesslyMorphsAcrossExtensionsAndCorruptedState() => UniTask.ToCoroutine(async () =>
        {
            var created = await _store.CreateTextFileAsync(
                ComputerFileSystemStore.DocumentsId,
                "secret",
                "hello world");

            Assert.AreEqual(ComputerRenameResult.Success, await _store.RenameFileAsync(created.Id, "secret.story"));
            Assert.IsTrue(_store.TryGetFile(created.Id, out var entry));
            Assert.AreEqual(ComputerFileKind.Story, entry.Kind);
            Assert.AreEqual("hello world", entry.Content);

            Assert.AreEqual(ComputerRenameResult.Success, await _store.RenameFileAsync(created.Id, "secret.badext"));
            Assert.IsTrue(_store.TryGetFile(created.Id, out entry));
            Assert.AreEqual(ComputerFileKind.Corrupted, entry.Kind);

            Assert.AreEqual(ComputerRenameResult.Success, await _store.RenameFileAsync(created.Id, "secret.txt"));
            Assert.IsTrue(_store.TryGetFile(created.Id, out entry));
            Assert.AreEqual(ComputerFileKind.Text, entry.Kind);
            Assert.AreEqual("hello world", entry.Content);
        });

        [UnityTest]
        public IEnumerator ClipboardCopyAndCutPaste_DuplicatesOrMovesFile() => UniTask.ToCoroutine(async () =>
        {
            var file = await _store.CreateTextFileAsync(ComputerFileSystemStore.DocumentsId, "clip", "payload");

            _store.SetFileClipboard(file.Id, cut: false);
            Assert.IsTrue(_store.CanPasteFile(ComputerFileSystemStore.DownloadsId));
            var copyResult = await _store.PasteFileAsync(ComputerFileSystemStore.DownloadsId);
            Assert.AreEqual(ComputerFilePasteResult.Success, copyResult);

            var downloads = _store.GetChildFiles(ComputerFileSystemStore.DownloadsId);
            Assert.IsTrue(downloads.Exists(f => f.Name == "clip.txt" && f.Id != file.Id));
            Assert.IsTrue(_store.TryGetFile(file.Id, out _));

            _store.SetFileClipboard(file.Id, cut: true);
            var folder = await _store.CreateFolderAsync(ComputerFileSystemStore.DocumentsId, "Target");
            var cutResult = await _store.PasteFileAsync(folder.Id);
            Assert.AreEqual(ComputerFilePasteResult.Success, cutResult);

            Assert.IsTrue(_store.TryGetFile(file.Id, out var movedEntry));
            Assert.AreEqual(folder.Id, movedEntry.ParentId);
        });

        [UnityTest]
        public IEnumerator SaveAndLoadRoundTrip_RestoresFoldersAndFiles() => UniTask.ToCoroutine(async () =>
        {
            var folder = await _store.CreateFolderAsync(ComputerFileSystemStore.DocumentsId, "PersistentFolder");
            var file = await _store.CreateTextFileAsync(folder.Id, "saved_note", "persisted text");

            var saveResult = await _saveManager.SaveToManualSlotAsync(0);
            Assert.IsTrue(saveResult.Success, saveResult.Message);

            var reloadedSave = new GameSaveManager(_tempDir);
            using var reloadedStore = new ComputerFileSystemStore(reloadedSave);

            bool loaded = await reloadedSave.LoadSlotAsync(GameSaveManager.GetManualSlotId(0));
            Assert.IsTrue(loaded);
            Assert.IsTrue(reloadedStore.TryGetFolder(folder.Id, out var restoredFolder));
            Assert.AreEqual("PersistentFolder", restoredFolder.Name);
            Assert.IsTrue(reloadedStore.TryGetFile(file.Id, out var restoredFile));
            Assert.AreEqual("persisted text", restoredFile.Content);
        });

        [UnityTest]
        public IEnumerator FeedRollback_WhenOriginalFolderIsGone_RestoresArchiveOnDesktop() => UniTask.ToCoroutine(async () =>
        {
            var folder = await _store.CreateFolderAsync(ComputerFileSystemStore.DocumentsId, "Source");
            var archive = await _store.CreateArchiveAsync(folder.Id, "reward", "recipe", "summary");
            var collision = await _store.CreateArchiveAsync(ComputerFileSystemStore.DesktopId, "reward", "recipe", "summary");
            var taken = _store.TakeArchiveForPet(archive.Id);
            Assert.AreSame(archive, taken.Record);
            Assert.IsTrue(await _store.DeleteFolderAsync(folder.Id));

            int changes = 0;
            _store.Changed += () => changes++;
            _store.FinishPetArchiveConsumption(taken.Record, taken.Index, committed: false);

            Assert.AreEqual(1, changes);
            Assert.IsTrue(_store.TryGetFile(archive.Id, out var restored));
            Assert.AreEqual(ComputerFileSystemStore.DesktopId, restored.ParentId);
            Assert.AreEqual("reward (2).zip", restored.Name);
            Assert.AreNotEqual((collision.DesktopColumn, collision.DesktopRow), (restored.DesktopColumn, restored.DesktopRow));
            Assert.GreaterOrEqual(restored.DesktopColumn, 0);
            Assert.GreaterOrEqual(restored.DesktopRow, 0);
        });

        [UnityTest]
        public IEnumerator ClaimWebTextFileAsync_WhenSaveFails_KeepsRewardHiddenAndAllowsRetry() => UniTask.ToCoroutine(async () =>
        {
            var probe = new SaveCaptureProbe();
            using var registration = _saveManager.Register(probe);
            const string id = "wwweb.relay-frequency";
            UniTask<ComputerFileRecord> concurrent = default;
            bool captured = false;
            bool visibleWhileSaving = false;
            bool couldPaste = false;
            probe.ExpectFailure("create desktop text file");
            probe.OnCapture = () =>
            {
                probe.OnCapture = null;
                captured = _store.CaptureState().Files.Exists(file => file.Id == id);
                visibleWhileSaving = _store.TryGetFile(id, out _) || _store.GetDesktopFiles().Exists(file => file.Id == id);
                _store.SetFileClipboard(id, cut: false);
                couldPaste = _store.CanPasteFile(ComputerFileSystemStore.DownloadsId);
                concurrent = _store.ClaimWebTextFileAsync(id, ComputerFileSystemStore.DesktopId, "Reward", "91.7");
                probe.FailCapture();
            };
            var visibility = new List<bool>();
            _store.Changed += () => visibility.Add(_store.TryGetFile(id, out _));

            var failed = await _store.ClaimWebTextFileAsync(id, ComputerFileSystemStore.DesktopId, "Reward", "91.7");

            Assert.IsNull(failed);
            Assert.IsNull(await concurrent);
            Assert.IsTrue(captured);
            Assert.IsFalse(visibleWhileSaving);
            Assert.IsFalse(couldPaste);
            Assert.IsFalse(_store.TryGetFile(id, out _));
            Assert.IsEmpty(visibility);
            var retried = await _store.ClaimWebTextFileAsync(id, ComputerFileSystemStore.DesktopId, "Reward", "91.7");
            Assert.IsNotNull(retried);
            Assert.AreEqual("91.7", retried.TextContent);
            Assert.IsTrue(_store.TryGetFile(id, out _));
            CollectionAssert.AreEqual(new[] { true }, visibility);
        });
    }

    internal sealed class SaveCaptureProbe : ISaveable<int>
    {
        private const string FailureMessage = "Injected test capture failure.";

        public string SaveId => "test_save_capture";
        public Action OnCapture { get; set; }
        public int CaptureCount { get; private set; }

        public int CaptureState()
        {
            CaptureCount++;
            OnCapture?.Invoke();
            return 0;
        }

        public void RestoreState(int state) { }

        public void FailNext(string context)
        {
            ExpectFailure(context);
            OnCapture = () =>
            {
                OnCapture = null;
                FailCapture();
            };
        }

        public void ExpectFailure(string context) =>
            LogAssert.Expect(LogType.Error,
                $"[GameSaveManager] AutoSave after {context} failed: CaptureFailed - '{SaveId}' could not be captured: {FailureMessage}");

        public void FailCapture() => throw new InvalidOperationException(FailureMessage);
    }
}
