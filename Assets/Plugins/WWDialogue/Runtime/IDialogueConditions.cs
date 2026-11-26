namespace WWDialogue
{
    public interface IDialogueConditions
    {
        bool IsEventCompleted(string key);
        int GetAffinity(DialogueCharacter character);
    }
}
