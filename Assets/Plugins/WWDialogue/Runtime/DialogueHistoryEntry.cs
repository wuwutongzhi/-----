namespace WWDialogue
{
    public sealed class DialogueHistoryEntry
    {
        public string SpeakerName { get; }
        public string Text { get; }

        internal DialogueHistoryEntry(string speakerName, string text)
        {
            SpeakerName = speakerName;
            Text = text;
        }
    }
}
