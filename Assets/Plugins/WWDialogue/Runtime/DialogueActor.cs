using System;
using UnityEngine;
using UnityEngine.Events;

namespace WWDialogue
{
    [Serializable]
    public sealed class DialogueKeyEvent : UnityEvent<string> { }

    /// <summary>
    /// Attach ONLY to actual speaking characters (NPCs / Player).
    /// Automatically registers with DialogueActorRegistry on enable/disable — no manual controller array wiring required.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("WWDialogue/Dialogue Actor")]
    public sealed class DialogueActor : MonoBehaviour, IDialogueActor
    {
        [SerializeField] private DialogueCharacter _character;
        [SerializeField, Tooltip("Mark true on the Player character so FacingMode.Player works automatically.")]
        private bool _isPlayer;
        [SerializeField, Tooltip("Optional head/overhead anchor for speech bubbles or world-space text.")]
        private Transform _speechAnchor;
        [SerializeField] private AudioSource _voiceSource;
        [SerializeField] private AudioSource _soundEffectSource;
        [SerializeField, Tooltip("Optional. Fires matching Trigger parameters if using Unity Animator.")]
        private Animator _animator;

        [Header("Custom Rig Hooks (Optional)")]
        [SerializeField] private DialogueKeyEvent _onExpression = new DialogueKeyEvent();
        [SerializeField] private DialogueKeyEvent _onAction = new DialogueKeyEvent();

        private AudioClip _playingVoice;

        public IDialogueAudioPlayer AudioPlayer { get; set; }
        public DialogueCharacter Character => _character;
        public Transform ActorTransform => transform;
        public Transform SpeechAnchor => _speechAnchor ? _speechAnchor : transform;
        public bool IsAvailable => isActiveAndEnabled && _character != null;

        private void OnEnable()
        {
            DialogueActorRegistry.RegisterActor(this, _isPlayer);
        }

        private void OnDisable()
        {
            StopPresentation();
            DialogueActorRegistry.UnregisterActor(this);
        }

        public void PresentLine(DialogueLine line, IDialogueActor facingTarget)
        {
            if (line == null)
                return;

            if (facingTarget != null && facingTarget.ActorTransform != null)
            {
                var direction = Vector3.ProjectOnPlane(facingTarget.ActorTransform.position - transform.position, Vector3.up);
                if (direction.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(direction);
            }

            if (AudioPlayer != null)
            {
                if (!string.IsNullOrWhiteSpace(line.VoiceCueId) || line.Voice != null)
                    AudioPlayer.PlayVoice(line.VoiceCueId, line.Voice);
                if (!string.IsNullOrWhiteSpace(line.SoundEffectCueId) || line.SoundEffect != null)
                    AudioPlayer.PlaySfx(line.SoundEffectCueId, line.SoundEffect);
            }
            else
            {
                if (_voiceSource && _voiceSource.isActiveAndEnabled && line.Voice)
                {
                    _playingVoice = line.Voice;
                    _voiceSource.clip = _playingVoice;
                    _voiceSource.Play();
                }

                if (_soundEffectSource && _soundEffectSource.isActiveAndEnabled && line.SoundEffect)
                    _soundEffectSource.PlayOneShot(line.SoundEffect);
            }

            if (!string.IsNullOrWhiteSpace(line.ExpressionKey))
            {
                TryTriggerAnimator(line.ExpressionKey);
                _onExpression?.Invoke(line.ExpressionKey);
            }

            if (!string.IsNullOrWhiteSpace(line.ActionKey))
            {
                TryTriggerAnimator(line.ActionKey);
                _onAction?.Invoke(line.ActionKey);
            }
        }

        public void StopPresentation()
        {
            AudioPlayer?.StopVoice();
            if (_playingVoice && _voiceSource && _voiceSource.clip == _playingVoice)
                _voiceSource.Stop();

            _playingVoice = null;
        }

        private void TryTriggerAnimator(string key)
        {
            if (!_animator || !_animator.isActiveAndEnabled || !_animator.runtimeAnimatorController
                || string.IsNullOrWhiteSpace(key))
                return;

            int hash = Animator.StringToHash(key);
            foreach (var parameter in _animator.parameters)
            {
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.nameHash == hash)
                {
                    _animator.SetTrigger(hash);
                    return;
                }
            }
        }
    }
}
