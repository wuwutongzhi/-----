using UnityEngine;
using WWFrame.Services.ResourceService;

namespace MiniGames.Desktop
{
    public sealed class MiniGameWindow : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button _closeButton;

        private ResourceLease<GameObject> _prefabLease;

        public bool IsFrontmost
        {
            get
            {
                var layer = transform.parent;
                return isActiveAndEnabled && layer != null && transform.GetSiblingIndex() == layer.childCount - 1;
            }
        }

        internal void TakePrefabLease(ResourceLease<GameObject> lease) => _prefabLease = lease;

        private void Awake() => _closeButton.onClick.AddListener(Close);

        private void OnDestroy() => _prefabLease?.Dispose();

        private void Close() => Destroy(gameObject);
    }
}
