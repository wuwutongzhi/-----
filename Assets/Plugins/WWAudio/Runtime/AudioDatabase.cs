using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace WWAudio
{
    public enum AudioValidationSeverity
    {
        Warning,
        Error
    }

    public readonly struct AudioValidationIssue
    {
        public readonly AudioValidationSeverity Severity;
        public readonly string CueId;
        public readonly string Message;

        public AudioValidationIssue(AudioValidationSeverity severity, string cueId, string message)
        {
            Severity = severity;
            CueId = cueId;
            Message = message;
        }
    }

    [CreateAssetMenu(fileName = "AudioDatabase", menuName = "WWAudio/Audio Database")]
    public sealed class AudioDatabase : ScriptableObject
    {
        [Header("Mixer Routing (Optional)")]
        [SerializeField] private AudioMixer _mixer;
        [SerializeField] private AudioMixerGroup _bgmGroup;
        [SerializeField] private AudioMixerGroup _sfxGroup;
        [SerializeField] private AudioMixerGroup _uiGroup;
        [SerializeField] private AudioMixerGroup _voiceGroup;
        [SerializeField] private AudioMixerGroup _ambientGroup;

        [Header("Pool & Playback Defaults")]
        [Min(4)]
        [SerializeField] private int _oneShotPoolSize = 16;

        [Header("Audio Cues")]
        [SerializeField] private List<AudioCue> _cues = new();

        private Dictionary<string, AudioCue> _lookup;

        public AudioMixer Mixer => _mixer;
        public int OneShotPoolSize => Mathf.Max(4, _oneShotPoolSize);
        public List<AudioCue> Cues => _cues;

        public AudioMixerGroup GetMixerGroup(AudioTrack track) => track switch
        {
            AudioTrack.Bgm => _bgmGroup,
            AudioTrack.Sfx => _sfxGroup,
            AudioTrack.Ui => _uiGroup,
            AudioTrack.Voice => _voiceGroup,
            AudioTrack.Ambient => _ambientGroup,
            _ => null
        };

        public bool TryGetCue(string cueId, out AudioCue cue)
        {
            cue = null;
            if (string.IsNullOrWhiteSpace(cueId))
                return false;

            EnsureLookup();
            return _lookup.TryGetValue(cueId.Trim(), out cue);
        }

        public bool HasCue(string cueId) => TryGetCue(cueId, out _);

        public void CollectCueIds(List<string> results, AudioTrack? trackFilter = null)
        {
            if (results == null || _cues == null)
                return;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _cues.Count; i++)
            {
                var cue = _cues[i];
                if (cue == null || string.IsNullOrWhiteSpace(cue.Id))
                    continue;
                if (trackFilter.HasValue && cue.Track != trackFilter.Value)
                    continue;
                string id = cue.Id.Trim();
                if (seen.Add(id))
                    results.Add(id);
            }
        }

        public List<string> GetAllCueIds(AudioTrack? trackFilter = null)
        {
            var results = new List<string>();
            CollectCueIds(results, trackFilter);
            results.Sort(StringComparer.Ordinal);
            return results;
        }

        public void InvalidateCache() => _lookup = null;

        public List<AudioValidationIssue> Validate()
        {
            var issues = new List<AudioValidationIssue>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            if (_cues == null)
                return issues;

            for (int i = 0; i < _cues.Count; i++)
            {
                var cue = _cues[i];
                if (cue == null)
                {
                    issues.Add(new AudioValidationIssue(AudioValidationSeverity.Error, $"#{i}", "条目为空 (null)"));
                    continue;
                }

                string id = cue.Id?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(id))
                {
                    issues.Add(new AudioValidationIssue(AudioValidationSeverity.Error, $"#{i}", "Cue Id 为空"));
                }
                else if (!seen.Add(id))
                {
                    issues.Add(new AudioValidationIssue(AudioValidationSeverity.Error, id, $"重复的 Cue Id: '{id}'"));
                }

                if (cue.Clips == null || cue.Clips.Length == 0)
                {
                    issues.Add(new AudioValidationIssue(AudioValidationSeverity.Warning, id, "未配置任何 AudioClip"));
                }
                else
                {
                    int validClips = 0;
                    for (int c = 0; c < cue.Clips.Length; c++)
                    {
                        if (cue.Clips[c] != null)
                            validClips++;
                        else
                            issues.Add(new AudioValidationIssue(AudioValidationSeverity.Warning, id, $"Clips[{c}] 引用缺失 (null)"));
                    }

                    if (validClips == 0)
                        issues.Add(new AudioValidationIssue(AudioValidationSeverity.Error, id, "所有 AudioClip 引用均为空"));
                }

                if (cue.VolumeRange.x <= 0f && cue.VolumeRange.y <= 0f)
                    issues.Add(new AudioValidationIssue(AudioValidationSeverity.Warning, id, "音量上限为 0，播放将静音"));
            }

            return issues;
        }

        private void OnEnable() => InvalidateCache();
        private void OnValidate() => InvalidateCache();

        private void EnsureLookup()
        {
            if (_lookup != null)
                return;

            _lookup = new Dictionary<string, AudioCue>(StringComparer.Ordinal);
            if (_cues == null)
                return;

            for (int i = 0; i < _cues.Count; i++)
            {
                var cue = _cues[i];
                if (cue == null || string.IsNullOrWhiteSpace(cue.Id))
                    continue;

                string id = cue.Id.Trim();
                if (!_lookup.ContainsKey(id))
                    _lookup.Add(id, cue);
            }
        }
    }
}
