using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    public sealed class DialogueService
    {
        private readonly DialogueDatabase _database;
        private readonly IDialogueConditions _conditions;
        private readonly List<DialogueHistoryEntry> _history = new List<DialogueHistoryEntry>();
        private readonly Dictionary<string, string> _lastPickedByScope = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, int> _completionCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private ulong _lastDisplayedSession;
        private int _lastDisplayedLine = -1;

        public DialogueDatabase Database => _database;
        /// <summary>
        /// Optional pluggable text localizer. When null, authored dialogue text is returned directly.
        /// </summary>
        public IDialogueTextLocalizer Localizer { get; set; }
        public DialogueEntry ActiveEntry { get; private set; }
        public DialogueConversation ActiveConversation { get; private set; }
        public string ActiveProgressId { get; private set; }
        public int ActivePriority { get; private set; }
        public bool ActiveIsBlocking => ActiveConversation != null && ActiveConversation.IsBlocking;
        public DialogueLine CurrentLine => IsPlaying && CurrentLineIndex >= 0 && CurrentLineIndex < ActiveConversation.Lines.Count
            ? ActiveConversation.Lines[CurrentLineIndex]
            : null;
        public int CurrentLineIndex { get; private set; } = -1;
        public bool IsPlaying => ActiveConversation != null;
        public IReadOnlyList<DialogueHistoryEntry> History { get; }
        public ulong SessionVersion { get; private set; }

        public event Action Changed;
        public event Action<DialogueLineContext> LineChanged;
        public event Action<string, DialogueLineContext> SignalRaised;
        public event Action<DialogueConversation, string, DialogueEndReason> Ended;

        public DialogueService(
            DialogueDatabase database = null,
            IDialogueConditions conditions = null,
            IDialogueTextLocalizer localizer = null)
        {
            _database = database;
            _conditions = conditions;
            Localizer = localizer;
            History = _history.AsReadOnly();
        }

        public string ResolveText(string key, string fallbackText)
        {
            if (Localizer == null || string.IsNullOrEmpty(key))
                return fallbackText ?? string.Empty;
            string resolved = Localizer.Resolve(key, fallbackText);
            return resolved ?? fallbackText ?? string.Empty;
        }

        public string ResolveSpeakerName(DialogueCharacter speaker)
        {
            if (speaker == null) return string.Empty;
            string fallback = string.IsNullOrWhiteSpace(speaker.DisplayName) ? speaker.name : speaker.DisplayName;
            return ResolveText(DialogueLocalizationKeys.CharacterName(speaker), fallback);
        }

        public string ResolveLineText(DialogueConversation conversation, DialogueLine line, int lineIndex)
        {
            if (line == null) return string.Empty;
            return ResolveText(DialogueLocalizationKeys.LineText(conversation, line, lineIndex), line.Text);
        }

        public bool TryInteract(DialogueCharacter owner, DialogueTrigger trigger = DialogueTrigger.Click) =>
            RequestInteraction(owner, trigger) == DialogueStartResult.Started;

        public bool TryTriggerEvent(string eventKey, DialogueCharacter owner = null) =>
            RequestEvent(eventKey, owner) == DialogueStartResult.Started;

        public bool TryPlayEntry(string entryId) =>
            RequestEntry(entryId) == DialogueStartResult.Started;

        public bool TryPlayConversation(
            DialogueConversation conversation,
            string progressId = null,
            int playLimit = 0,
            int priority = 100,
            DialogueInterruptPolicy interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority) =>
            RequestConversation(conversation, progressId, playLimit, priority, interruptPolicy) == DialogueStartResult.Started;

        public DialogueStartResult RequestInteraction(DialogueCharacter owner, DialogueTrigger trigger = DialogueTrigger.Click)
        {
            if (_database == null || !IsInteractionTrigger(trigger))
                return DialogueStartResult.InvalidRequest;

            var candidates = FindCandidates(owner, trigger, null);
            if (candidates.Count == 0)
                return DialogueStartResult.NoMatch;

            string scopeKey = $"interact:{(owner ? owner.Id : "global")}:{(int)trigger}:{candidates[0].Priority}";
            var picked = PickCandidate(candidates, scopeKey);
            return StartEntry(picked, scopeKey);
        }

        public DialogueStartResult RequestEvent(string eventKey, DialogueCharacter owner = null)
        {
            if (_database == null || string.IsNullOrWhiteSpace(eventKey))
                return DialogueStartResult.InvalidRequest;

            string trimmed = eventKey.Trim();
            var candidates = FindCandidates(owner, DialogueTrigger.Event, trimmed);
            if (candidates.Count == 0)
                return DialogueStartResult.NoMatch;

            string scopeKey = $"event:{(owner ? owner.Id : "global")}:{trimmed}:{candidates[0].Priority}";
            var picked = PickCandidate(candidates, scopeKey);
            return StartEntry(picked, scopeKey);
        }

        public DialogueStartResult RequestEntry(string entryId)
        {
            if (_database == null || string.IsNullOrWhiteSpace(entryId))
                return DialogueStartResult.InvalidRequest;

            var entry = _database.FindEntryById(entryId);
            if (!CanPlayEntry(entry))
                return DialogueStartResult.NoMatch;

            return StartEntry(entry, null);
        }

        public DialogueStartResult RequestConversation(
            DialogueConversation conversation,
            string progressId = null,
            int playLimit = 0,
            int priority = 100,
            DialogueInterruptPolicy interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority)
        {
            if (conversation == null || conversation.Lines.Count == 0)
                return DialogueStartResult.InvalidRequest;

            string effectiveId = !string.IsNullOrWhiteSpace(progressId) ? progressId.Trim() : conversation.Id;
            if (playLimit > 0 && !string.IsNullOrEmpty(effectiveId) && GetCompletionCount(effectiveId) >= playLimit)
                return DialogueStartResult.NoMatch;

            if (!CanStartWithInterrupt(priority, interruptPolicy))
                return DialogueStartResult.Busy;

            if (IsPlaying)
                EndSession(DialogueEndReason.Cancelled);

            return BeginSession(null, conversation, effectiveId, priority);
        }

        public IReadOnlyList<DialogueEntry> GetInteractionCandidates(DialogueCharacter owner, DialogueTrigger trigger) =>
            _database != null && IsInteractionTrigger(trigger)
                ? FindCandidates(owner, trigger, null)
                : Array.Empty<DialogueEntry>();

        public IReadOnlyList<DialogueEntry> GetEventCandidates(string eventKey, DialogueCharacter owner = null) =>
            _database != null && !string.IsNullOrWhiteSpace(eventKey)
                ? FindCandidates(owner, DialogueTrigger.Event, eventKey.Trim())
                : Array.Empty<DialogueEntry>();

        public DialogueLineContext BuildCurrentContext(IDialogueActor preferredOrigin = null, Transform fallbackWorldAnchor = null)
        {
            if (!IsPlaying || CurrentLine == null)
                return default;

            var line = CurrentLine;
            var style = ActiveConversation.ResolveStyle(line, out string customStyleKey);
            bool autoAdvance = ActiveConversation.ResolveAutoAdvance(line, out float autoDuration);
            var speakerActor = line.Speaker ? DialogueActorRegistry.FindActor(line.Speaker, preferredOrigin) : null;

            Transform worldAnchor = null;
            if (!string.IsNullOrWhiteSpace(line.WorldAnchorKey))
                worldAnchor = DialogueActorRegistry.FindAnchor(line.WorldAnchorKey);
            if (worldAnchor == null && speakerActor != null)
                worldAnchor = speakerActor.SpeechAnchor != null ? speakerActor.SpeechAnchor : speakerActor.ActorTransform;
            if (worldAnchor == null)
                worldAnchor = fallbackWorldAnchor;

            string speakerName = ResolveSpeakerName(line.Speaker);
            string displayText = ResolveLineText(ActiveConversation, line, CurrentLineIndex);

            return new DialogueLineContext(
                this,
                ActiveConversation,
                ActiveProgressId,
                line,
                CurrentLineIndex,
                ActiveConversation.Lines.Count,
                style,
                customStyleKey,
                speakerActor,
                worldAnchor,
                ActiveConversation.IsBlocking,
                autoAdvance,
                autoDuration,
                speakerName,
                displayText);
        }

        public void MarkCurrentLineDisplayed()
        {
            if (_lastDisplayedSession == SessionVersion && _lastDisplayedLine == CurrentLineIndex)
                return;

            var line = CurrentLine;
            if (line == null)
                return;

            string speakerName = ResolveSpeakerName(line.Speaker);
            string displayText = ResolveLineText(ActiveConversation, line, CurrentLineIndex);
            _history.Add(new DialogueHistoryEntry(speakerName ?? string.Empty, displayText ?? string.Empty));
            _lastDisplayedSession = SessionVersion;
            _lastDisplayedLine = CurrentLineIndex;
        }

        public bool Advance()
        {
            if (!IsPlaying)
                return false;

            if (CurrentLineIndex + 1 < ActiveConversation.Lines.Count)
            {
                CurrentLineIndex++;
                NotifyLineChanged();
            }
            else
            {
                if (!string.IsNullOrEmpty(ActiveProgressId))
                {
                    int count = GetCompletionCount(ActiveProgressId);
                    if (count < int.MaxValue)
                        _completionCounts[ActiveProgressId] = count + 1;
                }
                EndSession(DialogueEndReason.Completed);
            }

            return true;
        }

        public void Cancel()
        {
            if (IsPlaying)
                EndSession(DialogueEndReason.Cancelled);
        }

        public int GetCompletionCount(string progressId)
        {
            return !string.IsNullOrEmpty(progressId) && _completionCounts.TryGetValue(progressId, out int count)
                ? count
                : 0;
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
            _lastPickedByScope.Clear();
            _history.Clear();
            _lastDisplayedLine = -1;
            if (IsPlaying)
                EndSession(DialogueEndReason.Cancelled);
            else
                Changed?.Invoke();
        }

        private static bool IsInteractionTrigger(DialogueTrigger trigger) =>
            trigger == DialogueTrigger.Proximity || trigger == DialogueTrigger.Click;

        private bool CanStartWithInterrupt(int incomingPriority, DialogueInterruptPolicy policy)
        {
            if (!IsPlaying)
                return true;

            return policy switch
            {
                DialogueInterruptPolicy.AlwaysInterrupt => true,
                DialogueInterruptPolicy.InterruptLowerPriority => incomingPriority > ActivePriority || !ActiveIsBlocking,
                _ => false
            };
        }

        private DialogueStartResult StartEntry(DialogueEntry entry, string scopeKey)
        {
            if (entry == null || entry.Conversation == null || entry.Conversation.Lines.Count == 0)
                return DialogueStartResult.NoMatch;

            if (!CanStartWithInterrupt(entry.Priority, entry.InterruptPolicy))
                return DialogueStartResult.Busy;

            if (IsPlaying)
                EndSession(DialogueEndReason.Cancelled);

            if (!string.IsNullOrEmpty(scopeKey) && !string.IsNullOrEmpty(entry.Id))
                _lastPickedByScope[scopeKey] = entry.Id;

            return BeginSession(entry, entry.Conversation, entry.Id, entry.Priority);
        }

        private DialogueStartResult BeginSession(
            DialogueEntry entry,
            DialogueConversation conversation,
            string progressId,
            int priority)
        {
            ActiveEntry = entry;
            ActiveConversation = conversation;
            ActiveProgressId = progressId ?? string.Empty;
            ActivePriority = priority;
            CurrentLineIndex = 0;
            SessionVersion = unchecked(SessionVersion + 1UL);
            NotifyLineChanged();
            return DialogueStartResult.Started;
        }

        private void NotifyLineChanged()
        {
            Changed?.Invoke();
            if (!IsPlaying)
                return;

            var ctx = BuildCurrentContext();
            LineChanged?.Invoke(ctx);
            if (ctx.Line != null && !string.IsNullOrWhiteSpace(ctx.Line.SignalKey))
                SignalRaised?.Invoke(ctx.Line.SignalKey.Trim(), ctx);
        }

        private void EndSession(DialogueEndReason reason)
        {
            var prevConversation = ActiveConversation;
            string prevId = ActiveProgressId;
            ActiveEntry = null;
            ActiveConversation = null;
            ActiveProgressId = null;
            ActivePriority = 0;
            CurrentLineIndex = -1;
            Changed?.Invoke();
            if (prevConversation != null)
                Ended?.Invoke(prevConversation, prevId, reason);
        }

        private bool CanPlayEntry(DialogueEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || entry.Conversation == null ||
                entry.Conversation.Lines.Count == 0)
                return false;

            if (entry.PlayLimit > 0 && GetCompletionCount(entry.Id) >= entry.PlayLimit)
                return false;

            var conditions = entry.Conditions;
            if (conditions != null)
            {
                for (int i = 0; i < conditions.Count; i++)
                {
                    if (!EvaluateCondition(conditions[i], entry.Id))
                        return false;
                }
            }

            return true;
        }

        private bool EvaluateCondition(DialogueCondition condition, string selfEntryId)
        {
            if (condition == null)
                return true;

            switch (condition.Kind)
            {
                case DialogueConditionKind.EventCompleted:
                    return !string.IsNullOrWhiteSpace(condition.Key) &&
                           _conditions?.IsEventCompleted(condition.Key.Trim()) == true;

                case DialogueConditionKind.EventNotCompleted:
                    return !string.IsNullOrWhiteSpace(condition.Key) &&
                           _conditions?.IsEventCompleted(condition.Key.Trim()) != true;

                case DialogueConditionKind.EntryCompleted:
                    return !string.IsNullOrWhiteSpace(condition.Key) &&
                           condition.Key != selfEntryId &&
                           GetCompletionCount(condition.Key) > 0;

                case DialogueConditionKind.EntryNotCompleted:
                    return !string.IsNullOrWhiteSpace(condition.Key) &&
                           GetCompletionCount(condition.Key) == 0;

                case DialogueConditionKind.AffinityAtLeast:
                    return condition.Character != null &&
                           (_conditions?.GetAffinity(condition.Character) ?? 0) >= condition.IntValue;

                case DialogueConditionKind.AffinityAtMost:
                    return condition.Character != null &&
                           (_conditions?.GetAffinity(condition.Character) ?? 0) <= condition.IntValue;

                case DialogueConditionKind.CustomFlag:
                    return !string.IsNullOrWhiteSpace(condition.Key) &&
                           _conditions?.MatchesCustomFlag(condition.Key.Trim(), condition.StringValue ?? string.Empty) == true;

                default:
                    return true;
            }
        }

        private IReadOnlyList<DialogueEntry> FindCandidates(DialogueCharacter owner, DialogueTrigger trigger, string eventKey)
        {
            var candidates = new List<DialogueEntry>();
            if (_database == null)
                return candidates;

            foreach (var entry in _database.Entries)
            {
                if (entry == null || (entry.Triggers & trigger) == 0)
                    continue;

                bool ownerMatches = entry.Owner == owner || (trigger == DialogueTrigger.Event && entry.Owner == null);
                if (!ownerMatches)
                    continue;

                if (trigger == DialogueTrigger.Event && !string.Equals(entry.TriggerEventKey?.Trim(), eventKey, StringComparison.Ordinal))
                    continue;

                if (entry.Weight <= 0)
                    continue;

                if (candidates.Count > 0 && entry.Priority < candidates[0].Priority)
                    continue;

                if (!CanPlayEntry(entry))
                    continue;

                if (candidates.Count == 0 || entry.Priority > candidates[0].Priority)
                {
                    candidates.Clear();
                    candidates.Add(entry);
                }
                else if (entry.Priority == candidates[0].Priority)
                {
                    candidates.Add(entry);
                }
            }

            return candidates;
        }

        private DialogueEntry PickCandidate(IReadOnlyList<DialogueEntry> candidates, string scopeKey)
        {
            if (candidates.Count == 0)
                return null;
            if (candidates.Count == 1)
                return candidates[0];

            string lastId = null;
            if (!string.IsNullOrEmpty(scopeKey))
                _lastPickedByScope.TryGetValue(scopeKey, out lastId);

            // Exclude last-picked entry if AvoidImmediateRepeat is enabled and at least one other candidate exists.
            var pool = new List<DialogueEntry>(candidates.Count);
            if (!string.IsNullOrEmpty(lastId))
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    if (c.Id == lastId && c.AvoidImmediateRepeat)
                        continue;
                    pool.Add(c);
                }
            }

            if (pool.Count == 0)
            {
                for (int i = 0; i < candidates.Count; i++)
                    pool.Add(candidates[i]);
            }

            if (pool.Count == 1)
                return pool[0];

            double totalWeight = 0;
            for (int i = 0; i < pool.Count; i++)
                totalWeight += Math.Max(1, pool[i].Weight);

            double remaining = UnityEngine.Random.value * totalWeight;
            for (int i = 0; i < pool.Count; i++)
            {
                remaining -= Math.Max(1, pool[i].Weight);
                if (remaining < 0)
                    return pool[i];
            }

            return pool[pool.Count - 1];
        }
    }
}
