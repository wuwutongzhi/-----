using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using WWFrame.Managers.UIManager;
using WWWeb;

namespace DesktopGame
{
    public sealed class BrowserView : DesktopWindowView
    {
        [SerializeField] private WebBrowserChrome _browser;
        [SerializeField] private WebBrowserSurface _surface;
        [SerializeField] private TMP_Text _windowTitle;
        [SerializeField] private GameObject _offlinePanel;

        public WebBrowserChrome Browser => _browser;
        public WebBrowserSurface Surface => _surface;

        public void SetWindowTitle(string title) => _windowTitle.text = title;

        public void SetOnline(bool online)
        {
            _browser.gameObject.SetActive(online);
            _offlinePanel.SetActive(!online);
        }

        public void ReleaseWindowSelection()
        {
            var events = EventSystem.current;
            var selection = events != null ? events.currentSelectedGameObject : null;
            if (selection != null && selection.transform.IsChildOf(transform))
                events.SetSelectedGameObject(null);
        }

        public void RefreshFocusTargets()
        {
            GetComponent<UIWindowFocus>()?.Initialize(RectTransform);
        }
    }
}
