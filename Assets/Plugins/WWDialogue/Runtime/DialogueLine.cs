using System;
using UnityEngine;

namespace WWDialogue
{
    public enum DialogueFacingMode
    {
        None = 0,
        Player = 1,
        Character = 2
    }

    [Serializable]
    public sealed class DialogueLine
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private DialogueCharacter _speaker;
        [SerializeField, TextArea(2, 6)] private string _text = string.Empty;

        [Header("Presentation Override")]
        [SerializeField] private DialoguePresentationStyle _presentationOverride = DialoguePresentationStyle.Inherit;
        [SerializeField] private string _customStyleKey = string.Empty;
        [SerializeField] private string _worldAnchorKey = string.Empty;
        [SerializeField, Tooltip("0 = inherit conversation default, < 0 = force manual click, > 0 = auto-advance after N seconds.")]
        private float _autoAdvanceDelay;

        [Header("Character Staging")]
        [SerializeField] private string _expressionKey = string.Empty;
        [SerializeField] private string _actionKey = string.Empty;
        [SerializeField] private DialogueFacingMode _facingMode = DialogueFacingMode.None;
        [SerializeField] private DialogueCharacter _facingTarget;

        [Header("Audio & Signal")]
        [SerializeField] private AudioClip _voice;
        [SerializeField] private string _voiceCueId = string.Empty;
        [SerializeField] private AudioClip _soundEffect;
        [SerializeField] private string _soundEffectCueId = string.Empty;
        [SerializeField] private string _signalKey = string.Empty;

        public string Id => _id;
        public DialogueCharacter Speaker => _speaker;
        public string Text => _text;
        public DialoguePresentationStyle PresentationOverride => _presentationOverride;
        public string CustomStyleKey => _customStyleKey;
        public string WorldAnchorKey => _worldAnchorKey;
        public float AutoAdvanceDelay => _autoAdvanceDelay;
        public string ExpressionKey => _expressionKey;
        public string ActionKey => _actionKey;
        public DialogueFacingMode FacingMode => _facingMode;
        public DialogueCharacter FacingTarget => _facingTarget;
        public AudioClip Voice => _voice;
        public string VoiceCueId => _voiceCueId;
        public AudioClip SoundEffect => _soundEffect;
        public string SoundEffectCueId => _soundEffectCueId;
        public string SignalKey => _signalKey;

        public bool IsNarrator => _speaker == null;

        public bool HasStaging =>
            !string.IsNullOrWhiteSpace(_expressionKey) ||
            !string.IsNullOrWhiteSpace(_actionKey) ||
            _facingMode != DialogueFacingMode.None;

        public bool HasAudio =>
            _voice != null ||
            !string.IsNullOrWhiteSpace(_voiceCueId) ||
            _soundEffect != null ||
            !string.IsNullOrWhiteSpace(_soundEffectCueId);

        public DialogueLine() { }

        public DialogueLine(
            DialogueCharacter speaker,
            string text,
            DialoguePresentationStyle presentationOverride = DialoguePresentationStyle.Inherit,
            string expressionKey = null,
            string actionKey = null)
        {
            _id = Guid.NewGuid().ToString("N");
            _speaker = speaker;
            _text = text ?? string.Empty;
            _presentationOverride = presentationOverride;
            _expressionKey = expressionKey ?? string.Empty;
            _actionKey = actionKey ?? string.Empty;
        }
    }
}
