using System;
using System.Collections.Generic;

namespace DesktopGame
{
    public readonly struct PetArchiveFedEvent
    {
        public string ArchiveItemId { get; }
        public string FileId { get; }
        public string FileName { get; }
        public string PreviousFormId { get; }
        public string ActiveFormId { get; }
        public bool EvolvedForm { get; }
        public IReadOnlyList<string> LearnedActionIds { get; }
        public IReadOnlyList<string> LearnedSkillIds { get; }
        public string UnlockedOutfitId { get; }
        public string FallbackSpeech { get; }
        public string ResultMessage { get; }

        public PetArchiveFedEvent(
            string archiveItemId,
            string fileId,
            string fileName,
            string previousFormId,
            string activeFormId,
            bool evolvedForm,
            IReadOnlyList<string> learnedActionIds,
            IReadOnlyList<string> learnedSkillIds,
            string unlockedOutfitId,
            string fallbackSpeech,
            string resultMessage)
        {
            ArchiveItemId = archiveItemId ?? string.Empty;
            FileId = fileId ?? string.Empty;
            FileName = fileName ?? string.Empty;
            PreviousFormId = previousFormId ?? string.Empty;
            ActiveFormId = activeFormId ?? string.Empty;
            EvolvedForm = evolvedForm;
            LearnedActionIds = learnedActionIds ?? Array.Empty<string>();
            LearnedSkillIds = learnedSkillIds ?? Array.Empty<string>();
            UnlockedOutfitId = unlockedOutfitId ?? string.Empty;
            FallbackSpeech = fallbackSpeech ?? string.Empty;
            ResultMessage = resultMessage ?? string.Empty;
        }
    }

    public readonly struct PetFormChangedEvent
    {
        public string PreviousFormId { get; }
        public string NewFormId { get; }
        public bool IsNewUnlock { get; }

        public PetFormChangedEvent(string previousFormId, string newFormId, bool isNewUnlock)
        {
            PreviousFormId = previousFormId ?? string.Empty;
            NewFormId = newFormId ?? string.Empty;
            IsNewUnlock = isNewUnlock;
        }
    }

    public readonly struct PetRejectedFileEvent
    {
        public string FileId { get; }
        public string FileName { get; }

        public PetRejectedFileEvent(string fileId, string fileName)
        {
            FileId = fileId ?? string.Empty;
            FileName = fileName ?? string.Empty;
        }
    }

    public readonly struct CraftArchivePackedEvent
    {
        public string RecipeId { get; }
        public string OutputItemId { get; }
        public string FileId { get; }
        public string FileName { get; }

        public CraftArchivePackedEvent(string recipeId, string outputItemId, string fileId, string fileName)
        {
            RecipeId = recipeId ?? string.Empty;
            OutputItemId = outputItemId ?? string.Empty;
            FileId = fileId ?? string.Empty;
            FileName = fileName ?? string.Empty;
        }
    }

    public readonly struct StoryMilestoneCompletedEvent
    {
        public string MilestoneId { get; }

        public StoryMilestoneCompletedEvent(string milestoneId)
        {
            MilestoneId = milestoneId ?? string.Empty;
        }
    }

    public readonly struct StoryDayAdvancedEvent
    {
        public int PreviousDay { get; }
        public int CurrentDay { get; }

        public StoryDayAdvancedEvent(int previousDay, int currentDay)
        {
            PreviousDay = previousDay;
            CurrentDay = currentDay;
        }
    }

    public readonly struct DesktopAppUnlockedEvent
    {
        public string AppId { get; }

        public DesktopAppUnlockedEvent(string appId)
        {
            AppId = appId ?? string.Empty;
        }
    }
}
