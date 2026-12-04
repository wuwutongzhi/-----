using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWDialogue;

namespace DesktopGame
{
    internal sealed class PetDialogueController
    {
        private readonly PetWorldStage _petStage;
        private readonly DesktopPetGrowth _growth;
        private readonly PetStateStore _petState;
        private readonly DialogueService _dialogueService;
        private readonly DialogueCharacter _vivianDialogueCharacter;
        private readonly VivianDialogueActor _vivianDialogueActor;
        private DesktopPetView _view;
        private bool _updatingBubble;
        private int _speechIndex;

        internal bool CanTalk => _growth.Speech?.Lines?.Length > 0 || _growth.UsesVivianDialogue;
        internal bool IsPlaying => _dialogueService?.IsPlaying == true;
        internal bool HasCurrentLineAction => !string.IsNullOrWhiteSpace(_dialogueService?.CurrentLine?.ActionKey);

        public PetDialogueController(PetWorldStage petStage, DesktopPetGrowth growth, PetStateStore petState,
            DialogueService dialogueService, DialogueCharacter vivianDialogueCharacter, VivianDialogueActor vivianDialogueActor)
        {
            _petStage = petStage;
            _growth = growth;
            _petState = petState;
            _dialogueService = dialogueService;
            _vivianDialogueCharacter = vivianDialogueCharacter;
            _vivianDialogueActor = vivianDialogueActor;
        }

        internal void Bind(DesktopPetView view)
        {
            _view = view;
            if (_petState != null)
            {
                _petState.DialogueProgressRestored += OnDialogueProgressRestored;
                if (_petState.DialogueProgress.Count > 0)
                    _dialogueService?.RestoreProgress(_petState.DialogueProgress);
            }

            if (_view.DialogueAdvance != null)
                _view.DialogueAdvance.onClick.AddListener(AdvanceDialogue);
            if (_dialogueService != null)
            {
                _dialogueService.Changed += OnDialogueChanged;
                _dialogueService.Ended += OnDialogueEnded;
            }
        }

        internal void Unbind()
        {
            if (_petState != null)
                _petState.DialogueProgressRestored -= OnDialogueProgressRestored;
            if (_view != null && _view.DialogueAdvance != null)
                _view.DialogueAdvance.onClick.RemoveListener(AdvanceDialogue);
            if (_dialogueService != null)
            {
                _dialogueService.Changed -= OnDialogueChanged;
                _dialogueService.Ended -= OnDialogueEnded;
            }
            _view = null;
        }

        internal void Cancel()
        {
            if (IsPlaying)
                _dialogueService.Cancel();
        }

        internal void Greet()
        {
            if (_dialogueService != null && !IsPlaying)
                StartDialogue();
        }

        internal void HandlePetClick()
        {
            if (IsPlaying)
                AdvanceDialogue();
            else if (_view.IsDialogueVisible)
                _view.HideDialogue();
            else
                StartDialogue();
        }

        internal void StartOrAdvance()
        {
            if (IsPlaying)
                AdvanceDialogue();
            else
                StartDialogue();
        }

        internal void OnGrowthChanged()
        {
            if (!IsPlaying && _view != null)
                _view.HideDialogue();
            _speechIndex = 0;
        }

        internal void RepositionBubble()
        {
            if (_view != null && _view.IsDialogueVisible)
                _view.PositionDialogueBubble(_petStage.GetSpeechAnchorScreenPoint(), _petStage.GetPetScreenBounds());
        }

        internal void ShowPetLine(string line, bool isGift = false)
        {
            if (_view == null || string.IsNullOrWhiteSpace(line))
                return;
            _view.CloseAllMenus();
            _view.ShowDialogue(_growth.Speech?.Speaker ?? "薇薇安", line, hasMoreLines: false, isGift: isGift);
            RepositionBubble();
        }

        private void StartDialogue()
        {
            if (_growth.UsesVivianDialogue && StartVivianDialogue())
                return;
            var lines = _growth.Speech?.Lines;
            if (lines?.Length > 0)
            {
                ShowPetLine(lines[_speechIndex++ % lines.Length]);
                return;
            }
            if (!_petStage.UsesVivian)
                _petStage.PlayFormAction("pet_pat");
        }

        private bool StartVivianDialogue()
        {
            if (!_petStage.UsesVivian || _dialogueService == null || _vivianDialogueCharacter == null)
                return false;

            var result = _dialogueService.RequestInteraction(_vivianDialogueCharacter, DialogueTrigger.Click);
            if (result != DialogueStartResult.Started)
                return false;
            RefreshDialogueView();
            return true;
        }

        private void AdvanceDialogue()
        {
            if (_dialogueService == null || !_dialogueService.IsPlaying)
            {
                _view.HideDialogue();
                _petStage.Character?.PlayFacialById(VivianCharacterController.FacialNoneId);
                return;
            }

            _dialogueService.Advance();
            RefreshDialogueView();
        }

        private void OnDialogueChanged()
        {
            if (!_updatingBubble)
                RefreshDialogueView();
        }

        private void OnDialogueProgressRestored(IReadOnlyList<DialogueProgressRecord> records)
        {
            _dialogueService?.RestoreProgress(records);
        }

        private void OnDialogueEnded(DialogueConversation conversation, string entryId, DialogueEndReason reason)
        {
            _vivianDialogueActor?.StopPresentation();
            if (_view != null)
                _view.HideDialogue();
            if (_petStage != null && _petStage.Character != null)
                _petStage.Character.PlayFacialById(VivianCharacterController.FacialNoneId);

            if (reason == DialogueEndReason.Completed && _petState != null && _dialogueService != null)
                _petState.SetDialogueProgressAsync(_dialogueService.CaptureProgress()).Forget();
        }

        private void RefreshDialogueView()
        {
            if (_view == null || _dialogueService == null)
                return;

            _updatingBubble = true;
            try
            {
                if (!_dialogueService.IsPlaying || _dialogueService.CurrentLine == null)
                {
                    _vivianDialogueActor?.StopPresentation();
                    _view.HideDialogue();
                    _petStage.Character?.PlayFacialById(VivianCharacterController.FacialNoneId);
                    return;
                }

                var context = _dialogueService.BuildCurrentContext(_vivianDialogueActor);
                var line = context.Line;
                _dialogueService.MarkCurrentLineDisplayed();
                string speaker = !string.IsNullOrEmpty(context.DisplaySpeakerName)
                    ? context.DisplaySpeakerName
                    : (line.Speaker != null && !string.IsNullOrEmpty(line.Speaker.DisplayName)
                        ? line.Speaker.DisplayName
                        : "薇薇安");
                bool isGift = string.Equals(context.EffectiveCustomStyleKey, "gift", StringComparison.OrdinalIgnoreCase) ||
                              (_dialogueService.ActiveEntry?.TriggerEventKey?.StartsWith(DesktopEventKeys.PetFedPrefix, StringComparison.OrdinalIgnoreCase) == true);

                _view.ShowDialogue(speaker, context.DisplayText, context.HasMoreLines, isGift: isGift);
                RepositionBubble();

                if (_vivianDialogueActor != null && line.Speaker == _vivianDialogueCharacter)
                    _vivianDialogueActor.PresentLine(line, null);
                else if (_petStage.Character != null && !line.IsNarrator)
                    _petStage.Character.SetExpressionByKey(line.ExpressionKey);
            }
            finally
            {
                _updatingBubble = false;
            }
        }
    }
}
