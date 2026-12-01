using System;
using UnityEngine;

namespace WWWeb
{
    public abstract class WebPageView : MonoBehaviour
    {
        public virtual bool AllowOuterScroll => true;
        public virtual bool FillViewport => false;

        public virtual void OnPageEnter(WebPageContext context) { }

        public virtual void OnPageActiveChanged(bool active) { }

        public virtual void OnPageExit() { }
    }

    public sealed class WebPageContext
    {
        private readonly Action<string> _navigate;

        public WebNavigationEntry Entry { get; }
        public bool IsActive { get; internal set; }

        internal WebPageContext(WebNavigationEntry entry, Action<string> navigate)
        {
            Entry = entry;
            _navigate = navigate;
        }

        public void Navigate(string target) => _navigate(target);
    }
}
