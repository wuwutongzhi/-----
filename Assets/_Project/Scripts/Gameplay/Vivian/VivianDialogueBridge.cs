using System;
using UnityEngine;
using WWAudio;
using WWDialogue;

namespace DesktopGame
{
    /// <summary>
    /// Bridges WWDialogue's decoupled IDialogueActor to PetWorldStage across all pet forms
    /// (Animancer-driven 3D Vivian as well as 2D pixel / prefab forms, plus voice and SFX).
    /// </summary>
    public sealed class VivianDialogueActor : IDialogueActor, IDisposable
    {
        private readonly PetWorldStage _stage;
        private readonly DialogueCharacter _character;
        private readonly IAudioService _audio;
        private AudioSource _voiceSource;
        private AudioSource _sfxSource;
        private AudioClip _playingVoice;
        private bool _voicePlayedViaService;

        public DialogueCharacter Character => _character;
        public Transform ActorTransform => _stage != null
            ? (_stage.Character != null ? _stage.Character.transform : _stage.transform)
            : null;
        public Transform SpeechAnchor => ActorTransform;
        public bool IsAvailable => _stage != null && _stage.IsSummoned && _character != null;

        public VivianDialogueActor(PetWorldStage stage, DialogueCharacter character, IAudioService audio = null)
        {
            _stage = stage;
            _character = character;
            _audio = audio;
            DialogueActorRegistry.RegisterActor(this);
        }

        public void Dispose()
        {
            StopPresentation();
            DialogueActorRegistry.UnregisterActor(this);
        }

        public void PresentLine(DialogueLine line, IDialogueActor facingTarget)
        {
            if (line == null || _stage == null)
                return;

            var controller = _stage.Character;
            if (controller != null)
            {
                controller.SetExpressionByKey(line.ExpressionKey);
                if (!string.IsNullOrWhiteSpace(line.ActionKey))
                    controller.PlayBodyById(line.ActionKey);
            }
            else if (!string.IsNullOrWhiteSpace(line.ActionKey))
            {
                _stage.PlayFormAction(line.ActionKey);
            }

            bool hasVoiceCue = !string.IsNullOrWhiteSpace(line.VoiceCueId);
            if (hasVoiceCue || line.Voice != null)
            {
                if (_audio != null)
                {
                    bool played = hasVoiceCue && _audio.PlayVoice(line.VoiceCueId);
                    if (!played && line.Voice != null)
                        played = _audio.PlayVoiceClip(line.Voice);
                    _playingVoice = line.Voice;
                    _voicePlayedViaService = played;
                }
                else if (line.Voice != null)
                {
                    EnsureAudioSources();
                    if (_voiceSource != null)
                    {
                        _playingVoice = line.Voice;
                        _voicePlayedViaService = false;
                        _voiceSource.clip = _playingVoice;
                        _voiceSource.Play();
                    }
                }
            }

            bool hasSfxCue = !string.IsNullOrWhiteSpace(line.SoundEffectCueId);
            if (hasSfxCue || line.SoundEffect != null)
            {
                if (_audio != null)
                {
                    bool played = hasSfxCue && _audio.Play(line.SoundEffectCueId);
                    if (!played && line.SoundEffect != null)
                        _audio.PlayClip(line.SoundEffect, AudioTrack.Sfx);
                }
                else if (line.SoundEffect != null)
                {
                    EnsureAudioSources();
                    if (_sfxSource != null)
                        _sfxSource.PlayOneShot(line.SoundEffect);
                }
            }
        }

        public void StopPresentation()
        {
            if (_voicePlayedViaService)
            {
                _audio?.StopVoice();
                _voicePlayedViaService = false;
            }
            else if (_playingVoice != null && _voiceSource != null && _voiceSource.clip == _playingVoice)
            {
                _voiceSource.Stop();
            }
            _playingVoice = null;
        }

        private void EnsureAudioSources()
        {
            if (_stage == null)
                return;

            if (_voiceSource == null)
            {
                _voiceSource = _stage.gameObject.AddComponent<AudioSource>();
                _voiceSource.playOnAwake = false;
                _voiceSource.spatialBlend = 0f;
            }

            if (_sfxSource == null)
            {
                _sfxSource = _stage.gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
                _sfxSource.spatialBlend = 0f;
            }
        }
    }
}
