using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public abstract class DesktopWindowView : UIView
    {
        [SerializeField] private GameObject _container;
        [SerializeField] private Button _minimize;
        [SerializeField] private Button _close;

        private Vector2 _initialPosition;

        public Button Minimize => _minimize;
        public Button Close => _close;

        public override void OnInitializeView() => _initialPosition = RectTransform.anchoredPosition;

        public void ResetWindow()
        {
            RectTransform.anchoredPosition = _initialPosition;
            SetVisible(true);
        }

        public void SetVisible(bool visible) => _container.SetActive(visible);
    }
}
