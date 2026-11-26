using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWFrame.Services.ResourceService;
using Object = UnityEngine.Object;

namespace WWFrame.Services.SoundService
{
    public sealed class SoundService : IDisposable
    {
        private readonly IResourceService _resources;
        private readonly Dictionary<string, SoundCatalog.Entry> _entries = new(StringComparer.Ordinal);
        private readonly Dictionary<object, ResourceLease<AudioClip>> _clips = new();
        private readonly Dictionary<object, UniTaskCompletionSource<AudioClip>> _loading = new();
        private readonly CancellationTokenSource _lifetime = new();
        private readonly HashSet<string> _playedThisFrame = new(StringComparer.Ordinal);
        private GameObject _root;
        private AudioSource _effects;
        private AudioSource _music;
        private int _frame = -1;
        private int _bgmRequest;
        private bool _disposed;

        public SoundService(IResourceService resources, SoundCatalog catalog)
        {
            _resources = resources ?? throw new ArgumentNullException(nameof(resources));
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));

            foreach (var entry in catalog.Entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Key) || entry.Clip == null || !entry.Clip.RuntimeKeyIsValid())
                    throw new InvalidOperationException($"音频目录 '{catalog.name}' 有未配置的 Key 或音频引用。");
                if (!_entries.TryAdd(entry.Key, entry))
                    throw new InvalidOperationException($"音频目录 '{catalog.name}' 的 Key '{entry.Key}' 重复。");
            }
        }

        public async UniTask PreloadAsync(CancellationToken cancellationToken = default)
        {
            CheckAvailable(cancellationToken);
            foreach (var entry in _entries.Values)
                if (entry.Preload) await GetClipAsync(entry, cancellationToken);
        }

        public async UniTask PlayAsync(string key, CancellationToken cancellationToken = default)
        {
            CheckAvailable(cancellationToken);
            var clip = await GetClipAsync(GetEntry(key), cancellationToken);
            CheckAvailable(cancellationToken);

            if (Time.frameCount != _frame)
            {
                _frame = Time.frameCount;
                _playedThisFrame.Clear();
            }

            if (!_playedThisFrame.Add(key)) return;
            EnsureSources();
            _effects.PlayOneShot(clip);
        }

        public async UniTask PlayBgmAsync(string key, CancellationToken cancellationToken = default)
        {
            CheckAvailable(cancellationToken);
            var entry = GetEntry(key);
            var request = ++_bgmRequest;
            var clip = await GetClipAsync(entry, cancellationToken);
            CheckAvailable(cancellationToken);
            if (request != _bgmRequest) return;

            EnsureSources();
            _music.clip = clip;
            _music.Play();
        }

        public void StopBgm()
        {
            ++_bgmRequest;
            if (_music != null)
            {
                _music.Stop();
                _music.clip = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _lifetime.Cancel();
            _lifetime.Dispose();

            if (_root != null)
            {
                _root.SetActive(false);
                if (Application.isPlaying) Object.Destroy(_root);
                else Object.DestroyImmediate(_root);
            }

            foreach (var lease in _clips.Values) lease.Dispose();
            _clips.Clear();
        }

        private SoundCatalog.Entry GetEntry(string key)
        {
            if (key != null && _entries.TryGetValue(key, out var entry)) return entry;
            throw new KeyNotFoundException($"音频目录中找不到 Key '{key}'。");
        }

        private UniTask<AudioClip> GetClipAsync(SoundCatalog.Entry entry, CancellationToken cancellationToken)
        {
            CheckAvailable(cancellationToken);
            var assetKey = entry.Clip.RuntimeKey;
            if (_clips.TryGetValue(assetKey, out var lease)) return UniTask.FromResult(lease.Asset);

            // 多个调用方可以等待同一个音频。取消单次等待时，共享加载仍由服务的生命周期管理。
            if (!_loading.TryGetValue(assetKey, out var completion))
            {
                completion = new UniTaskCompletionSource<AudioClip>();
                _loading.Add(assetKey, completion);
                PrepareClipAsync(assetKey, completion, _lifetime.Token).Forget();
            }

            return completion.Task.AttachExternalCancellation(cancellationToken);
        }

        private async UniTask PrepareClipAsync(
            object assetKey, UniTaskCompletionSource<AudioClip> completion, CancellationToken cancellationToken)
        {
            ResourceLease<AudioClip> lease = null;
            AudioClip clip = null;
            Exception failure = null;
            try
            {
                lease = await _resources.LoadAsync<AudioClip>(assetKey, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                clip = lease.Asset;

                if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
                    throw new InvalidOperationException($"无法准备音频 '{clip.name}'。");
                while (clip.loadState == AudioDataLoadState.Loading)
                    await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                if (clip.loadState != AudioDataLoadState.Loaded)
                    throw new InvalidOperationException($"音频 '{clip.name}' 未能加载。");

                cancellationToken.ThrowIfCancellationRequested();
                _clips.Add(assetKey, lease);
                lease = null;
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                _loading.Remove(assetKey);
                lease?.Dispose();
            }

            if (failure == null) completion.TrySetResult(clip);
            else completion.TrySetException(failure);
        }

        private void CheckAvailable(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_disposed) throw new ObjectDisposedException(nameof(SoundService));
        }

        private void EnsureSources()
        {
            if (_root != null) return;
            _root = new GameObject("[SoundService]");
            if (Application.isPlaying) Object.DontDestroyOnLoad(_root);
            _effects = _root.AddComponent<AudioSource>();
            _effects.playOnAwake = false;
            _music = _root.AddComponent<AudioSource>();
            _music.playOnAwake = false;
            _music.loop = true;
        }
    }
}
