using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WWChat;
using WWEvent;
using WWWeb;

namespace DesktopGame.Tests.Editor
{
    public sealed class DesktopGameBlackboardTests
    {
        private string _tempDir;
        private GameSaveManager _saveManager;
        private PetStateStore _petState;
        private ComputerFileSystemStore _fileSystem;
        private StoryProgressService _storyProgress;
        private DesktopAppStore _appStore;
        private DesktopPetGrowthCatalog _catalog;
        private DesktopPetGrowth _petGrowth;
        private StateBlackboard _stateBlackboard;
        private EventBus _eventBus;
        private DesktopGameBlackboard _blackboard;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "DesktopGameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _saveManager = new GameSaveManager(_tempDir);
            _eventBus = new EventBus();
            _petState = new PetStateStore(_saveManager);
            _fileSystem = new ComputerFileSystemStore(_saveManager);
            _storyProgress = new StoryProgressService(_saveManager, _eventBus);
            _appStore = new DesktopAppStore(_saveManager, _eventBus);
            _catalog = ScriptableObject.CreateInstance<DesktopPetGrowthCatalog>();
            _petGrowth = new DesktopPetGrowth(_petState, _fileSystem, _catalog, _eventBus);
            _stateBlackboard = new StateBlackboard();
            _blackboard = new DesktopGameBlackboard(
                _stateBlackboard,
                _eventBus,
                _petState,
                _petGrowth,
                _storyProgress,
                _appStore);
        }

        [TearDown]
        public void TearDown()
        {
            _eventBus?.Dispose();
            _appStore?.Dispose();
            _storyProgress?.Dispose();
            _fileSystem?.Dispose();
            _petState?.Dispose();
            if (_catalog != null)
                UnityEngine.Object.DestroyImmediate(_catalog);

            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [UnityTest]
        public IEnumerator DynamicProviders_ExposeLiveStoreStateAndForwardsSignals() => UniTask.ToCoroutine(async () =>
        {
            Assert.IsTrue(_blackboard.MatchesFlag(DesktopEventKeys.FlagPetForm, DesktopPetGrowthCatalog.BlockId));
            Assert.IsTrue(_blackboard.MatchesFlag(DesktopEventKeys.FlagPetSpeechStyle, "silent"));
            Assert.IsTrue(_blackboard.MatchesFlag(DesktopEventKeys.FlagStoryDay, "1"));
            Assert.IsTrue(_blackboard.MatchesFlag($"{DesktopEventKeys.FlagHasFormPrefix}{DesktopPetGrowthCatalog.BlockId}", "true"));
            Assert.IsTrue(_blackboard.MatchesFlag($"{DesktopEventKeys.FlagHasFormPrefix}{DesktopPetGrowthCatalog.VivianId}", "false"));
            Assert.AreEqual(1, _blackboard.GetStat(DesktopEventKeys.StatPetFormsUnlocked));

            bool unlocked = await _appStore.UnlockAsync("chat");
            Assert.IsTrue(unlocked);
            Assert.IsTrue(((IWebExternalContext)_blackboard).IsConditionMet($"{DesktopEventKeys.FlagAppUnlockedPrefix}chat", "true"));

            _blackboard.SetFlag($"{DesktopEventKeys.FlagMilestonePrefix}intro_done", "true");
            await UniTask.WaitUntil(() => _storyProgress.IsMilestoneCompleted("intro_done"));

            Assert.IsTrue(_blackboard.IsEventCompleted("intro_done"));
            Assert.IsTrue(_blackboard.IsEventCompleted($"{DesktopEventKeys.StoryMilestonePrefix}intro_done"));
            Assert.IsTrue(_blackboard.MatchesFlag($"{DesktopEventKeys.FlagMilestonePrefix}intro_done", "true"));

            var captured = new List<GameSignalEvent>();
            using var sub = _eventBus.SubscribeAllSignals(evt => captured.Add(evt));

            ((IChatExternalContext)_blackboard).OnSignal("chat.hello", "p1", null);
            ((IWebExternalContext)_blackboard).OnSignal("web.visit", "desk.local", null);

            Assert.AreEqual(2, captured.Count);
            Assert.AreEqual("chat.hello", captured[0].Key);
            Assert.AreEqual("WWChat", captured[0].Source);
            Assert.AreEqual("web.visit", captured[1].Key);
            Assert.AreEqual("WWWeb", captured[1].Source);

            await UniTask.WaitUntil(() => _saveManager.PendingOperations == 0);
        });
    }
}
