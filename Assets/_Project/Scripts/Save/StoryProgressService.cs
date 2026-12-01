using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    [Serializable]
    public sealed class StoryProgressSaveState
    {
        public int CurrentDay = StoryProgressService.FirstDay;
        public List<string> CompletedMilestoneIds = new();
    }

    public sealed class StoryProgressService : ISaveable<StoryProgressSaveState>, IDisposable
    {
        public const int FirstDay = 1;

        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private readonly HashSet<string> _completedMilestoneIds = new(StringComparer.Ordinal);

        public string SaveId => "story_progress";
        public int CurrentDay { get; private set; } = FirstDay;
        public event Action Changed;

        public StoryProgressService(GameSaveManager saveManager)
        {
            _saveManager = saveManager;
            _registration = _saveManager.Register(this);
        }

        public bool IsMilestoneCompleted(string milestoneId) =>
            !string.IsNullOrWhiteSpace(milestoneId) && _completedMilestoneIds.Contains(milestoneId.Trim());

        // The caller passes the day shown when the advance action was offered.
        // Repeating that action can retry a failed save without advancing twice.
        public UniTask<bool> AdvanceDayAsync(int expectedDay)
        {
            if (expectedDay < FirstDay || expectedDay == int.MaxValue)
                return UniTask.FromResult(false);

            if (CurrentDay == expectedDay + 1)
                return CommitIfNeededAsync(false, "advance story day");
            if (CurrentDay != expectedDay)
                return UniTask.FromResult(false);

            CurrentDay++;
            return CommitIfNeededAsync(true, "advance story day");
        }

        public UniTask<bool> CompleteMilestoneAsync(string milestoneId)
        {
            if (string.IsNullOrWhiteSpace(milestoneId))
                return UniTask.FromResult(false);

            bool added = _completedMilestoneIds.Add(milestoneId.Trim());
            return CommitIfNeededAsync(added, "complete story milestone");
        }

        private UniTask<bool> CommitIfNeededAsync(bool changed, string context)
        {
            if (changed)
                Changed?.Invoke();
            else if (!_saveManager.IsAutoSave || !_saveManager.HasUnsavedChanges)
                return UniTask.FromResult(true);

            return _saveManager.CommitChangeAsync(context);
        }

        public StoryProgressSaveState CaptureState()
        {
            var ids = new List<string>(_completedMilestoneIds);
            ids.Sort(StringComparer.Ordinal);
            return new StoryProgressSaveState { CurrentDay = CurrentDay, CompletedMilestoneIds = ids };
        }

        void ISaveable<StoryProgressSaveState>.RestoreState(StoryProgressSaveState state)
        {
            CurrentDay = Math.Max(FirstDay, state?.CurrentDay ?? FirstDay);
            _completedMilestoneIds.Clear();
            if (state?.CompletedMilestoneIds != null)
                foreach (string milestoneId in state.CompletedMilestoneIds)
                    if (!string.IsNullOrWhiteSpace(milestoneId))
                        _completedMilestoneIds.Add(milestoneId.Trim());

            Changed?.Invoke();
        }

        public void Dispose() => _registration.Dispose();
    }
}
