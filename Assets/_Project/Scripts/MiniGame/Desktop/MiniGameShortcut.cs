using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using VContainer;
using WWFrame.Services.ResourceService;

namespace MiniGames.Desktop
{
    public sealed class MiniGameShortcut : UnityEngine.UI.Button
    {
        [SerializeField] private RectTransform _windowLayer;
        [SerializeField] private string _windowAddress;

        [Inject] private IResourceService _resources;

        private MiniGameWindow _window;
        private bool _isLoading;

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || eventData.clickCount != 2 ||
                !IsActive() || !IsInteractable())
                return;

            if (_window != null)
            {
                _window.transform.SetAsLastSibling();
                return;
            }

            if (!_isLoading)
                OpenWindowAsync(destroyCancellationToken).Forget();
        }

        private async UniTask OpenWindowAsync(CancellationToken cancellationToken)
        {
            _isLoading = true;
            ResourceLease<GameObject> lease = null;
            try
            {
                lease = await _resources.LoadAsync<GameObject>(_windowAddress, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!lease.Asset.TryGetComponent<MiniGameWindow>(out var windowPrefab))
                    throw new InvalidOperationException($"小游戏窗口 Prefab '{_windowAddress}' 的根节点缺少 MiniGameWindow。");

                _window = Instantiate(windowPrefab, _windowLayer, false);
                _window.TakePrefabLease(lease);
                lease = null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                _isLoading = false;
                lease?.Dispose();
            }
        }
    }
}
