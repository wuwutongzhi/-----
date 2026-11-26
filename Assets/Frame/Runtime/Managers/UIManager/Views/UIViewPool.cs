using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Pool;
using WWFrame.Services.ResourceService;
using Object = UnityEngine.Object;

namespace WWFrame.Managers.UIManager
{
    internal sealed class UIViewPool : IDisposable
    {
        private readonly IResourceService _resources;
        private readonly Transform _root;
        private readonly Dictionary<(string group, string key), (ResourceLease<GameObject> prefab, ObjectPool<UIView> views)> _pools = new();
        private readonly Dictionary<UIView, ObjectPool<UIView>> _rented = new();
        private bool _disposed;

        public UIViewPool(IResourceService resources, Transform parent)
        {
            _resources = resources;
            _root = new GameObject("[ViewPool]").transform;
            _root.SetParent(parent, false);
        }

        // UIManager 在同一个队列中按顺序请求 View。
        public UniTask<UIView> GetAsync(string key, CancellationToken cancellationToken = default)
            => GetAsync(key, string.Empty, cancellationToken);

        public async UniTask<UIView> GetAsync(string key, string group, CancellationToken cancellationToken)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UIViewPool));
            cancellationToken.ThrowIfCancellationRequested();
            var groupKey = (group, key);
            if (!_pools.TryGetValue(groupKey, out var entry))
            {
                var lease = await _resources.LoadAsync<GameObject>(key, cancellationToken);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_disposed) throw new ObjectDisposedException(nameof(UIViewPool));
                    if (!lease.Asset.TryGetComponent<UIView>(out var viewPrefab)) return null;

                    var pool = new ObjectPool<UIView>(
                        () => CreateView(viewPrefab),
                        actionOnRelease: view => view.gameObject.SetActive(false),
                        actionOnDestroy: DestroyView);
                    entry = (lease, pool);
                    _pools.Add(groupKey, entry);
                    lease = null;
                }
                finally
                {
                    lease?.Dispose();
                }
            }

            var instance = entry.views.Get();
            instance.transform.SetParent(_root, false);
            _rented.Add(instance, entry.views);
            return instance;
        }

        public void Release(UIView view)
        {
            if (view != null && _rented.Remove(view, out var pool))
                pool.Release(view);
        }

        public void Discard(UIView view)
        {
            if (view != null && _rented.Remove(view))
                DestroyView(view);
        }

        public void ReleaseGroup(string group)
        {
            var keys = new List<(string group, string key)>();
            foreach (var key in _pools.Keys)
                if (key.group == group) keys.Add(key);

            foreach (var key in keys)
            {
                var entry = _pools[key];
                _pools.Remove(key);
                entry.views.Dispose();
                entry.prefab.Dispose();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var view in _rented.Keys)
                DestroyView(view);
            _rented.Clear();

            foreach (var entry in _pools.Values)
            {
                entry.views.Dispose();
                entry.prefab.Dispose();
            }
            _pools.Clear();

            if (_root != null) DestroyObject(_root.gameObject);
        }

        private UIView CreateView(UIView prefab)
        {
            var view = Object.Instantiate(prefab, _root, false);
            try
            {
                view.OnInitializeView();
                view.gameObject.SetActive(false);
                return view;
            }
            catch
            {
                DestroyView(view);
                throw;
            }
        }

        private static void DestroyView(UIView view)
        {
            if (view == null) return;

            var instance = view.gameObject;
            instance.SetActive(false);
            try
            {
                view.DestroyFromPool();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            if (instance != null) DestroyObject(instance);
        }

        private static void DestroyObject(GameObject instance)
        {
            if (Application.isPlaying) Object.Destroy(instance);
            else Object.DestroyImmediate(instance);
        }
    }
}
