using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Object = UnityEngine.Object;

namespace WWFrame.Services.ResourceService
{
    public interface IResourceService
    {
        /// <summary>按地址或 Addressable 引用加载资源。使用期间持有返回的租约。</summary>
        UniTask<ResourceLease<T>> LoadAsync<T>(object key, CancellationToken cancellationToken = default) where T : Object;
    }

    public sealed class ResourceLease<T> : IDisposable where T : Object
    {
        private Action _release;

        public T Asset { get; }

        public ResourceLease(T asset, Action release = null)
        {
            Asset = asset;
            _release = release;
        }

        public void Dispose()
        {
            var release = _release;
            _release = null;
            release?.Invoke();
        }
    }
}
