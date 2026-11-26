using UnityEngine;

namespace WWDialogue
{
    [DisallowMultipleComponent]
    [AddComponentMenu("WWDialogue/Dialogue Actor")]
    public sealed class DialogueActor : MonoBehaviour
    {
        [SerializeField] private DialogueCharacter _character;
        [SerializeField] private AudioSource _voiceSource;
        [SerializeField] private AudioSource _soundEffectSource;
        [SerializeField] private Animator _animator;

        private AudioClip _playingVoice;

        public DialogueCharacter Character => _character;

        internal void Present(DialogueLine line, DialogueActor facingTarget)
        {
            if (facingTarget)
            {
                var direction = Vector3.ProjectOnPlane(facingTarget.transform.position - transform.position, Vector3.up);
                if (direction.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.LookRotation(direction);
                }
            }

            if (_voiceSource && _voiceSource.isActiveAndEnabled && line.Voice)
            {
                _playingVoice = line.Voice;
                _voiceSource.clip = _playingVoice;
                _voiceSource.Play();
            }

            if (_soundEffectSource && _soundEffectSource.isActiveAndEnabled && line.SoundEffect)
            {
                _soundEffectSource.PlayOneShot(line.SoundEffect);
            }

            PlayExpression(line.ExpressionKey);
        }

        internal void StopVoice()
        {
            if (_playingVoice && _voiceSource && _voiceSource.clip == _playingVoice)
            {
                _voiceSource.Stop();
            }

            _playingVoice = null;
        }

        private void OnDisable() => StopVoice();

        private void PlayExpression(string key)
        {
            if (!_animator || !_animator.isActiveAndEnabled || !_animator.runtimeAnimatorController
                || string.IsNullOrEmpty(key))
            {
                return;
            }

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
