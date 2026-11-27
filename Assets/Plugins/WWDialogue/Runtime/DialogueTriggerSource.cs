using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace WWDialogue
{
    public enum DialogueTriggerMode
    {
        /// <summary>Play a specific DialogueConversation asset directly (ideal for pickup items, chests, doors).</summary>
        DirectConversation = 0,
        /// <summary>Author 1..N quick lines inline on this component with zero .asset files needed.</summary>
        InlineLines = 1,
        /// <summary>Run database rules for a character (NPC click/proximity interaction pool).</summary>
        CharacterInteract = 2,
        /// <summary>Fire a database event key (global story or conditional event response).</summary>
        EventKey = 3
    }

    /// <summary>
    /// Universal trigger component attachable to ANY scene object (pickup items, props, doors, trigger zones, NPCs).
    /// Separate from DialogueActor — an item does NOT need to be an Actor to trigger character/narrator dialogue.
    /// </summary>
    [AddComponentMenu("WWDialogue/Dialogue Trigger")]
    public sealed class DialogueTriggerSource : MonoBehaviour
    {
        [SerializeField] private DialogueSceneController _controller;
        [SerializeField] private DialogueTriggerMode _mode = DialogueTriggerMode.DirectConversation;

        // Direct Conversation
        [SerializeField] private DialogueConversation _conversation;

        // Inline Lines (zero-asset quick narration / pickup mutter)
        [SerializeField] private DialoguePresentationStyle _inlineStyle = DialoguePresentationStyle.BarkSubtitle;
        [SerializeField] private string _inlineCustomStyleKey = string.Empty;
        [SerializeField] private bool _inlineBlocking;
        [SerializeField] private bool _inlineAutoAdvance = true;
        [SerializeField, Min(0f)] private float _inlineAutoDuration;
        [SerializeField] private List<DialogueLine> _inlineLines = new List<DialogueLine>();

        // Character / Event
        [SerializeField] private DialogueCharacter _character;
        [SerializeField] private DialogueActor _actor;
        [SerializeField] private string _eventKey = string.Empty;

        // Common Play Rules
        [SerializeField] private bool _playOnce;
        [SerializeField, Tooltip("Stable progress ID used when Play Once is enabled.")]
        private string _triggerId = string.Empty;
        [SerializeField] private int _priority = 200;
        [SerializeField] private DialogueInterruptPolicy _interruptPolicy = DialogueInterruptPolicy.InterruptLowerPriority;
        [SerializeField, Tooltip("Optional 3D anchor passed to bubbles/world-space text when speaking or narrating.")]
        private Transform _worldAnchor;

        // Built-in Unity Input/Physics Triggers
        [SerializeField] private bool _clickToTalk;
        [SerializeField] private bool _triggerOnApproach;

        // Callbacks
        [SerializeField] private UnityEvent _onTriggered = new UnityEvent();
        [SerializeField] private UnityEvent _onCompleted = new UnityEvent();

        private DialogueConversation _runtimeInlineConversation;
        private DialogueService _listeningService;
        private string _pendingProgressId;

        private DialogueActor ResolvedActor => _actor ? _actor : GetComponentInParent<DialogueActor>();
        private Transform ResolvedAnchor => _worldAnchor ? _worldAnchor : transform;

        private void Reset()
        {
            if (string.IsNullOrEmpty(_triggerId))
                _triggerId = Guid.NewGuid().ToString("N");
            _controller = FindAnyObjectByType<DialogueSceneController>();
        }

        private void OnDestroy()
        {
            UnsubscribeCompleted();
            if (_runtimeInlineConversation != null)
            {
                Destroy(_runtimeInlineConversation);
                _runtimeInlineConversation = null;
            }
        }

        /// <summary>
        /// Main entry point: wire this to any pickup script, button, or UnityEvent.
        /// </summary>
        public void Trigger() => TriggerWithResult(DialogueTrigger.Click);

        /// <summary>
        /// Backwards-friendly alias for Trigger().
        /// </summary>
        public void Interact() => TriggerWithResult(DialogueTrigger.Click);

        public void TriggerEvent() => TriggerWithResult(DialogueTrigger.Event);

        public DialogueStartResult TriggerWithResult(DialogueTrigger interactionTrigger = DialogueTrigger.Click)
        {
            if (!isActiveAndEnabled)
                return DialogueStartResult.InvalidRequest;

            var controller = ResolveController();
            if (controller == null)
                return DialogueStartResult.InvalidRequest;

            DialogueStartResult result;
            string progressId = GetEffectiveProgressId();
            int limit = _playOnce ? 1 : 0;

            switch (_mode)
            {
                case DialogueTriggerMode.DirectConversation:
                    result = controller.PlayConversation(
                        _conversation, progressId, limit, _priority, _interruptPolicy, ResolvedActor, ResolvedAnchor);
                    break;

                case DialogueTriggerMode.InlineLines:
                    var inlineConv = GetOrBuildInlineConversation(progressId);
                    result = controller.PlayConversation(
                        inlineConv, progressId, limit, _priority, _interruptPolicy, ResolvedActor, ResolvedAnchor);
                    break;

                case DialogueTriggerMode.CharacterInteract:
                    var actor = ResolvedActor;
                    var character = _character ? _character : actor?.Character;
                    result = actor != null && actor.Character == character
                        ? controller.Interact(actor, interactionTrigger)
                        : controller.Interact(character, interactionTrigger, ResolvedAnchor);
                    break;

                case DialogueTriggerMode.EventKey:
                    var owner = _character ? _character : ResolvedActor?.Character;
                    result = controller.TriggerEvent(_eventKey, owner, ResolvedActor, ResolvedAnchor);
                    break;

                default:
                    result = DialogueStartResult.InvalidRequest;
                    break;
            }

            if (result == DialogueStartResult.Started)
            {
                _onTriggered?.Invoke();
                SubscribeCompleted(controller.Service, controller.Service?.ActiveProgressId);
            }

            return result;
        }

        private DialogueSceneController ResolveController()
        {
            if (_controller == null)
                _controller = FindAnyObjectByType<DialogueSceneController>();
            return _controller;
        }

        private string GetEffectiveProgressId()
        {
            if (!string.IsNullOrWhiteSpace(_triggerId))
                return _triggerId.Trim();
            if (_mode == DialogueTriggerMode.DirectConversation && _conversation != null)
                return _conversation.Id;
            return $"{gameObject.scene.name}:{gameObject.name}";
        }

        private DialogueConversation GetOrBuildInlineConversation(string progressId)
        {
            if (_runtimeInlineConversation == null)
            {
                _runtimeInlineConversation = DialogueConversation.CreateRuntime(
                    progressId,
                    gameObject.name,
                    _inlineLines,
                    _inlineStyle,
                    _inlineCustomStyleKey,
                    _inlineBlocking,
                    _inlineAutoAdvance,
                    _inlineAutoDuration);
            }
            return _runtimeInlineConversation;
        }

        private void SubscribeCompleted(DialogueService service, string progressId)
        {
            UnsubscribeCompleted();
            if (service == null || _onCompleted == null)
                return;

            _listeningService = service;
            _pendingProgressId = progressId;
            _listeningService.Ended += OnServiceEnded;
        }

        private void UnsubscribeCompleted()
        {
            if (_listeningService != null)
            {
                _listeningService.Ended -= OnServiceEnded;
                _listeningService = null;
            }
            _pendingProgressId = null;
        }

        private void OnServiceEnded(DialogueConversation conversation, string progressId, DialogueEndReason reason)
        {
            bool match = string.IsNullOrEmpty(_pendingProgressId) || progressId == _pendingProgressId;
            UnsubscribeCompleted();
            if (match && reason == DialogueEndReason.Completed)
                _onCompleted?.Invoke();
        }

        private void OnMouseDown()
        {
            if (_clickToTalk)
                TriggerWithResult(DialogueTrigger.Click);
        }

        private void OnTriggerEnter(Collider other) => TryApproach(other);
        private void OnTriggerEnter2D(Collider2D other) => TryApproach(other);

        private void TryApproach(Component other)
        {
            if (!isActiveAndEnabled || !_triggerOnApproach)
                return;

            var controller = ResolveController();
            if (controller == null || controller.Player == null)
                return;

            var enteringActor = other.GetComponentInParent<IDialogueActor>();
            if (ReferenceEquals(enteringActor, controller.Player))
                TriggerWithResult(DialogueTrigger.Proximity);
        }
    }
}
