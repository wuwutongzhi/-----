using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWDialogue
{
    /// <summary>
    /// Scene-level dialogue host: coordinates DialogueService, automatic actor performance via DialogueActorRegistry,
    /// multi-style presentation view routing (DialogueBox / SpeechBubble / BarkSubtitle / WorldSpaceText / Thought / Custom),
    /// and auto-advance timers for non-blocking lines.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("WWDialogue/Dialogue Scene Controller")]
    public sealed class DialogueSceneController : MonoBehaviour
    {
        [SerializeField] private DialogueDatabase _database;
        [SerializeField, Tooltip("Optional. Any MonoBehaviour implementing IDialogueConditions.")]
        private MonoBehaviour _conditionSource;
        [SerializeField, Tooltip("Optional explicit Player override. Actors marked IsPlayer register automatically.")]
        private DialogueActor _playerOverride;

        private readonly List<IDialoguePresentationView> _views = new List<IDialoguePresentationView>();
        private DialogueService _subscribedService;
        private Action _serviceChangedHandler;
        private ulong? _ownedSessionVersion;
        private IDialogueActor _originActor;
        private Transform _originAnchor;
        private IDialogueActor _speakingActor;
        private IDialoguePresentationView _activeView;
        private int _presentedLineIndex = -1;
        private bool _autoAdvanceActive;
        private float _autoAdvanceTimer;

        public DialogueService Service { get; private set; }
        public IDialogueActor Player => _playerOverride && _playerOverride.IsAvailable
            ? _playerOverride
            : DialogueActorRegistry.PlayerActor;
        public bool IsPresenting => Service?.IsPlaying == true && _ownedSessionVersion == Service.SessionVersion;
        public DialogueLineContext CurrentContext { get; private set; }

        public event Action Changed;
        public event Action<DialogueLineContext> LinePresented;

        private void Awake()
        {
            if (Service == null)
                Service = new DialogueService(_database, _conditionSource as IDialogueConditions);
        }

        private void OnEnable() => Subscribe();

        private void OnDisable()
        {
            bool hadPresentation = _ownedSessionVersion.HasValue;
            Detach()?.Cancel();
            if (hadPresentation)
                Changed?.Invoke();
        }

        private void Update()
        {
            if (!IsPresenting || !_autoAdvanceActive)
                return;

            _autoAdvanceTimer -= Time.unscaledDeltaTime;
            if (_autoAdvanceTimer <= 0f)
            {
                _autoAdvanceActive = false;
                Service.Advance();
            }
        }

        public void RegisterView(IDialoguePresentationView view)
        {
            if (view == null || _views.Contains(view))
                return;

            _views.Add(view);
            if (IsPresenting && _activeView == null)
                RouteToView(CurrentContext);
        }

        public void UnregisterView(IDialoguePresentationView view)
        {
            if (view == null)
                return;

            if (ReferenceEquals(_activeView, view))
            {
                _activeView.Hide();
                _activeView = null;
            }
            _views.Remove(view);
        }

        public void UseService(DialogueService service)
        {
            if (service == null)
                throw new ArgumentNullException(nameof(service));

            if (Service == service)
                return;

            var previousSession = Detach();
            Service = service;
            Subscribe();
            previousSession?.Cancel();
            Changed?.Invoke();
        }

        public DialogueStartResult Interact(IDialogueActor actor, DialogueTrigger trigger = DialogueTrigger.Click)
        {
            return actor != null && actor.IsAvailable && actor.Character
                ? Request(actor, actor.SpeechAnchor, service => service.RequestInteraction(actor.Character, trigger))
                : DialogueStartResult.InvalidRequest;
        }

        public DialogueStartResult Interact(DialogueCharacter character, DialogueTrigger trigger = DialogueTrigger.Click, Transform anchor = null)
        {
            if (!character)
                return DialogueStartResult.InvalidRequest;

            var actor = DialogueActorRegistry.FindActor(character);
            return Request(actor, anchor ? anchor : actor?.SpeechAnchor, service => service.RequestInteraction(character, trigger));
        }

        public DialogueStartResult TriggerEvent(string eventKey, DialogueCharacter owner = null, IDialogueActor origin = null, Transform anchor = null)
        {
            var resolvedOwner = owner ? owner : origin?.Character;
            return Request(origin, anchor ? anchor : origin?.SpeechAnchor, service => service.RequestEvent(eventKey, resolvedOwner));
        }

        public DialogueStartResult PlayEntry(string entryId, IDialogueActor origin = null, Transform anchor = null)
        {
            return Request(origin, anchor ? anchor : origin?.SpeechAnchor, service => service.RequestEntry(entryId));
        }

        public DialogueStartResult PlayConversation(
            DialogueConversation conversation,
            string progressId = null,
            int playLimit = 0,
            int priority = 100,
            DialogueInterruptPolicy interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority,
            IDialogueActor origin = null,
            Transform anchor = null)
        {
            return Request(origin, anchor ? anchor : origin?.SpeechAnchor,
                service => service.RequestConversation(conversation, progressId, playLimit, priority, interruptPolicy));
        }

        public bool Continue()
        {
            if (!IsPresenting)
                return false;

            if (_activeView != null && _activeView.TryContinue())
                return true;

            return Service.Advance();
        }

        public bool Advance() => IsPresenting && Service.Advance();

        public void Cancel()
        {
            if (IsPresenting)
                Service.Cancel();
        }

        private DialogueStartResult Request(IDialogueActor origin, Transform anchor, Func<DialogueService, DialogueStartResult> request)
        {
            var service = Service;
            if (service == null || !isActiveAndEnabled)
                return DialogueStartResult.InvalidRequest;

            ulong expectedVersion = unchecked(service.SessionVersion + 1UL);
            var result = request(service);
            if (result == DialogueStartResult.Started && service.IsPlaying && service.SessionVersion == expectedVersion)
            {
                if (!isActiveAndEnabled || Service != service)
                {
                    service.Cancel();
                }
                else
                {
                    _ownedSessionVersion = expectedVersion;
                    _originActor = origin;
                    _originAnchor = anchor;
                    _presentedLineIndex = -1;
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
                return;

            if (IsPresenting)
                PresentCurrentLine();
            else
                ClearPresentation();

            Changed?.Invoke();
        }

        private void PresentCurrentLine()
        {
            int lineIndex = Service.CurrentLineIndex;
            if (lineIndex == _presentedLineIndex)
                return;

            StopSpeaker();
            _presentedLineIndex = lineIndex;

            var context = Service.BuildCurrentContext(_originActor, _originAnchor);
            CurrentContext = context;
            var line = context.Line;
            if (line == null)
            {
                HideActiveView();
                return;
            }

            _autoAdvanceActive = context.AutoAdvance;
            _autoAdvanceTimer = context.AutoDuration;

            _speakingActor = context.SpeakerActor;
            if (_speakingActor != null)
            {
                IDialogueActor facingTarget = line.FacingMode switch
                {
                    DialogueFacingMode.Player => Player,
                    DialogueFacingMode.Character => DialogueActorRegistry.FindActor(line.FacingTarget, _originActor),
                    _ => null
                };
                _speakingActor.PresentLine(line, facingTarget);
            }

            RouteToView(context);
            LinePresented?.Invoke(context);
        }

        private void RouteToView(DialogueLineContext context)
        {
            IDialoguePresentationView nextView = null;
            for (int i = 0; i < _views.Count; i++)
            {
                var candidate = _views[i];
                if (candidate != null && candidate.Supports(context.EffectiveStyle, context.EffectiveCustomStyleKey))
                {
                    nextView = candidate;
                    break;
                }
            }

            if (!ReferenceEquals(_activeView, nextView))
            {
                _activeView?.Hide();
                _activeView = nextView;
            }

            _activeView?.ShowLine(context);
        }

        private void HideActiveView()
        {
            _activeView?.Hide();
            _activeView = null;
        }

        private void ClearPresentation()
        {
            StopSpeaker();
            HideActiveView();
            _originActor = null;
            _originAnchor = null;
            _ownedSessionVersion = null;
            _presentedLineIndex = -1;
            _autoAdvanceActive = false;
            _autoAdvanceTimer = 0f;
            CurrentContext = default;
        }

        private void StopSpeaker()
        {
            _speakingActor?.StopPresentation();
            _speakingActor = null;
        }
    }
}
