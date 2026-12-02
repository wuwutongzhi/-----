using System;
using System.Collections.Generic;
using UnityEngine;
using WWAudio;
using WWDialogue;

namespace DesktopGame
{
    /// <summary>
    /// Evaluates desktop pet state flags (outfit, time of day, umbrella, custom events) for WWDialogue conditions.
    /// </summary>
    public sealed class DesktopPetDialogueConditions : IDialogueConditions
    {
        private readonly PetWorldStage _petStage;
        private readonly HashSet<string> _completedEvents = new(StringComparer.OrdinalIgnoreCase);

        public DesktopPetDialogueConditions(PetWorldStage petStage)
        {
            _petStage = petStage;
        }

        public void MarkEventCompleted(string key)
        {
            if (!string.IsNullOrWhiteSpace(key))
                _completedEvents.Add(key.Trim());
        }

        public bool IsEventCompleted(string key) =>
            !string.IsNullOrWhiteSpace(key) && _completedEvents.Contains(key.Trim());

        public int GetAffinity(DialogueCharacter character) => 0;

        public bool MatchesCustomFlag(string key, string expectedValue)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            string expected = expectedValue?.Trim() ?? string.Empty;
            switch (key.Trim().ToLowerInvariant())
            {
                case "outfit":
                    string outfit = _petStage != null ? _petStage.ActiveOutfitId : VivianOutfitIds.Default;
                    return string.Equals(outfit, expected, StringComparison.OrdinalIgnoreCase);

                case "umbrella":
                    bool visible = _petStage == null || _petStage.Character == null || _petStage.Character.IsUmbrellaVisible;
                    return string.Equals(visible ? "open" : "closed", expected, StringComparison.OrdinalIgnoreCase);

                case "time":
                    int hour = DateTime.Now.Hour;
                    string period = hour switch
                    {
                        >= 5 and < 12 => "morning",
                        >= 12 and < 18 => "afternoon",
                        >= 18 and < 23 => "evening",
                        _ => "night"
                    };
                    return string.Equals(period, expected, StringComparison.OrdinalIgnoreCase);

                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Bridges WWDialogue's decoupled IDialogueActor to PetWorldStage's Animancer-driven Vivian
    /// (seamlessly surviving outfit swaps and driving facial expressions, body actions, voice, and SFX).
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
        public Transform ActorTransform => _stage != null && _stage.Character != null ? _stage.Character.transform : null;
        public Transform SpeechAnchor => ActorTransform;
        public bool IsAvailable => _stage != null && _stage.Character != null && _character != null;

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
