using System;
using UnityEngine;

namespace WWAudio
{
    [Serializable]
    public struct AudioTrackSettings
    {
        public AudioTrack Track;
        [Range(0f, 1f)] public float Volume;
        public bool Muted;
    }

    [Serializable]
    public sealed class AudioSettingsState
    {
        public AudioTrackSettings[] Tracks = Array.Empty<AudioTrackSettings>();
    }

    public interface IAudioService
    {
        event Action<AudioTrack> TrackSettingsChanged;

        string CurrentBgmId { get; }

        bool HasCue(string cueId);

        bool Play(string cueId, float volumeScale = 1f, float pitchScale = 1f);
        bool PlayAtPoint(string cueId, Vector3 worldPosition, float volumeScale = 1f, float pitchScale = 1f);
        bool PlayClip(AudioClip clip, AudioTrack track = AudioTrack.Sfx, float volumeScale = 1f, float pitchScale = 1f);

        bool PlayVoice(string cueId, float volumeScale = 1f);
        bool PlayVoiceClip(AudioClip clip, float volumeScale = 1f);
        void StopVoice();

        bool PlayBgm(string cueId, float fadeSeconds = -1f);
        void StopBgm(float fadeSeconds = 0.4f);

        float GetTrackVolume(AudioTrack track);
        void SetTrackVolume(AudioTrack track, float volume01);

        bool IsTrackMuted(AudioTrack track);
        void SetTrackMuted(AudioTrack track, bool muted);

        AudioSettingsState CaptureSettings();
        void RestoreSettings(AudioSettingsState state);
    }
}
