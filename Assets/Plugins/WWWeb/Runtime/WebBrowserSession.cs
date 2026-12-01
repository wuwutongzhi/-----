using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWWeb
{
    public sealed class WebBrowserSession
    {
        private readonly WebSiteCatalog _catalog;
        private readonly List<WebNavigationEntry> _entries = new();
        private int _index = -1;

        public WebNavigationEntry Current => _index >= 0 ? _entries[_index] : null;
        public bool CanGoBack => _index > 0;
        public bool CanGoForward => _index >= 0 && _index + 1 < _entries.Count;

        public WebBrowserSession(WebSiteCatalog catalog)
        {
            _catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
        }

        public WebNavigationEntry OpenHome() => Push(_catalog.OpenHome());

        public WebNavigationEntry Navigate(string input) => Push(_catalog.Resolve(input));
        public WebNavigationEntry NavigateAddressInput(string input) => Push(_catalog.ResolveAddressInput(input));

        public WebNavigationEntry GoBack()
        {
            if (CanGoBack)
                _index--;
            return Current;
        }

        public WebNavigationEntry GoForward()
        {
            if (CanGoForward)
                _index++;
            return Current;
        }

        public void SaveScrollPosition(float position)
        {
            if (Current != null)
                Current.ScrollPosition = Mathf.Clamp01(position);
        }

        private WebNavigationEntry Push(WebNavigationEntry entry)
        {
            if (CanGoForward)
                _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);

            _entries.Add(entry);
            _index++;
            return entry;
        }
    }

    public sealed class WebNavigationEntry
    {
        public WebPageDefinition Page { get; }
        public string RawInput { get; }
        public bool IsHome { get; }
        public bool IsError => Page == null;
        public string Address => IsError ? RawInput : Page.Url;
        public string Title => IsError ? "找不到页面" : Page.Title;
        public float ScrollPosition { get; internal set; } = 1f;

        internal WebNavigationEntry(string input, WebPageDefinition page, bool isHome)
        {
            RawInput = input ?? string.Empty;
            Page = page;
            IsHome = isHome;
        }
    }
}
