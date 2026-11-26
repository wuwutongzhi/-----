using System;
using UnityEngine;

namespace WWDialogue
{
    [DisallowMultipleComponent]
    [AddComponentMenu("WWDialogue/Dialogue Scene Controller")]
    public sealed class DialogueSceneController : MonoBehaviour
    {
        [SerializeField] private DialogueDatabase _database;
        [SerializeField] private DialogueActor _player;
        [SerializeField] private DialogueActor[] _actors = Array.Empty<DialogueActor>();
        [SerializeField] private MonoBehaviour _conditionSource;

        private DialogueService _subscribedService;
        private Action _serviceChangedHandler;
        private ulong? _ownedSessionVersion;
        private DialogueActor _origin;
        private DialogueActor _speakingActor;
        private int _presentedLineIndex = -1;

        public DialogueService Service { get; private set; }
        public DialogueActor Player => _player;
        public bool IsPresenting => Service?.IsPlaying == true && _ownedSessionVersion == Service.SessionVersion;

        public event Action Changed;

        private void Awake()
        {
            if (Service == null && _database)
            {
                Service = new DialogueService(_database, _conditionSource as IDialogueConditions);
            }
        }

        private void OnEnable() => Subscribe();

        private void OnDisable()
        {
            bool hadPresentation = _ownedSessionVersion.HasValue;
            Detach()?.Cancel();
            if (hadPresentation)
            {
                Changed?.Invoke();
            }
        }

        public void UseService(DialogueService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (Service == service)
            {
                return;
            }

            var previousSession = Detach();
            Service = service;
            Subscribe();
            previousSession?.Cancel();
            Changed?.Invoke();
        }

        public DialogueStartResult Interact(DialogueActor actor, DialogueTrigger trigger = DialogueTrigger.Click)
        {
            return actor && actor.isActiveAndEnabled && actor.Character
                ? Request(actor, service => service.RequestInteraction(actor.Character, trigger))
                : DialogueStartResult.InvalidRequest;
        }

        public DialogueStartResult TriggerEvent(string eventKey, DialogueActor origin = null)
        {
            return Request(origin, service => service.RequestEvent(eventKey, origin ? origin.Character : null));
        }

        public DialogueStartResult PlayEntry(string entryId, DialogueActor origin = null)
        {
            return Request(origin, service => service.RequestEntry(entryId));
        }

        public bool Advance() => IsPresenting && Service.Advance();

        public void Cancel()
        {
            if (IsPresenting)
            {
                Service.Cancel();
            }
        }

        private DialogueStartResult Request(DialogueActor origin, Func<DialogueService, DialogueStartResult> request)
        {
            var service = Service;
            if (service == null || !isActiveAndEnabled)
            {
                return DialogueStartResult.InvalidRequest;
            }

            ulong expectedVersion = unchecked(service.SessionVersion + 1);
            var result = request(service);
            // Service listeners run synchronously and may switch to a different session before the request returns.
            if (result == DialogueStartResult.Started && service.IsPlaying && service.SessionVersion == expectedVersion)
            {
                if (!isActiveAndEnabled || Service != service)
                {
                    service.Cancel();
                }
                else
                {
                    _ownedSessionVersion = expectedVersion;
                    _origin = origin;
                    PresentCurrentLine();
                    Changed?.Invoke();
                }
            }

            return result;
        }

        private void Subscribe()
        {
            var service = Service;
            if (isActiveAndEnabled && service != null && _subscribedService != service)
            {
                _serviceChangedHandler = () => OnServiceChanged(service);
                service.Changed += _serviceChangedHandler;
                _subscribedService = service;
            }
        }

        private DialogueService Detach()
        {
            var presentedService = IsPresenting ? Service : null;
            if (_subscribedService != null)
            {
                _subscribedService.Changed -= _serviceChangedHandler;
                _subscribedService = null;
                _serviceChangedHandler = null;
            }

            ClearPresentation();
            return presentedService;
        }

        private void OnServiceChanged(DialogueService source)
        {
            if (source != _subscribedService || !_ownedSessionVersion.HasValue)
            {
                return;
            }

            if (IsPresenting)
            {
                PresentCurrentLine();
            }
            else
            {
                ClearPresentation();
            }

            Changed?.Invoke();
        }

        private void PresentCurrentLine()
        {
            int lineIndex = Service.CurrentLineIndex;
            if (lineIndex == _presentedLineIndex)
            {
                return;
            }

            StopVoice();
            _presentedLineIndex = lineIndex;
            var line = Service.CurrentLine;
            if (line == null)
            {
                return;
            }

            _speakingActor = FindActor(line.Speaker);
            if (!_speakingActor)
            {
                return;
            }

            var facingTarget = line.FacingMode switch
            {
                DialogueFacingMode.Player => _player && _player.isActiveAndEnabled ? _player : null,
                DialogueFacingMode.Character => FindActor(line.FacingTarget),
                _ => null
            };
            _speakingActor.Present(line, facingTarget);
        }

        private DialogueActor FindActor(DialogueCharacter character)
        {
            if (!character)
            {
                return null;
            }

            if (MatchesCharacter(_origin, character))
            {
                return _origin;
            }

            if (MatchesCharacter(_player, character))
            {
                return _player;
            }

            foreach (var actor in _actors)
            {
                if (MatchesCharacter(actor, character))
                {
                    return actor;
                }
            }

            return null;
        }

        private static bool MatchesCharacter(DialogueActor actor, DialogueCharacter character)
        {
            return actor && actor.isActiveAndEnabled && actor.Character == character;
        }

        private void ClearPresentation()
        {
            StopVoice();
            _origin = null;
            _ownedSessionVersion = null;
            _presentedLineIndex = -1;
        }

        private void StopVoice()
        {
            if (_speakingActor)
            {
                _speakingActor.StopVoice();
            }

            _speakingActor = null;
        }
    }
}
