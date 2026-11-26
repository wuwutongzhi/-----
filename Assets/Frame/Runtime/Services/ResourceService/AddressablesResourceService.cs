using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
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
                var asset = await handle.ToUniTask(cancellationToken: cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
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
