namespace WWDialogue
{
    public interface IDialogueConditions
    {
        bool IsEventCompleted(string key);
        int GetAffinity(DialogueCharacter character);
        bool MatchesCustomFlag(string key, string expectedValue) => false;
    }
}
