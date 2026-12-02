using System;
using Cysharp.Threading.Tasks;
using WWChat;
using WWDialogue;
using WWEvent;
using WWWeb;

namespace DesktopGame
{
    /// <summary>
    /// Thin read-only blackboard adapter implementing WWDialogue, WWChat, and WWWeb condition contracts.
    /// Live state reads forward directly to authoritative domain stores without duplicating save data;
    /// plugin-emitted signals forward onto IEventBus.
    /// </summary>
    public sealed class DesktopGameBlackboard : IDialogueConditions, IChatExternalContext, IWebExternalContext
    {
        private readonly StateBlackboard _blackboard;
        private readonly IEventBus _eventBus;
        private readonly StoryProgressService _storyProgress;

        public DesktopGameBlackboard(
            StateBlackboard blackboard,
            IEventBus eventBus,
            PetStateStore petState,
            DesktopPetGrowth petGrowth,
            StoryProgressService storyProgress,
            DesktopAppStore appStore,
            PetWorldStage petStage = null)
        {
            _blackboard = blackboard ?? throw new ArgumentNullException(nameof(blackboard));
            _eventBus = eventBus;
            _storyProgress = storyProgress;

            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagPetForm,
                () => petGrowth?.ActiveForm?.Id ?? DesktopPetGrowthCatalog.BlockId);

            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagPetSpeechStyle,
                () => string.IsNullOrWhiteSpace(petState?.PetGrowth?.SpeechStyleId)
                    ? "silent"
                    : petState.PetGrowth.SpeechStyleId);

            Func<string> outfitGetter = () =>
                petStage != null
                    ? petStage.ActiveOutfitId
                    : (petState?.ActiveOutfitId ?? VivianOutfitIds.Default);
            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagPetOutfit, outfitGetter);
            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagLegacyOutfit, outfitGetter);

            Func<string> umbrellaGetter = () =>
                petStage == null || petStage.Character == null || petStage.Character.IsUmbrellaVisible
                    ? "open"
                    : "closed";
            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagPetUmbrella, umbrellaGetter);
            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagLegacyUmbrella, umbrellaGetter);

            Func<string> timePeriodGetter = () => DateTime.Now.Hour switch
            {
                >= 5 and < 12 => "morning",
                >= 12 and < 18 => "afternoon",
                >= 18 and < 23 => "evening",
                _ => "night"
            };
            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagTimePeriod, timePeriodGetter);
            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagLegacyTime, timePeriodGetter);

            _blackboard.RegisterFlagProvider(DesktopEventKeys.FlagStoryDay,
                () => (storyProgress?.CurrentDay ?? StoryProgressService.FirstDay).ToString());

            _blackboard.RegisterFlagPrefixProvider(DesktopEventKeys.FlagHasFormPrefix,
                id => petGrowth?.State?.UnlockedForms?.Contains(id.Trim()) == true ? "true" : "false");

            _blackboard.RegisterFlagPrefixProvider(DesktopEventKeys.FlagHasSkillPrefix,
                id => petGrowth?.State?.LearnedSkills?.Contains(id.Trim()) == true ? "true" : "false");

            _blackboard.RegisterFlagPrefixProvider(DesktopEventKeys.FlagAppUnlockedPrefix,
                id => appStore?.IsUnlocked(id.Trim()) == true ? "true" : "false");

            _blackboard.RegisterFlagPrefixProvider(DesktopEventKeys.FlagMilestonePrefix,
                id => storyProgress?.IsMilestoneCompleted(id.Trim()) == true ? "true" : "false");

            _blackboard.RegisterFlagPrefixSetter(DesktopEventKeys.FlagMilestonePrefix, (id, val) =>
            {
                if (storyProgress != null && !string.IsNullOrWhiteSpace(id) &&
                    !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(val, "0", StringComparison.Ordinal))
                {
                    storyProgress.CompleteMilestoneAsync(id).Forget();
                }
            });

            _blackboard.RegisterStatProvider(DesktopEventKeys.StatStoryDay,
                () => storyProgress?.CurrentDay ?? StoryProgressService.FirstDay);
            _blackboard.RegisterStatProvider(DesktopEventKeys.StatPetFormsUnlocked,
                () => petGrowth?.State?.UnlockedForms?.Count ?? 0);
            _blackboard.RegisterStatProvider(DesktopEventKeys.StatPetSkillsLearned,
                () => petGrowth?.State?.LearnedSkills?.Count ?? 0);
            _blackboard.RegisterStatProvider(DesktopEventKeys.StatPetActionsLearned,
                () => petGrowth?.State?.LearnedActions?.Count ?? 0);

            _blackboard.RegisterEventCompletedChecker(key =>
            {
                if (storyProgress == null || string.IsNullOrWhiteSpace(key))
                    return false;
                if (storyProgress.IsMilestoneCompleted(key))
                    return true;
                if (key.StartsWith(DesktopEventKeys.StoryMilestonePrefix, StringComparison.OrdinalIgnoreCase))
                    return storyProgress.IsMilestoneCompleted(key.Substring(DesktopEventKeys.StoryMilestonePrefix.Length));
                return false;
            });
        }

        // IDialogueConditions
        public bool IsEventCompleted(string key) => _blackboard.IsEventCompleted(key);
        public int GetAffinity(DialogueCharacter character) => _blackboard.GetStat(DesktopEventKeys.StatVivianAffinity);
        public bool MatchesCustomFlag(string key, string expectedValue) => _blackboard.MatchesFlag(key, expectedValue);

        // IChatExternalContext
        public int GetStat(string key) => _blackboard.GetStat(key);
        public void AddStat(string key, int delta) => _blackboard.AddStat(key, delta);
        public void SetStat(string key, int value) => _blackboard.SetStat(key, value);
        public bool MatchesFlag(string key, string expectedValue) => _blackboard.MatchesFlag(key, expectedValue);
        public bool HasFlag(string key) => _blackboard.HasFlag(key);
        public void SetFlag(string key, string value) => _blackboard.SetFlag(key, value);
        public void OnSignal(string signalKey, string payload, ChatChannel channel) =>
            _eventBus?.EmitSignal(signalKey, "WWChat", payload);

        // IWebExternalContext
        public bool IsConditionMet(string conditionKey, string expectedValue) =>
            string.IsNullOrWhiteSpace(expectedValue)
                ? _blackboard.HasFlag(conditionKey)
                : _blackboard.MatchesFlag(conditionKey, expectedValue);

        public void OnSignal(string signalKey, string payload, WebNavigationEntry entry) =>
            _eventBus?.EmitSignal(signalKey, "WWWeb", payload ?? entry?.Address);
    }
}
