using System;
using UnityEngine;
using UnityEngine.Audio;

namespace WWAudio
{
    [Serializable]
    public sealed class AudioCue
    {
        [Tooltip("Unique cue identifier used by runtime code, e.g. UI.Click, OS.Notification, BGM.Desktop.")]
        [SerializeField] private string _id = string.Empty;

        [Tooltip("Optional category label for Studio grouping & filtering.")]
        [SerializeField] private string _category = "UI";

        [SerializeField] private AudioTrack _track = AudioTrack.Ui;

        [Tooltip("One or more AudioClips. Multiple clips are picked randomly with optional anti-repeat.")]
        [SerializeField] private AudioClip[] _clips = Array.Empty<AudioClip>();

        [SerializeField] private bool _avoidImmediateRepeat = true;

        [Tooltip("Min/Max random volume multiplier.")]
        [SerializeField] private Vector2 _volumeRange = new(0.95f, 1.0f);

        [Tooltip("Min/Max random pitch multiplier.")]
        [SerializeField] private Vector2 _pitchRange = new(0.98f, 1.02f);

        [Tooltip("Minimum unscaled seconds between consecutive plays of this cue (0 = disabled).")]
        [Min(0f)]
        [SerializeField] private float _cooldown = 0.02f;

        [Tooltip("Max simultaneous voices for this cue (0 = unlimited).")]
        [Min(0)]
        [SerializeField] private int _maxConcurrent;

        [SerializeField] private bool _loop;

        [Tooltip("Default fade-in duration (seconds) when played as BGM.")]
        [Min(0f)]
        [SerializeField] private float _fadeInSeconds = 0.5f;

        [Tooltip("Optional AudioMixerGroup override. If null, uses AudioDatabase track group.")]
        [SerializeField] private AudioMixerGroup _mixerGroupOverride;

        public string Id
        {
            get => _id;
            set => _id = value ?? string.Empty;
        }

        public string Category
        {
            get => _category;
            set => _category = value ?? string.Empty;
        }

        public AudioTrack Track
        {
            get => _track;
            set => _track = value;
        }

        public AudioClip[] Clips
        {
            get => _clips;
            set => _clips = value ?? Array.Empty<AudioClip>();
        }

        public bool AvoidImmediateRepeat
        {
            get => _avoidImmediateRepeat;
            set => _avoidImmediateRepeat = value;
        }

        public Vector2 VolumeRange
        {
            get => _volumeRange;
            set => _volumeRange = value;
        }

        public Vector2 PitchRange
        {
            get => _pitchRange;
            set => _pitchRange = value;
        }

        public float Cooldown
        {
            get => _cooldown;
            set => _cooldown = Mathf.Max(0f, value);
        }

        public int MaxConcurrent
        {
            get => _maxConcurrent;
            set => _maxConcurrent = Mathf.Max(0, value);
        }

        public bool Loop
        {
            get => _loop;
            set => _loop = value;
        }

        public float FadeInSeconds
        {
            get => _fadeInSeconds;
            set => _fadeInSeconds = Mathf.Max(0f, value);
        }

        public AudioMixerGroup MixerGroupOverride
        {
            get => _mixerGroupOverride;
            set => _mixerGroupOverride = value;
        }

        public float SampleVolume()
        {
            float min = Mathf.Clamp01(Mathf.Min(_volumeRange.x, _volumeRange.y));
            float max = Mathf.Clamp01(Mathf.Max(_volumeRange.x, _volumeRange.y));
            return Mathf.Approximately(min, max) ? max : UnityEngine.Random.Range(min, max);
        }

        public float SamplePitch()
        {
            float min = Mathf.Clamp(Mathf.Min(_pitchRange.x, _pitchRange.y), 0.1f, 3f);
            float max = Mathf.Clamp(Mathf.Max(_pitchRange.x, _pitchRange.y), 0.1f, 3f);
            return Mathf.Approximately(min, max) ? max : UnityEngine.Random.Range(min, max);
        }

        public AudioClip PickClip(ref int lastIndex)
        {
            if (_clips == null || _clips.Length == 0)
                return null;

            if (_clips.Length == 1)
            {
                lastIndex = 0;
                return _clips[0];
            }

            int validCount = 0;
            for (int i = 0; i < _clips.Length; i++)
            {
                if (_clips[i] != null)
                    validCount++;
            }

            if (validCount == 0)
                return null;

            if (validCount == 1)
            {
                for (int i = 0; i < _clips.Length; i++)
                {
                    if (_clips[i] != null)
                    {
                        lastIndex = i;
                        return _clips[i];
                    }
                }
            }

            int chosen = -1;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int idx = UnityEngine.Random.Range(0, _clips.Length);
                if (_clips[idx] == null)
                    continue;
                if (_avoidImmediateRepeat && idx == lastIndex)
                    continue;
                chosen = idx;
                break;
            }

            if (chosen < 0)
            {
                for (int i = 0; i < _clips.Length; i++)
                {
                    if (_clips[i] != null && (!_avoidImmediateRepeat || i != lastIndex))
                    {
                        chosen = i;
                        break;
                    }
                }
            }

            if (chosen < 0)
                chosen = 0;

            lastIndex = chosen;
            return _clips[chosen];
        }
    }
}
