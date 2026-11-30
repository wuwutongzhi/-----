using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace WWFrame.Services.ResourceService
{
    public sealed class AddressablesResourceService : IResourceService
    {
        public async UniTask<ResourceLease<T>> LoadAsync<T>(
            object key, CancellationToken cancellationToken = default) where T : Object
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.LoadAssetAsync<T>(key);
            try
            {
                // A cancelled UniTask Addressables adapter can be pooled while its original
                // completion callback is still subscribed. Read the result from this handle.
                if (!handle.IsDone)
                    await UniTask.WaitUntil(() => handle.IsDone, cancellationToken: cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (handle.Status != AsyncOperationStatus.Succeeded)
                    throw handle.OperationException ?? new InvalidOperationException($"[ResourceService] 资源 '{key}' 加载失败。");

                var asset = handle.Result;
                if (asset == null)
                    throw new InvalidOperationException($"[ResourceService] 资源 '{key}' 加载结果为空。");

                return new ResourceLease<T>(asset, () => Addressables.Release(handle));
            }
            catch
            {
                if (handle.IsValid()) Addressables.Release(handle);
                throw;
            }
        }
    }
}
