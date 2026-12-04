using System;
using System.Collections.Generic;
using WWEvent;

namespace DesktopGame
{
    internal sealed class PetGiftAndFeedHandler
    {
        private readonly PetWorldStage _petStage;
        private readonly DesktopPetGrowth _growth;
        private readonly IEventBus _eventBus;

        private bool CanRotate => _growth.ActiveForm?.AllowRotation == true && _petStage.Character != null;

        public PetGiftAndFeedHandler(PetWorldStage petStage, DesktopPetGrowth growth, IEventBus eventBus)
        {
            _petStage = petStage;
            _growth = growth;
            _eventBus = eventBus;
        }

        internal void ReceiveArchiveGift(PetFeedResult result, PetRadialMenuController menu, PetDialogueController dialogue)
        {
            if (!_petStage.IsSummoned)
                return;

            menu.CloseMenus();
            if (CanRotate)
                _petStage.Character.FaceFront();

            bool dialogueDriving = dialogue.IsPlaying;

            if (!dialogueDriving || !dialogue.HasCurrentLineAction)
                PlayGiftActionFallback(menu, result.NewActions, playDefaultFeedWhenNone: !dialogueDriving);

            if (dialogueDriving)
            {
                dialogue.RepositionBubble();
                return;
            }

            if (_petStage.Character is { } character)
                character.PlayFacialById(VivianCharacterController.FacialHappyId);

            dialogue.ShowPetLine(string.IsNullOrWhiteSpace(result.Speech) ? result.Message : result.Speech, isGift: true);
        }

        private void PlayGiftActionFallback(PetRadialMenuController menu, IReadOnlyList<string> newActions,
            bool playDefaultFeedWhenNone)
        {
            if (_petStage.Character is { } character)
            {
                foreach (string id in newActions ?? Array.Empty<string>())
                {
                    var action = PetActionCatalog.GetOrDefault(id);
                    if (action.Kind != PetActionKind.Body || !menu.CanPlayAction(id))
                        continue;
                    character.PlayBodyById(action.ClipId);
                    return;
                }
                return;
            }

            bool played = false;
            foreach (string id in newActions ?? Array.Empty<string>())
            {
                if (!menu.CanPlayAction(id))
                    continue;
                menu.PlayLearnedAction(id);
                played = true;
                break;
            }

            if (!played && playDefaultFeedWhenNone)
                _petStage.PlayFormAction("pet_feed");
        }

        internal void ReactToRejectedFile(string speechLine, PetDialogueController dialogue)
        {
            if (!_petStage.IsSummoned)
                return;

            if (dialogue.IsPlaying)
                return;

            if (CanRotate)
                _petStage.Character.FaceFront();

            _eventBus?.Publish(new PetRejectedFileEvent(string.Empty, string.Empty));
            _eventBus?.EmitSignal(DesktopEventKeys.PetFeedRejected, nameof(DesktopPetPresenter), speechLine);

            if (dialogue.IsPlaying)
                return;

            _petStage.Character?.PlayFacialById(VivianCharacterController.FacialThinkId);

            if (dialogue.CanTalk)
                dialogue.ShowPetLine(speechLine);
            else
                _petStage.PlayFormAction("pet_pat");
        }
    }
}
