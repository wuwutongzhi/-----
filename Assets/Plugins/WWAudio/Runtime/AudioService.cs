using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WWAudio
{
    public sealed class AudioService : IAudioService, IDisposable
    {
        private sealed class RuntimeDriver : MonoBehaviour
        {
            public Action<float> OnTick;

            private void Update()
            {
                OnTick?.Invoke(Time.unscaledDeltaTime);
            }
        }

        private sealed class PooledVoice
        {
            public AudioSource Source;
            public string ActiveCueId;
            public AudioTrack Track;
            public float BaseVolume;
            public bool Is3D;
        }

        private const int TrackCount = 6;

        private readonly AudioDatabase _database;
        private readonly float[] _trackVolumes = new float[TrackCount];
        private readonly bool[] _trackMuted = new bool[TrackCount];
        private readonly Dictionary<string, float> _lastPlayedTime = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _lastClipIndex = new(StringComparer.Ordinal);
        private readonly HashSet<string> _warnedMissingIds = new(StringComparer.Ordinal);
        private readonly List<PooledVoice> _pool = new();

        private GameObject _root;
        private RuntimeDriver _driver;
        private AudioSource _bgmDeckA;
        private AudioSource _bgmDeckB;
        private AudioSource _voiceSource;
        private int _activeBgmDeck; // 0 = A, 1 = B
        private float _bgmFadeDuration;
        private float _bgmFadeElapsed;
        private float _bgmOutgoingStartVolume;
        private float _bgmTargetCueVolume = 1f;
        private float _voiceBaseVolume = 1f;
        private string _currentBgmId;
        private bool _isCrossfading;
        private bool _disposed;

        public event Action<AudioTrack> TrackSettingsChanged;

        public string CurrentBgmId => _currentBgmId;

        public AudioService(AudioDatabase database)
        {
            _database = database;
            for (int i = 0; i < TrackCount; i++)
            {
                _trackVolumes[i] = 1f;
                _trackMuted[i] = false;
            }
        }

        public bool HasCue(string cueId)
        {
            if (_disposed || _database == null || string.IsNullOrWhiteSpace(cueId))
                return false;
            return _database.TryGetCue(cueId.Trim(), out var cue) && cue != null;
        }

        public bool Play(string cueId, float volumeScale = 1f, float pitchScale = 1f)
            => PlayInternal(cueId, is3D: false, Vector3.zero, volumeScale, pitchScale);

        public bool PlayAtPoint(string cueId, Vector3 worldPosition, float volumeScale = 1f, float pitchScale = 1f)
            => PlayInternal(cueId, is3D: true, worldPosition, volumeScale, pitchScale);

        public bool PlayClip(AudioClip clip, AudioTrack track = AudioTrack.Sfx, float volumeScale = 1f, float pitchScale = 1f)
        {
            if (_disposed || clip == null)
                return false;

            if (track == AudioTrack.Voice)
                return PlayVoiceClip(clip, volumeScale);

            EnsureHost();
            PooledVoice voice = AcquireVoice();
            if (voice == null)
                return false;

            AudioTrack effectiveTrack = track == AudioTrack.Master ? AudioTrack.Sfx : track;
            AudioSource src = voice.Source;
            src.transform.position = Vector3.zero;
            src.spatialBlend = 0f;
            src.outputAudioMixerGroup = _database != null ? _database.GetMixerGroup(effectiveTrack) : null;
            src.clip = clip;
            src.loop = false;
            src.pitch = Mathf.Clamp(Mathf.Max(0.1f, pitchScale), 0.1f, 3f);

            voice.ActiveCueId = null;
            voice.Track = effectiveTrack;
            voice.Is3D = false;
            voice.BaseVolume = Mathf.Clamp01(Mathf.Max(0f, volumeScale));
            src.volume = voice.BaseVolume * GetEffectiveTrackGain(effectiveTrack);
            src.Play();
            return true;
        }

        public bool PlayVoice(string cueId, float volumeScale = 1f)
        {
            if (_disposed || !TryResolveCue(cueId, out var cue))
                return false;

            if (!PassCooldown(cue))
                return false;

            AudioClip clip = PickClip(cue);
            if (clip == null)
                return false;

            EnsureHost();
            _voiceSource.Stop();
            _voiceSource.outputAudioMixerGroup = ResolveMixerGroup(cue, AudioTrack.Voice);
            _voiceSource.clip = clip;
            _voiceSource.pitch = cue.SamplePitch();
            _voiceBaseVolume = Mathf.Clamp01(cue.SampleVolume() * Mathf.Max(0f, volumeScale));
            _voiceSource.volume = _voiceBaseVolume * GetEffectiveTrackGain(AudioTrack.Voice);
            _voiceSource.Play();
            return true;
        }

        public bool PlayVoiceClip(AudioClip clip, float volumeScale = 1f)
        {
            if (_disposed || clip == null)
                return false;

            EnsureHost();
            _voiceSource.Stop();
            _voiceSource.outputAudioMixerGroup = _database != null ? _database.GetMixerGroup(AudioTrack.Voice) : null;
            _voiceSource.clip = clip;
            _voiceSource.pitch = 1f;
            _voiceBaseVolume = Mathf.Clamp01(Mathf.Max(0f, volumeScale));
            _voiceSource.volume = _voiceBaseVolume * GetEffectiveTrackGain(AudioTrack.Voice);
            _voiceSource.Play();
            return true;
        }

        public void StopVoice()
        {
            if (_voiceSource != null)
            {
                _voiceSource.Stop();
                _voiceSource.clip = null;
            }
        }

        public bool PlayBgm(string cueId, float fadeSeconds = -1f)
        {
            if (_disposed || !TryResolveCue(cueId, out var cue))
                return false;

            if (string.Equals(_currentBgmId, cue.Id, StringComparison.Ordinal))
            {
                var currentDeck = GetActiveBgmDeck();
                if (currentDeck != null && currentDeck.isPlaying)
                    return true;
            }

            AudioClip clip = PickClip(cue);
            if (clip == null)
                return false;

            EnsureHost();
            float duration = fadeSeconds >= 0f ? fadeSeconds : cue.FadeInSeconds;

            AudioSource outgoing = GetActiveBgmDeck();
            _activeBgmDeck = _activeBgmDeck == 0 ? 1 : 0;
            AudioSource incoming = GetActiveBgmDeck();

            incoming.Stop();
            incoming.outputAudioMixerGroup = ResolveMixerGroup(cue, AudioTrack.Bgm);
            incoming.clip = clip;
            incoming.loop = true;
            incoming.pitch = cue.SamplePitch();

            _currentBgmId = cue.Id;
            _bgmTargetCueVolume = cue.SampleVolume();
            float targetGain = _bgmTargetCueVolume * GetEffectiveTrackGain(AudioTrack.Bgm);

            if (duration <= 0.001f)
            {
                outgoing.Stop();
                outgoing.clip = null;
                incoming.volume = targetGain;
                incoming.Play();
                _isCrossfading = false;
            }
            else
            {
                _bgmFadeDuration = duration;
                _bgmFadeElapsed = 0f;
                _bgmOutgoingStartVolume = outgoing.isPlaying ? outgoing.volume : 0f;
                incoming.volume = 0f;
                incoming.Play();
                _isCrossfading = true;
            }

            return true;
        }

        public void StopBgm(float fadeSeconds = 0.4f)
        {
            _currentBgmId = null;
            if (_bgmDeckA == null || _bgmDeckB == null)
                return;

            AudioSource active = GetActiveBgmDeck();
            AudioSource other = GetInactiveBgmDeck();
            other.Stop();
            other.clip = null;

            if (fadeSeconds <= 0.001f || !active.isPlaying)
            {
                active.Stop();
                active.clip = null;
                _isCrossfading = false;
                return;
            }

            _activeBgmDeck = _activeBgmDeck == 0 ? 1 : 0;
            _bgmFadeDuration = fadeSeconds;
            _bgmFadeElapsed = 0f;
            _bgmOutgoingStartVolume = active.volume;
            _bgmTargetCueVolume = 0f;
            _isCrossfading = true;
        }

        public float GetTrackVolume(AudioTrack track) => _trackVolumes[ClampTrackIndex(track)];

        public void SetTrackVolume(AudioTrack track, float volume01)
        {
            int idx = ClampTrackIndex(track);
            float clamped = Mathf.Clamp01(volume01);
            if (Mathf.Approximately(_trackVolumes[idx], clamped))
                return;

            _trackVolumes[idx] = clamped;
            ApplyVolumesToActiveSources();
            TrackSettingsChanged?.Invoke(track);
        }

        public bool IsTrackMuted(AudioTrack track) => _trackMuted[ClampTrackIndex(track)];

        public void SetTrackMuted(AudioTrack track, bool muted)
        {
            int idx = ClampTrackIndex(track);
            if (_trackMuted[idx] == muted)
                return;

            _trackMuted[idx] = muted;
            ApplyVolumesToActiveSources();
            TrackSettingsChanged?.Invoke(track);
        }

        public AudioSettingsState CaptureSettings()
        {
            var tracks = new AudioTrackSettings[TrackCount];
            for (int i = 0; i < TrackCount; i++)
            {
                tracks[i] = new AudioTrackSettings
                {
                    Track = (AudioTrack)i,
                    Volume = _trackVolumes[i],
                    Muted = _trackMuted[i]
                };
            }
            return new AudioSettingsState { Tracks = tracks };
        }

        public void RestoreSettings(AudioSettingsState state)
        {
            if (state?.Tracks == null)
                return;

            for (int i = 0; i < state.Tracks.Length; i++)
            {
                var item = state.Tracks[i];
                int idx = ClampTrackIndex(item.Track);
                _trackVolumes[idx] = Mathf.Clamp01(item.Volume);
                _trackMuted[idx] = item.Muted;
            }

            ApplyVolumesToActiveSources();
            for (int i = 0; i < TrackCount; i++)
                TrackSettingsChanged?.Invoke((AudioTrack)i);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _isCrossfading = false;
            _pool.Clear();
            _lastPlayedTime.Clear();
            _lastClipIndex.Clear();
            _warnedMissingIds.Clear();

            if (_driver != null)
                _driver.OnTick = null;

            if (_root != null)
            {
                _root.SetActive(false);
                if (Application.isPlaying)
                    Object.Destroy(_root);
                else
                    Object.DestroyImmediate(_root);
                _root = null;
            }
        }

        private bool PlayInternal(string cueId, bool is3D, Vector3 worldPos, float volumeScale, float pitchScale)
        {
            if (_disposed || !TryResolveCue(cueId, out var cue))
                return false;

            if (!PassCooldown(cue))
                return false;

            if (cue.MaxConcurrent > 0 && CountActiveVoicesForCue(cue.Id) >= cue.MaxConcurrent)
                return false;

            AudioClip clip = PickClip(cue);
            if (clip == null)
                return false;

            EnsureHost();
            PooledVoice voice = AcquireVoice();
            if (voice == null)
                return false;

            AudioSource src = voice.Source;
            src.transform.position = is3D ? worldPos : Vector3.zero;
            src.spatialBlend = is3D ? 1f : 0f;
            src.outputAudioMixerGroup = ResolveMixerGroup(cue, cue.Track);
            src.clip = clip;
            src.loop = cue.Loop;
            src.pitch = Mathf.Clamp(cue.SamplePitch() * Mathf.Max(0.1f, pitchScale), 0.1f, 3f);

            voice.ActiveCueId = cue.Id;
            voice.Track = cue.Track;
            voice.Is3D = is3D;
            voice.BaseVolume = Mathf.Clamp01(cue.SampleVolume() * Mathf.Max(0f, volumeScale));
            src.volume = voice.BaseVolume * GetEffectiveTrackGain(cue.Track);
            src.Play();
            return true;
        }

        private bool TryResolveCue(string cueId, out AudioCue cue)
        {
            cue = null;
            if (_database == null || string.IsNullOrWhiteSpace(cueId))
                return false;

            if (_database.TryGetCue(cueId, out cue) && cue != null)
                return true;

            if (_warnedMissingIds.Add(cueId))
                Debug.LogWarning($"[WWAudio] AudioCue '{cueId}' not found in '{_database.name}'.");
            return false;
        }

        private bool PassCooldown(AudioCue cue)
        {
            float now = Time.unscaledTime;
            if (cue.Cooldown > 0f &&
                _lastPlayedTime.TryGetValue(cue.Id, out float last) &&
                now - last < cue.Cooldown)
            {
                return false;
            }

            _lastPlayedTime[cue.Id] = now;
            return true;
        }

        private AudioClip PickClip(AudioCue cue)
        {
            int lastIdx = _lastClipIndex.TryGetValue(cue.Id, out int stored) ? stored : -1;
            AudioClip clip = cue.PickClip(ref lastIdx);
            _lastClipIndex[cue.Id] = lastIdx;
            return clip;
        }

        private int CountActiveVoicesForCue(string cueId)
        {
            int count = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                var v = _pool[i];
                if (v.Source != null && v.Source.isPlaying && string.Equals(v.ActiveCueId, cueId, StringComparison.Ordinal))
                    count++;
            }
            return count;
        }

        private PooledVoice AcquireVoice()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Source != null && !_pool[i].Source.isPlaying)
                    return _pool[i];
            }

            int maxPool = _database != null ? _database.OneShotPoolSize : 16;
            if (_pool.Count < maxPool)
                return CreatePooledVoice(_pool.Count);

            // Steal oldest non-looping voice
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Source != null && !_pool[i].Source.loop)
                {
                    _pool[i].Source.Stop();
                    return _pool[i];
                }
            }

            return _pool.Count > 0 ? _pool[0] : null;
        }

        private PooledVoice CreatePooledVoice(int index)
        {
            var go = new GameObject($"Voice_{index:00}");
            go.transform.SetParent(_root.transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            var voice = new PooledVoice { Source = src };
            _pool.Add(voice);
            return voice;
        }

        private void EnsureHost()
        {
            if (_root != null)
                return;

            _root = new GameObject("[WWAudio]");
            if (Application.isPlaying)
                Object.DontDestroyOnLoad(_root);

            _driver = _root.AddComponent<RuntimeDriver>();
            _driver.OnTick = TickCrossfade;

            _bgmDeckA = CreateChildSource("BGM_DeckA", loop: true);
            _bgmDeckB = CreateChildSource("BGM_DeckB", loop: true);
            _voiceSource = CreateChildSource("Voice_Channel", loop: false);

            int initialPool = Mathf.Min(6, _database != null ? _database.OneShotPoolSize : 16);
            for (int i = 0; i < initialPool; i++)
                CreatePooledVoice(i);
        }

        private AudioSource CreateChildSource(string childName, bool loop)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(_root.transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            return src;
        }

        private void TickCrossfade(float dt)
        {
            if (!_isCrossfading)
                return;

            _bgmFadeElapsed += Mathf.Max(0f, dt);
            float t = _bgmFadeDuration > 0.001f ? Mathf.Clamp01(_bgmFadeElapsed / _bgmFadeDuration) : 1f;

            AudioSource incoming = GetActiveBgmDeck();
            AudioSource outgoing = GetInactiveBgmDeck();

            float targetGain = _bgmTargetCueVolume * GetEffectiveTrackGain(AudioTrack.Bgm);
            if (incoming != null && incoming.clip != null)
                incoming.volume = Mathf.Lerp(0f, targetGain, t);

            if (outgoing != null && outgoing.isPlaying)
                outgoing.volume = Mathf.Lerp(_bgmOutgoingStartVolume, 0f, t);

            if (t >= 1f)
            {
                if (outgoing != null)
                {
                    outgoing.Stop();
                    outgoing.clip = null;
                }
                _isCrossfading = false;
            }
        }

        private void ApplyVolumesToActiveSources()
        {
            if (!_isCrossfading)
            {
                AudioSource activeBgm = GetActiveBgmDeck();
                if (activeBgm != null && activeBgm.isPlaying)
                    activeBgm.volume = _bgmTargetCueVolume * GetEffectiveTrackGain(AudioTrack.Bgm);
            }

            if (_voiceSource != null && _voiceSource.isPlaying)
                _voiceSource.volume = _voiceBaseVolume * GetEffectiveTrackGain(AudioTrack.Voice);

            for (int i = 0; i < _pool.Count; i++)
            {
                var v = _pool[i];
                if (v.Source != null && v.Source.isPlaying)
                    v.Source.volume = v.BaseVolume * GetEffectiveTrackGain(v.Track);
            }
        }

        private float GetEffectiveTrackGain(AudioTrack track)
        {
            if (_trackMuted[(int)AudioTrack.Master])
                return 0f;

            float master = _trackVolumes[(int)AudioTrack.Master];
            if (track == AudioTrack.Master)
                return master;

            int idx = ClampTrackIndex(track);
            if (_trackMuted[idx])
                return 0f;

            return master * _trackVolumes[idx];
        }

        private UnityEngine.Audio.AudioMixerGroup ResolveMixerGroup(AudioCue cue, AudioTrack fallbackTrack)
        {
            if (cue.MixerGroupOverride != null)
                return cue.MixerGroupOverride;
            return _database != null ? _database.GetMixerGroup(fallbackTrack) : null;
        }

        private AudioSource GetActiveBgmDeck() => _activeBgmDeck == 0 ? _bgmDeckA : _bgmDeckB;
        private AudioSource GetInactiveBgmDeck() => _activeBgmDeck == 0 ? _bgmDeckB : _bgmDeckA;

        private static int ClampTrackIndex(AudioTrack track)
            => Mathf.Clamp((int)track, 0, TrackCount - 1);
    }
}
