using UnityEngine;

namespace MiniGames.Desktop
{
    public sealed class MiniGameWindow : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button _closeButton;

        private void Awake() => _closeButton.onClick.AddListener(Close);

        private void Close() => Destroy(gameObject);
    }
}
