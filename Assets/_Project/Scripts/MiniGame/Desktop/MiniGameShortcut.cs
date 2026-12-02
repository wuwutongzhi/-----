using UnityEngine;
using UnityEngine.EventSystems;

namespace MiniGames.Desktop
{
    public sealed class MiniGameShortcut : UnityEngine.UI.Button
    {
        [SerializeField] private RectTransform _windowLayer;
        [SerializeField] private MiniGameWindow _windowPrefab;

        private MiniGameWindow _window;

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || eventData.clickCount != 2 ||
                !IsActive() || !IsInteractable())
                return;

            if (_window == null)
                _window = Instantiate(_windowPrefab, _windowLayer, false);
            else
                _window.transform.SetAsLastSibling();
        }
    }
}
