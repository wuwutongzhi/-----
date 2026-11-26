using System;
using System.Collections.Generic;

namespace WWDialogue
{
    public sealed class DialogueService
    {
        private readonly DialogueDatabase _database;
        private readonly IDialogueConditions _conditions;
        private readonly List<DialogueHistoryEntry> _history = new();
        private ulong _lastDisplayedSession;
        private int _lastDisplayedLine = -1;
        private Dictionary<string, int> _completionCounts = new(StringComparer.Ordinal);

        public DialogueEntry ActiveEntry { get; private set; }
        public DialogueLine CurrentLine => IsPlaying ? ActiveEntry.Conversation.Lines[CurrentLineIndex] : null;
        public int CurrentLineIndex { get; private set; } = -1;
        public bool IsPlaying => ActiveEntry != null;
        public IReadOnlyList<DialogueHistoryEntry> History { get; }
        internal ulong SessionVersion { get; private set; }

        public event Action Changed;
        public event Action<DialogueEntry, DialogueEndReason> Ended;

        public DialogueService(DialogueDatabase database, IDialogueConditions conditions = null)
        {
            if (database == null)
                throw new ArgumentNullException(nameof(database));

            _database = database;
            _conditions = conditions;
            History = _history.AsReadOnly();
        }

        public bool TryInteract(DialogueCharacter owner, DialogueTrigger trigger) =>
            RequestInteraction(owner, trigger) == DialogueStartResult.Started;

        public bool TryTriggerEvent(string eventKey, DialogueCharacter owner = null) =>
            RequestEvent(eventKey, owner) == DialogueStartResult.Started;

        public bool TryPlayEntry(string entryId) => RequestEntry(entryId) == DialogueStartResult.Started;

        public DialogueStartResult RequestInteraction(DialogueCharacter owner, DialogueTrigger trigger)
        {
            if (!IsInteractionTrigger(trigger))
                return DialogueStartResult.InvalidRequest;
            if (IsPlaying)
                return DialogueStartResult.Busy;

            return Start(PickCandidate(FindCandidates(owner, trigger, null)));
        }

        public DialogueStartResult RequestEvent(string eventKey, DialogueCharacter owner = null)
        {
            if (string.IsNullOrWhiteSpace(eventKey))
                return DialogueStartResult.InvalidRequest;
            if (IsPlaying)
                return DialogueStartResult.Busy;

            return Start(PickCandidate(FindCandidates(owner, DialogueTrigger.Event, eventKey)));
        }

        public DialogueStartResult RequestEntry(string entryId)
        {
            if (string.IsNullOrWhiteSpace(entryId))
                return DialogueStartResult.InvalidRequest;
            if (IsPlaying)
                return DialogueStartResult.Busy;

            var entry = FindEntry(entryId);
            return CanPlay(entry) ? Start(entry) : DialogueStartResult.NoMatch;
        }

        public IReadOnlyList<DialogueEntry> GetInteractionCandidates(DialogueCharacter owner, DialogueTrigger trigger) =>
            IsInteractionTrigger(trigger) ? FindCandidates(owner, trigger, null) : Array.Empty<DialogueEntry>();

        public IReadOnlyList<DialogueEntry> GetEventCandidates(string eventKey, DialogueCharacter owner = null) =>
            !string.IsNullOrWhiteSpace(eventKey)
                ? FindCandidates(owner, DialogueTrigger.Event, eventKey)
                : Array.Empty<DialogueEntry>();

        public void MarkCurrentLineDisplayed()
        {
            if (_lastDisplayedSession == SessionVersion && _lastDisplayedLine == CurrentLineIndex)
                return;

            var line = CurrentLine;
            if (line == null)
                return;

            string speakerName = line.Speaker ? line.Speaker.DisplayName : string.Empty;
            _history.Add(new DialogueHistoryEntry(speakerName ?? string.Empty, line.Text ?? string.Empty));
            _lastDisplayedSession = SessionVersion;
            _lastDisplayedLine = CurrentLineIndex;
        }

        public bool Advance()
        {
            if (!IsPlaying)
                return false;

            if (CurrentLineIndex + 1 < ActiveEntry.Conversation.Lines.Count)
            {
                CurrentLineIndex++;
                Changed?.Invoke();
            }
            else
            {
                string id = ActiveEntry.Id;
                int count = GetCompletionCount(id);
                if (count < int.MaxValue)
                    _completionCounts[id] = count + 1;
                EndSession(DialogueEndReason.Completed);
            }

            return true;
        }

        public void Cancel()
        {
            if (IsPlaying)
                EndSession(DialogueEndReason.Cancelled);
        }

        public int GetCompletionCount(string entryId)
        {
            return !string.IsNullOrEmpty(entryId) && _completionCounts.TryGetValue(entryId, out int count)
                ? count : 0;
        }

        public List<DialogueProgressRecord> CaptureProgress()
        {
            var records = new List<DialogueProgressRecord>(_completionCounts.Count);
            foreach (var completion in _completionCounts)
                records.Add(new DialogueProgressRecord(completion.Key, completion.Value));
            return records;
        }

        public void RestoreProgress(IEnumerable<DialogueProgressRecord> records)
        {
            var restored = new Dictionary<string, int>(StringComparer.Ordinal);
            if (records != null)
            {
                foreach (var record in records)
                {
                    if (record == null || string.IsNullOrWhiteSpace(record.Id) || record.Count <= 0)
                        continue;

                    if (!restored.TryGetValue(record.Id, out int count) || record.Count > count)
                        restored[record.Id] = record.Count;
                }
            }

            _completionCounts = restored;
            _history.Clear();
            _lastDisplayedLine = -1;
            EndSession(DialogueEndReason.Cancelled);
        }

        private static bool IsInteractionTrigger(DialogueTrigger trigger) =>
            trigger == DialogueTrigger.Proximity || trigger == DialogueTrigger.Click;

        private DialogueStartResult Start(DialogueEntry entry)
        {
            if (entry == null)
                return DialogueStartResult.NoMatch;

            ActiveEntry = entry;
            CurrentLineIndex = 0;
            SessionVersion = unchecked(SessionVersion + 1UL);
            Changed?.Invoke();
            return DialogueStartResult.Started;
        }

        private void EndSession(DialogueEndReason reason)
        {
            var previous = ActiveEntry;
            ActiveEntry = null;
            CurrentLineIndex = -1;
            Changed?.Invoke();
            if (previous != null)
                Ended?.Invoke(previous, reason);
        }

        private DialogueEntry FindEntry(string entryId)
        {
            foreach (var entry in _database.Entries)
            {
                if (entry != null && entry.Id == entryId)
                    return entry;
            }

            return null;
        }

        private bool CanPlay(DialogueEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || entry.Conversation == null ||
                entry.Conversation.Lines.Count == 0 ||
                (entry.PlayLimit != 0 && GetCompletionCount(entry.Id) >= entry.PlayLimit))
            {
                return false;
            }

            string previousId = entry.RequiredCompletedEntryId;
            bool hasPrevious = !string.IsNullOrWhiteSpace(previousId);
            if (hasPrevious && (previousId == entry.Id || GetCompletionCount(previousId) == 0))
                return false;

            if (entry.Category == DialogueCategory.Second)
            {
                var previous = hasPrevious ? FindEntry(previousId) : null;
                if (previous == null || previous.Category != DialogueCategory.First || previous.Owner != entry.Owner)
                    return false;
            }

            if (string.IsNullOrWhiteSpace(entry.RequiredEventKey))
            {
                if (entry.Category == DialogueCategory.AfterEvent)
                    return false;
            }
            else if (_conditions?.IsEventCompleted(entry.RequiredEventKey) != true)
            {
                return false;
            }

            return entry.AffinityCharacter == null ||
                (_conditions?.GetAffinity(entry.AffinityCharacter) ?? 0) >= entry.MinimumAffinity;
        }

        private IReadOnlyList<DialogueEntry> FindCandidates(DialogueCharacter owner, DialogueTrigger trigger, string eventKey)
        {
            var candidates = new List<DialogueEntry>();
            foreach (var entry in _database.Entries)
            {
                if (entry == null || (entry.Triggers & trigger) == 0 ||
                    (entry.Owner != owner && !(trigger == DialogueTrigger.Event && entry.Owner == null)) ||
                    (trigger == DialogueTrigger.Event && entry.TriggerEventKey != eventKey) ||
                    (candidates.Count > 0 && entry.Priority < candidates[0].Priority) ||
                    (entry.Category == DialogueCategory.Daily && entry.Weight <= 0) || !CanPlay(entry))
                {
                    continue;
                }

                if (candidates.Count == 0 || entry.Priority > candidates[0].Priority)
                {
                    candidates.Clear();
                    candidates.Add(entry);
                }
                // A tie follows the first matching rule unless it starts a pool of daily rules.
                else if (entry.Priority == candidates[0].Priority && candidates[0].Category == DialogueCategory.Daily &&
                    entry.Category == DialogueCategory.Daily)
                {
                    candidates.Add(entry);
                }
            }

            return candidates;
        }

        private static DialogueEntry PickCandidate(IReadOnlyList<DialogueEntry> candidates)
        {
            if (candidates.Count == 0)
                return null;
            if (candidates.Count == 1)
                return candidates[0];

            double totalWeight = 0;
            foreach (var entry in candidates)
                totalWeight += entry.Weight;

            double remaining = UnityEngine.Random.value * totalWeight;
            foreach (var entry in candidates)
            {
                remaining -= entry.Weight;
                if (remaining < 0)
                    return entry;
            }

            return candidates[candidates.Count - 1];
        }
    }
}
