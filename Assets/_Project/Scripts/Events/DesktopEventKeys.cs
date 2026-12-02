namespace DesktopGame
{
    public static class DesktopEventKeys
    {
        public const string PetFedPrefix = "pet.fed.";
        public const string PetFedAny = "pet.fed.any";
        public const string PetFeedRejected = "pet.feed.rejected";
        public const string PetEvolvedPrefix = "pet.evolved.";
        public const string PetFormChanged = "pet.form.changed";

        public const string CraftPackedPrefix = "craft.packed.";
        public const string CraftPackedAny = "craft.packed.any";

        public const string StoryDayAdvanced = "story.day.advanced";
        public const string StoryMilestonePrefix = "story.milestone.";
        public const string AppUnlockedPrefix = "app.unlocked.";
        public const string ChatThreadCompletedPrefix = "chat.thread.completed.";

        // Blackboard Flag keys (passive query)
        public const string FlagPetForm = "pet.form";
        public const string FlagPetOutfit = "pet.outfit";
        public const string FlagLegacyOutfit = "outfit";
        public const string FlagPetUmbrella = "pet.umbrella";
        public const string FlagLegacyUmbrella = "umbrella";
        public const string FlagPetSpeechStyle = "pet.speech_style";
        public const string FlagTimePeriod = "time.period";
        public const string FlagLegacyTime = "time";
        public const string FlagStoryDay = "story.day";

        // Blackboard Prefix keys
        public const string FlagHasFormPrefix = "pet.has_form.";
        public const string FlagHasSkillPrefix = "pet.has_skill.";
        public const string FlagAppUnlockedPrefix = "app.unlocked.";
        public const string FlagMilestonePrefix = "story.milestone.";

        // Blackboard Stat keys (passive query)
        public const string StatStoryDay = "story.day";
        public const string StatPetFormsUnlocked = "pet.forms_unlocked";
        public const string StatPetSkillsLearned = "pet.skills_learned";
        public const string StatPetActionsLearned = "pet.actions_learned";
        public const string StatVivianAffinity = "vivian.affinity";

        public static string PetFed(string archiveItemId) =>
            string.IsNullOrWhiteSpace(archiveItemId) ? string.Empty : $"{PetFedPrefix}{archiveItemId.Trim()}";

        public static string PetEvolved(string formId) =>
            string.IsNullOrWhiteSpace(formId) ? string.Empty : $"{PetEvolvedPrefix}{formId.Trim()}";

        public static string CraftPacked(string outputItemId) =>
            string.IsNullOrWhiteSpace(outputItemId) ? string.Empty : $"{CraftPackedPrefix}{outputItemId.Trim()}";

        public static string StoryMilestone(string milestoneId) =>
            string.IsNullOrWhiteSpace(milestoneId) ? string.Empty : $"{StoryMilestonePrefix}{milestoneId.Trim()}";

        public static string AppUnlocked(string appId) =>
            string.IsNullOrWhiteSpace(appId) ? string.Empty : $"{AppUnlockedPrefix}{appId.Trim()}";
    }
}
