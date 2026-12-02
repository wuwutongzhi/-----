using System;
using System.Collections;
using System.IO;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;
using WWEvent;

namespace DesktopGame.Tests.Editor
{
    public sealed class DesktopEventBridgeTests
    {
        private string _tempDir;
        private GameSaveManager _saveManager;
        private StoryProgressService _storyProgress;
        private StateBlackboard _blackboard;
        private EventBus _eventBus;
        private DesktopEventBridge _bridge;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "DesktopGameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _saveManager = new GameSaveManager(_tempDir);
            _eventBus = new EventBus();
            _storyProgress = new StoryProgressService(_saveManager, _eventBus);
            _blackboard = new StateBlackboard();
            _bridge = new DesktopEventBridge(_eventBus, _blackboard, _storyProgress);
            _bridge.Start();
        }

        [TearDown]
        public void TearDown()
        {
            _bridge?.Dispose();
            _storyProgress?.Dispose();
            _eventBus?.Dispose();
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [UnityTest]
        public IEnumerator EmitSignal_CompletesMilestoneAndMarksBlackboard_AndStopsAfterDispose() => UniTask.ToCoroutine(async () =>
        {
            const string milestoneKey = DesktopEventKeys.StoryMilestonePrefix + "ch1_done";
            _eventBus.EmitSignal(milestoneKey, "UnitTest", "payload");

            await UniTask.WaitUntil(() => _storyProgress.IsMilestoneCompleted("ch1_done"));
            await UniTask.WaitUntil(() => _saveManager.PendingOperations == 0);
            Assert.IsTrue(_blackboard.IsEventCompleted(milestoneKey));

            _bridge.Dispose();

            const string secondKey = DesktopEventKeys.StoryMilestonePrefix + "after_dispose";
            _eventBus.EmitSignal(secondKey, "UnitTest", "payload");
            await UniTask.Yield();

            Assert.IsFalse(_blackboard.IsEventCompleted(secondKey));
            Assert.IsFalse(_storyProgress.IsMilestoneCompleted("after_dispose"));
        });
    }
}
