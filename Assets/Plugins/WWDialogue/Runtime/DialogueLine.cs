using System;
using UnityEngine;

namespace WWDialogue
{
    public enum DialogueFacingMode
    {
        None,
        Player,
        Character
    }

    [Serializable]
    public sealed class DialogueLine
    {
        [SerializeField, HideInInspector] private string _id = string.Empty;
        [SerializeField] private DialogueCharacter _speaker;
        [SerializeField, TextArea(2, 6)] private string _text = string.Empty;
        [SerializeField] private DialogueFacingMode _facingMode;
        [SerializeField] private DialogueCharacter _facingTarget;
        [SerializeField] private string _expressionKey = string.Empty;
        [SerializeField] private AudioClip _voice;
        [SerializeField] private AudioClip _soundEffect;

        public string Id => _id;
        public DialogueCharacter Speaker => _speaker;
        public string Text => _text;
        public DialogueFacingMode FacingMode => _facingMode;
        public DialogueCharacter FacingTarget => _facingTarget;
        public string ExpressionKey => _expressionKey;
        public AudioClip Voice => _voice;
        public AudioClip SoundEffect => _soundEffect;
    }
}
